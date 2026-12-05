using System;
using DreamMachine.Body;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using UnityEngine;
using NVector = System.Numerics.Vector3;

namespace DreamMachine.UnityBridge
{
    public readonly struct ActivePerceptionSetup
    {
        public readonly float Bearing, Range, InitialYaw, DropHeight, FitDays;
        public readonly ImpactMaterial Material;
        public readonly ImpactExposure Exposure;
        public readonly ImpactMemory Memory;
        public readonly bool Active;
        public readonly ReflectiveAccess InquiryAccess;

        public ActivePerceptionSetup(float bearing, float range, float initialYaw, ImpactMaterial material,
            bool active = true, ImpactExposure exposure = ImpactExposure.Natural,
            ImpactMemory memory = ImpactMemory.Retained, float dropHeight = .24f, float fitDays = 3f,
            ReflectiveAccess inquiryAccess = ReflectiveAccess.All)
        {
            if (!(Mathf.Abs(bearing) <= 30f && range >= .68f && range <= 1.22f &&
                Mathf.Abs(initialYaw) <= 18f && dropHeight >= .12f && dropHeight <= .46f &&
                fitDays >= 1f && fitDays <= 6f) ||
                !Enum.IsDefined(typeof(ImpactMaterial), material) || !Enum.IsDefined(typeof(ImpactExposure), exposure) ||
                !Enum.IsDefined(typeof(ImpactMemory), memory))
                throw new ArgumentOutOfRangeException(nameof(bearing));
            Bearing = bearing; Range = range; InitialYaw = initialYaw; Material = material;
            Exposure = exposure; Active = active; Memory = memory; DropHeight = dropHeight; FitDays = fitDays;
            InquiryAccess = inquiryAccess;
        }
    }

    // The station owns the opt-in native scene and advances it once per authoritative world tick.
    public sealed class NativeActivePerception : IDisposable
    {
        public static readonly Vector3 WoodSize = new Vector3(.16f, .12f, .14f);
        public static readonly Vector3 StationOrigin = new Vector3(-.56f, 0f, 1.88f);
        static readonly Vector3 WristRest = new Vector3(.106f, .16446f, -.408f);
        static readonly Vector3 NeutralEye = new Vector3(-.129f, .626f, -.538f);
        readonly WorldSimulation _world;
        readonly ActivePerceptionSetup _setup;
        readonly NativeHandLab _lab;
        readonly int _seed;
        bool _disposed;

        public int Tick => _lab.Tick;
        public int StartTick { get; }
        public bool Complete { get; private set; }
        public ImpactConfirmation Outcome { get; private set; }
        public SurfaceImpact? Impact { get; private set; }
        public AuditoryCue? Cue { get; private set; }
        public ActiveGaze Plan { get; private set; }
        public int FirstVisibleTick { get; private set; }
        public float? LocalSighting { get; private set; }
        public float? YawAtCue { get; private set; }
        public float PeakNeckTorque { get; private set; }
        public float PeakAngularSpeed { get; private set; }
        public PostureReading Posture => _lab.ReadPosture();
        public Vector3 ObjectPosition => _lab.ObjectPosition;
        public Quaternion ObjectRotation => _lab.ObjectRotation;
        public Vector3 ObjectSize { get; }
        public Vector3? ScreenPosition { get; }
        public bool FreeObject => _lab.FreeObject;
        public Vector3 NeckTorque => _lab.InvestigationTorque;
        public string Individual { get; }
        public float ActualYaw => Yaw(Posture.HeadRotation);

