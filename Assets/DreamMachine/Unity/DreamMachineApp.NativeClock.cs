using UnityEngine;
using UnityEngine.Rendering;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        static DreamMachineApp _nativeClockOwner;
        static double _automaticClockOffset;
        SimulationMode _priorPhysicsMode;
        bool _nativeClockRequested, _nativeFrameLimited;
        double _nativeDemand, _nativeClock;
        long _nativeWorldCredit;
        static readonly long WorldTickDuration = ClockTicks(Sim.WorldSimulation.Dt);
        float _nativeStepRate, _nativeWorkMs, _nativeSolverMs;
        int _nativePreviousRenderInterval = 1;
        GroundContactSensor[] _nativeSensors;
        EmbodimentDriver[] _nativeDrivers;
        GraspPoint[] _nativePalms;

        internal static bool ScriptedHouseholdPhysics => _nativeClockOwner != null;
        internal static float HouseholdFixedTime => _nativeClockOwner != null
            ? (float)_nativeClockOwner._nativeClock : (float)(Time.fixedTimeAsDouble + _automaticClockOffset);
        public long CompletedNativePhysicsSteps { get; private set; }
        public event System.Action NativeTickCompleted;

        static long ClockTicks(float seconds) =>
            (long)System.Math.Round((double)seconds * System.TimeSpan.TicksPerSecond);

        public void ConfigureNativeClock(bool enabled, bool lowRendering = false)
        {
            _nativeClockRequested = enabled;
            if (enabled && !ScriptedHouseholdPhysics && _sim?.Home != null)
                OwnNativeClock();
            if (_nativeClockOwner == this)
                OnDemandRendering.renderFrameInterval = lowRendering ? 4 : _nativePreviousRenderInterval;
            if (!enabled) ReleaseNativeClock();
        }

        bool OwnNativeClock()
        {
            if (!_nativeClockRequested || _sim?.Home == null || (_remote != null && _remote.Active))
            {
                ReleaseNativeClock();
                return false;
            }
            if (_nativeClockOwner == this) return true;
            if (_nativeClockOwner != null || Physics.simulationMode == SimulationMode.Script) return false;
            _priorPhysicsMode = Physics.simulationMode;
            _nativePreviousRenderInterval = OnDemandRendering.renderFrameInterval;
            Physics.simulationMode = SimulationMode.Script;
            _nativeClockOwner = this;
            _nativeClock = Time.fixedTimeAsDouble + _automaticClockOffset;
            _nativeDemand = _nativeWorldCredit = 0;
            _nativeSensors = null;
            ClearNativeMotionBaseline();
            return true;
        }

        void ReleaseNativeClock()
        {
            if (_nativeClockOwner != this) return;
            Physics.simulationMode = _priorPhysicsMode;
            OnDemandRendering.renderFrameInterval = _nativePreviousRenderInterval;
            _observedPhysicsTime = -1;
            _automaticClockOffset = _nativeClock - Time.fixedTimeAsDouble;
            _nativeClockOwner = null;
            ClearNativeMotionBaseline();
        }

        void OnDisable() => ReleaseNativeClock();

        int AdvanceNativeFrame(float real, float budgetMs)
        {
            bool step = !_awaitingLifeChoice && _governor.TakeSingleStep();
            if (_awaitingLifeChoice || (_governor.Paused && !step))
            {
                _nativeDemand = 0;
                _nativeStepRate = _nativeWorkMs = _nativeSolverMs = 0;
                _nativeFrameLimited = false;
                _nativeStepsThisFrame = 0;
                UpdateShelfPlayback(false);
                return 0;
            }
            if (_nativeSensors == null)
            {
                _nativeSensors = GetComponentsInChildren<GroundContactSensor>();
                _nativeDrivers = GetComponentsInChildren<EmbodimentDriver>();
                _nativePalms = GetComponentsInChildren<GraspPoint>();
            }

            float dt = Time.fixedDeltaTime;
            long fixedStepDuration = ClockTicks(dt);
            // Unserved wall-clock demand is bounded. Each completed step still runs in sequence.
            double wantedSeconds = _nativeDemand + real * _governor.TargetScale;
            bool demandCapped = wantedSeconds > .5;
            _nativeDemand = System.Math.Min(.5, wantedSeconds);
            _nativeSolverMs = 0;
            var work = System.Diagnostics.Stopwatch.StartNew();
            int ticks = 0, steps = 0;
            if (step)
            {
                _governor.Paused = false;
                SyncEmbodimentPauseState();
            }
            try
            {
                while (!_governor.Paused && (step ? ticks == 0 : _nativeDemand + 1e-7 >= dt))
                {
                    if (!step && steps > 0 && work.Elapsed.TotalMilliseconds >= budgetMs) break;
                    _nativeDemand = System.Math.Max(0, _nativeDemand - dt);
                    AdvanceNativePhysics(dt);
                    steps++;
                    // Match the intended cadences without accumulating float representation error.
                    // PhysX still receives the unmodified Unity timestep.
                    _nativeWorldCredit += fixedStepDuration;
                    if (_nativeWorldCredit < WorldTickDuration) continue;
                    _nativeWorldCredit -= WorldTickDuration;
                    int previous = _sim.TickCount;
                    AdvanceHouseholdTick();
                    RefreshSimulationTime();
                    if (_sim.TickCount <= previous) continue;
                    ticks += _sim.TickCount - previous;
                    UpdateShelfPlayback(true);
                    StepLearnerEyes();
                    if (!_sim.IsNight && _sim.TickCount % 20 == 0) CaptureDreamKeyframe();
                    NativeTickCompleted?.Invoke();
                    if (_governor.CatchingUp && _sim.MinAgeDays() >= Sim.WorldSimulation.AgeOf(_governor.CatchStage))
                    {
                        _governor.CatchingUp = false;
                        _governor.TargetScale = 1f;
                        _nativeDemand = 0;
                    }
                }
            }
            finally
            {
                if (step)
                {
                    _governor.Paused = true;
                    _nativeDemand = 0;
                    SyncEmbodimentPauseState();
                }
            }
            _nativeFrameLimited = demandCapped || _nativeDemand >= dt;
            _nativeWorkMs = (float)work.Elapsed.TotalMilliseconds;
            _nativeStepsThisFrame = steps;
            _nativeStepRate = Mathf.Lerp(_nativeStepRate, steps / Mathf.Max(.0001f, real), 1f - Mathf.Exp(-6f * real));
            return ticks;
        }

        void AdvanceNativePhysics(float dt)
        {
            _nativeClock += dt;
            StepActors(dt, dt);
            UpdateMentorContacts(snap: false);
            StepSquireManipulation();
            StepDrawingGrip();
            StepPark(dt);
            foreach (var sensor in _nativeSensors)
                if (sensor != null && sensor.isActiveAndEnabled) sensor.StepContactAge();
            foreach (var driver in _nativeDrivers)
                if (driver != null && driver.isActiveAndEnabled) driver.StepBody();
            foreach (var palm in _nativePalms)
                if (palm != null && palm.isActiveAndEnabled) palm.StepGrip();
            Physics.SyncTransforms();
            long beforeSolve = System.Diagnostics.Stopwatch.GetTimestamp();
            Physics.Simulate(dt);
            _nativeSolverMs += (System.Diagnostics.Stopwatch.GetTimestamp() - beforeSolve) *
                (1000f / System.Diagnostics.Stopwatch.Frequency);
            CompletedNativePhysicsSteps++;
            CaptureHouseholdPalmSomatics();
            ObserveHouseholdBodies();
            StepPeerResponseSensing();
            ObserveNativeMotion();
        }
    }
}
