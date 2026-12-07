using System;
using System.Collections.Generic;

namespace DreamMachine.Sim
{
    public sealed class PlayRateSample
    {
        public float WallSeconds;
        public int WorldTicks;
        public int PhysicsSteps;
        public float RequestedScale;
        public bool Paused;
        public bool FrameBudgetHit;
        public bool NativeClock;
        public bool SchedulerBackpressure;
        public int QueueDepth;
        public int PendingDreamRenders;
        public int NeuralPacketsCompleted;
        public long ManagedBytes;
        public string HardwareNote = "";
    }

    public sealed class PlayRateReport
    {
        public float RequestedScale;
        public float AchievedScale;
        public float WorldTicksPerSecond;
        public float PhysicsStepsPerSecond;
        public float Fps;
        public float NeuralPacketsPerSecond;
        public int QueueDepth;
        public int PendingDreamRenders;
        public long ManagedBytes;
        public string HardwareNote = "";
        public string ThrottleReason = "";
        public float WindowSeconds;
    }

    /// <summary>
    /// Wall-clock window for the play-mode speed label. A single Update often publishes
    /// zero world ticks, so an instantaneous ticks/s reading stays at 0 while sim time still advances.
    /// </summary>
    public sealed class PlayRateWindow
    {
        public const float WindowSeconds = 0.5f;
        const float WorldTickSeconds = 0.05f;

        struct Frame
        {
            public float Wall;
            public int Ticks;
            public int Physics;
            public int Neural;
        }

        readonly Queue<Frame> _frames = new Queue<Frame>();
        float _wall;
        int _ticks;
        int _physics;
        int _neural;
        int _lastNeural = -1;
        public PlayRateReport Latest { get; private set; }

        public PlayRateReport Observe(PlayRateSample sample)
        {
            if (sample == null) sample = new PlayRateSample();
            int neuralDelta = 0;
            if (_lastNeural >= 0 && sample.NeuralPacketsCompleted >= _lastNeural)
                neuralDelta = sample.NeuralPacketsCompleted - _lastNeural;
            _lastNeural = sample.NeuralPacketsCompleted;

            if (!sample.Paused && sample.WallSeconds > 0f)
            {
                var frame = new Frame
                {
                    Wall = sample.WallSeconds,
                    Ticks = sample.WorldTicks < 0 ? 0 : sample.WorldTicks,
                    Physics = sample.PhysicsSteps < 0 ? 0 : sample.PhysicsSteps,
                    Neural = neuralDelta
                };
                _frames.Enqueue(frame);
                _wall += frame.Wall;
                _ticks += frame.Ticks;
                _physics += frame.Physics;
                _neural += frame.Neural;
                while (_frames.Count > 1 && _wall > WindowSeconds)
                {
                    Frame old = _frames.Dequeue();
                    _wall -= old.Wall;
                    _ticks -= old.Ticks;
                    _physics -= old.Physics;
                    _neural -= old.Neural;
                }
            }

            float ticksPerSec = _wall > 0.0001f ? _ticks / _wall : 0f;
            float achieved = _wall > 0.0001f ? (_ticks * WorldTickSeconds) / _wall : 0f;
            float physicsPerSec = _wall > 0.0001f ? _physics / _wall : 0f;
            float neuralPerSec = _wall > 0.0001f ? _neural / _wall : 0f;
            float fps = _wall > 0.0001f ? _frames.Count / _wall : 0f;
            bool silentFrame = sample.WorldTicks <= 0 && ticksPerSec > 0.5f;
            Latest = new PlayRateReport
            {
                RequestedScale = sample.RequestedScale,
                AchievedScale = sample.Paused ? 0f : achieved,
                WorldTicksPerSecond = sample.Paused ? 0f : ticksPerSec,
                PhysicsStepsPerSecond = sample.Paused ? 0f : physicsPerSec,
                Fps = fps,
                NeuralPacketsPerSecond = sample.Paused ? 0f : neuralPerSec,
                QueueDepth = sample.QueueDepth,
                PendingDreamRenders = sample.PendingDreamRenders,
                ManagedBytes = sample.ManagedBytes,
                HardwareNote = sample.HardwareNote ?? "",
                WindowSeconds = _wall,
                ThrottleReason = sample.Paused
                    ? "paused"
                    : Explain(sample.RequestedScale, achieved, ticksPerSec, sample.FrameBudgetHit, sample.NativeClock, sample.SchedulerBackpressure, silentFrame)
            };
            return Latest;
        }

        public static string Explain(float requested, float achieved, float ticksPerSecond, bool frameBudgetHit, bool nativeClock, bool schedulerBackpressure, bool silentFrame)
        {
            var parts = new List<string>();
            if (silentFrame)
                parts.Add("stale frame sample: the latest Update published 0 ticks while the 0.5s window is " + ticksPerSecond.ToString("0.0") + " ticks/s");
            if (requested > achieved + 0.35f)
            {
                parts.Add("physics-bound: a world tick is 0.05s and waits on fixed physics. PlanNative publishes at most one tick per Update and caps unserved demand at 0.1s. The native clock also stops at the frame budget, so a "
                    + requested.ToString("0.##") + "x request stays near " + achieved.ToString("0.0") + "x while PhysX cannot run ahead");
                if (frameBudgetHit) parts.Add("frame budget: the step loop hit the preset millisecond cap");
                if (schedulerBackpressure) parts.Add("scheduler backpressure");
                if (nativeClock) parts.Add("native physics clock");
            }
            if (parts.Count == 0) return "keeping up";
            return string.Join("; ", parts);
        }
    }
}