        public NativeActivePerception(WorldSimulation world, int actor, ActivePerceptionSetup setup)
        {
            if (actor < 2 || actor > 3 || world?.Home == null)
                throw new ArgumentException("An active household learner is required.", nameof(actor));
            Individual = world.Home.PersonId(actor);
            _seed = world.Population.Find(Individual).BirthSeed;
            _world = world;
            _setup = setup;
            StartTick = world.TickCount;
            bool wood = setup.Material == ImpactMaterial.Wood;
            float radius = HouseholdLife.BallRadius;
            ObjectSize = wood ? WoodSize : Vector3.one * (2f * radius);
            var direction = Quaternion.Euler(0f, setup.Bearing, 0f) * Vector3.forward;
            var position = NeutralEye + direction * setup.Range;
            position.y = setup.DropHeight + ObjectSize.y * .5f;
            var shelf = new Vector3(-1f, HouseholdLife.BallShelfTop, -.75f);
            var bench = new HouseholdHandSetup(StationOrigin, position, Quaternion.identity, shelf, shelf, 0f);
            _lab = new NativeHandLab(_seed, wood ? .15f : .082f, radius, wood ? .63f : HouseholdLife.BallFriction,
                3.2f, placement: true, objectSetup: wood ? new HandObjectSetup(HandObjectShape.Box, WoodSize) : null,
                household: bench, articulated: new ArmBenchSetup(true, developmentDays: setup.FitDays),
                coordinated: true, visual: new VisualBenchSetup(VisualFeedback.MeasureOnly),
                seated: new SeatedBenchSetup(SeatedSupportMode.Reactive, headYaw: setup.InitialYaw), impactMaterial: setup.Material);
            if (setup.Exposure == ImpactExposure.OpaqueScreen)
            {
                var screen = NeutralEye + direction * (setup.Range * .48f);
                screen.y = .30f;
                ScreenPosition = screen;
                _lab.PlaceViewBarrier(screen, setup.Bearing);
            }
            if (!world.Home.BeginActiveLook(actor))
            {
                _lab.Dispose();
                throw new InvalidOperationException("The investigation station cannot be reserved.");
            }
            _lab.MeasureImpacts = true;
            _lab.AimInvestigation(setup.InitialYaw);
        }

        public void Step()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(NativeActivePerception));
            if (Complete) return;
            if (_world.TickCount != StartTick + Tick)
                throw new InvalidOperationException("Native investigation and the shared clock diverged.");
            _world.Tick();
            _lab.StepReachProbe(WristRest, 0f);
            var posture = Posture;
            float yaw = Yaw(posture.HeadRotation);
            PeakNeckTorque = Mathf.Max(PeakNeckTorque, NeckTorque.magnitude);
            PeakAngularSpeed = Mathf.Max(PeakAngularSpeed, posture.HeadAngular.magnitude);
            if (!Impact.HasValue && _lab.MeasuredImpact is SurfaceImpact contact)
            {
                var impact = new SurfaceImpact(_world.TickCount, contact.Substep, contact.Point, contact.Normal,
                    contact.Impulse, contact.ApproachSpeed, contact.Surface, contact.Material);
                Impact = impact;
                float transmission = _setup.Exposure == ImpactExposure.Silent ? 0f :
                    _setup.Exposure == ImpactExposure.AcousticBarrier ? .001f : 1f;
                float impactYaw = Yaw(_lab.ImpactReceiverRotation);
                Cue = ImpactHearing.Hear(impact, N(_lab.ImpactReceiver), impactYaw, _seed, transmission);
                if (Cue is AuditoryCue heard)
                {
                    YawAtCue = impactYaw;
                    Plan = _world.Home.PlanActiveLook(heard, impactYaw, _setup.Active, _setup.Memory, _setup.InquiryAccess);
                }
            }
            else if (Plan != null)
            {
                LocalSighting = _lab.ViewImpactObject();
                if (LocalSighting.HasValue && FirstVisibleTick == 0) FirstVisibleTick = _world.TickCount;
                Plan.Observe(yaw, LocalSighting);
            }
            // The static control holds its original motor target for the entire trial.
            if (Plan != null && _setup.Active) _lab.AimInvestigation(Plan.RequestedYaw);
            if (Plan?.Confirmed == true) Finish(ImpactConfirmation.Seen);
            else if (Plan?.Exhausted == true || Tick >= 80)
                Finish(Cue.HasValue && (_setup.Memory is not (ImpactMemory.Integrated or ImpactMemory.Reflective) ||
                    _setup.Exposure != ImpactExposure.OpaqueScreen)
                    ? ImpactConfirmation.Miss : ImpactConfirmation.Unavailable);
        }

        void Finish(ImpactConfirmation outcome)
        {
            Outcome = outcome;
            _world.Home.CompleteActiveLook(outcome, FormattableString.Invariant(
                $"Station ticks {Tick}; first visible world tick {FirstVisibleTick}; local bearing {LocalSighting:F2}°; visual corrections {Plan?.Corrections ?? 0}; final yaw {ActualYaw:F2}°."));
            Complete = true;
        }

        public void Dispose()
        {
            if (_disposed) return;
            if (!Complete) Finish(ImpactConfirmation.Unavailable);
            _lab.Dispose();
            _disposed = true;
        }

        public AnatomicalFrame? ReadFrame(BodySegment segment) => _lab.ReadAnatomicalFrame(segment);

        static NVector N(Vector3 v) => new NVector(v.x, v.y, v.z);

        static float Yaw(Quaternion rotation)
        {
            Vector3 forward = rotation * Vector3.forward;
            return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        }
    }
}
