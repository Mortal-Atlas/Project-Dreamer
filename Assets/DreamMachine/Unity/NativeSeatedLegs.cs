using System;
using DreamMachine.Body;
using DreamMachine.Sim;
using UnityEngine;
using JointDrive = DreamMachine.UnityBridge.NativeLowerBodyLab.JointDrive;
using NVector2 = System.Numerics.Vector2;

namespace DreamMachine.UnityBridge
{
    [Flags]
    public enum SeatedDemandChannels : byte
    {
        Neither = 0, LegGeometry = 1, TorsoLean = 2, Both = LegGeometry | TorsoLean
    }

    [Flags]
    public enum SagittalLegDemand : byte { Neither, Extension, Span, Both = Extension | Span }

    public readonly struct PelvisBenchSetup
    {
        public readonly PelvicSupportMode Mode;
        public readonly float SeatHeight, Stagger, InitialOffset, Tone, SeatDepth;
        public readonly SeatedDemandChannels Channels;
        public readonly SagittalLegDemand Sagittal;

        public PelvisBenchSetup(PelvicSupportMode mode, float seatHeight = 0f, float stagger = 0f,
            float initialOffset = 0f, float tone = 1f, float seatDepth = .23f,
            SeatedDemandChannels channels = SeatedDemandChannels.Both, SagittalLegDemand sagittal = SagittalLegDemand.Both)
        {
            if (!(mode >= PelvicSupportMode.Anchored && mode <= PelvicSupportMode.Anticipatory &&
                Mathf.Abs(seatHeight) <= .028f && Mathf.Abs(stagger) <= .045f &&
                Mathf.Abs(initialOffset) <= .024f && tone >= .65f && tone <= 1.25f &&
                seatDepth >= .18f && seatDepth <= .29f && (channels & ~SeatedDemandChannels.Both) == 0 &&
                (sagittal & ~SagittalLegDemand.Both) == 0))
                throw new ArgumentOutOfRangeException(nameof(mode));
            Mode = mode; SeatHeight = seatHeight; Stagger = stagger; InitialOffset = initialOffset; Tone = tone;
            SeatDepth = seatDepth; Channels = channels; Sagittal = sagittal;
        }
    }

    public readonly struct SupportContact
    {
        public readonly float Normal, Tangent, Duration, Slip;
        public readonly Vector3 Point;
        public readonly bool Loaded;

        public SupportContact(float normal, float tangent, float duration, float slip, Vector3 point, bool loaded)
        { Normal = normal; Tangent = tangent; Duration = duration; Slip = slip; Point = point; Loaded = loaded; }
    }

    public readonly struct PelvisReading
    {
        public readonly PelvicSupportMode Mode;
        public readonly Vector3 Position, Velocity, Center, EstimatedCenter, SafetyForce, SafetyTorque, Demand, SeatPosition;
        public readonly Quaternion Rotation;
        public readonly SupportContact Seat, Left, Right;
        public readonly float SeatHeight, TargetFeet, Work, Effort, CollisionSeconds, CollisionImpulse, Penetration, SafetyImpulse, GuardAngularImpulse;

        public PelvisReading(PelvicSupportMode mode, Vector3 position, Quaternion rotation, Vector3 velocity, Vector3 center,
            Vector3 estimatedCenter, Vector3 safetyForce, Vector3 safetyTorque, Vector3 demand, Vector3 seatPosition,
            SupportContact seat, SupportContact left, SupportContact right,
            float seatHeight, float targetFeet, float work, float effort, float collisionSeconds, float collisionImpulse, float penetration,
            float safetyImpulse, float guardAngularImpulse)
        {
            Mode = mode; Position = position; Rotation = rotation; Velocity = velocity; Center = center;
            EstimatedCenter = estimatedCenter; SafetyForce = safetyForce; Demand = demand;
            SafetyTorque = safetyTorque;
            SeatPosition = seatPosition;
            Seat = seat; Left = left; Right = right; SeatHeight = seatHeight; TargetFeet = targetFeet;
            Work = work; Effort = effort; CollisionSeconds = collisionSeconds; CollisionImpulse = collisionImpulse;
            Penetration = penetration; SafetyImpulse = safetyImpulse;
            GuardAngularImpulse = guardAngularImpulse;
        }
    }

    // The C-series joint drive is reused with seated geometry and angular limits.
    // The only external limits on an H10 moving pelvis are an unpowered travel envelope.
    internal sealed class NativeSeatedLegs
    {
        readonly PelvisBenchSetup _setup;
        readonly Rigidbody _pelvis;
        readonly ConfigurableJoint _guard;
        readonly Collider _seat, _floor, _pelvisShape;
        readonly BoxCollider[] _shapes = new BoxCollider[6];
        readonly Rigidbody[] _legs = new Rigidbody[6];
        readonly JointDrive[] _drives = new JointDrive[6];
        readonly GroundedGait.Leg[] _rest = new GroundedGait.Leg[2];
        readonly Vector3[] _hip = new Vector3[2], _foot = new Vector3[2];
        readonly Contact[] _contacts = new Contact[3];
        readonly float _thigh, _shin, _ankle;
        readonly Vector3 _origin;
        Rigidbody[] _upper;
        SeatedLoadCommand _plan;
        Vector3 _demand, _safety, _safetyTorque, _estimated;
        Vector3 _filteredSupport;
        float _lift, _bias;
        float _work, _effort, _collisionSeconds, _collisionImpulse, _depth, _safetyImpulse, _angularImpulse;
        bool _collision;

        public bool Movable => _guard != null;
        bool DemandsLegGeometry => (_setup.Channels & SeatedDemandChannels.LegGeometry) != 0;
        public Quaternion Lean => (_setup.Channels & SeatedDemandChannels.TorsoLean) != 0
            ? Quaternion.Euler(8f * _demand.z, 0f, -7f * _demand.x)
            : Quaternion.identity;
        public PelvisReading Reading { get; private set; }

        public NativeSeatedLegs(PelvisBenchSetup setup, HumanoidDimensions anatomy, Rigidbody pelvis, Collider seat, Collider floor,
            Func<string, Vector3, float, Rigidbody> body, PhysicsMaterial material)
        {
            _setup = setup; _pelvis = pelvis; _seat = seat; _floor = floor; _pelvisShape = pelvis.GetComponent<Collider>();
            _origin = pelvis.position;
            _thigh = anatomy.Thigh * .55f;
            _shin = anatomy.Shin * .55f;
            _ankle = anatomy.AnkleHeight * .68f;
            for (int side = 0; side < 2; side++)
            {
                int start = side * 3;
                float handed = side == 0 ? -1f : 1f;
                string name = side == 0 ? "body.left." : "body.right.";
                var hip = _origin + new Vector3(handed * .079f, -.018f, .034f);
                var ankle = new Vector3(hip.x, _ankle + .001f, hip.z + .196f + handed * setup.Stagger);
                _hip[side] = hip;
                _foot[side] = ankle;
                var rest = _rest[side] = GroundedGait.FitLeg(_thigh, _shin, hip.y - ankle.y, ankle.z - hip.z);
                var upper = Quaternion.Euler(rest.Hip * Mathf.Rad2Deg, 0f, 0f);
                var lower = Quaternion.Euler((rest.Hip + rest.Knee) * Mathf.Rad2Deg, 0f, 0f);
                var knee = hip + upper * (Vector3.down * _thigh);
                float footLength = anatomy.Foot * .68f;
                float width = footLength * .47f;
                // Keep the proximal collision shell clear of the seated torso while retaining the physical hip anchor.
                _legs[start] = Link(start, name + "thigh", Vector3.Lerp(hip, knee, .67f), upper,
                    new Vector3(.86f * width, .58f * _thigh, .84f * width), 1.15f, body, material);
                _legs[start + 1] = Link(start + 1, name + "shin", (knee + ankle) * .5f, lower,
                    new Vector3(.72f * width, .74f * _shin, .72f * width), .65f, body, material);
                _legs[start + 2] = Link(start + 2, name + "foot", ankle + new Vector3(0f, -.5f * _ankle, .24f * footLength),
                    Quaternion.identity, new Vector3(width, _ankle, footLength), .45f, body, material);
                _drives[start] = new JointDrive(name + "hip", pelvis, _legs[start], hip, rest.Hip, -2.23f, -.25f, 21f, .30f, 9f);
                _drives[start + 1] = new JointDrive(name + "knee", _legs[start], _legs[start + 1], knee, rest.Knee, .50f, 2.45f, 19f);
                _drives[start + 2] = new JointDrive(name + "ankle", _legs[start + 1], _legs[start + 2], ankle,
                    rest.Ankle, -1.14f, .95f, 12f, .28f, 7f);
            }
            if (_setup.Mode != PelvicSupportMode.Anchored)
            {
                _pelvis.isKinematic = false;
                _pelvis.ResetCenterOfMass(); _pelvis.ResetInertiaTensor();
                _pelvis.maxAngularVelocity = 7f;
                _guard = pelvis.gameObject.AddComponent<ConfigurableJoint>();
                _guard.autoConfigureConnectedAnchor = false; _guard.connectedAnchor = _origin;
                _guard.xMotion = _guard.yMotion = _guard.zMotion = ConfigurableJointMotion.Limited;
                _guard.linearLimit = new SoftJointLimit { limit = .105f, contactDistance = .004f };
                _guard.angularXMotion = _guard.angularYMotion = _guard.angularZMotion = ConfigurableJointMotion.Limited;
                _guard.lowAngularXLimit = new SoftJointLimit { limit = -22f };
                _guard.highAngularXLimit = new SoftJointLimit { limit = 22f };
                _guard.angularYLimit = new SoftJointLimit { limit = 18f };
                _guard.angularZLimit = new SoftJointLimit { limit = 20f };
            }
            Sample();
        }

        Rigidbody Link(int i, string name, Vector3 position, Quaternion rotation, Vector3 size, float mass,
            Func<string, Vector3, float, Rigidbody> body, PhysicsMaterial material)
        {
            var part = body(name, position, mass);
            part.transform.rotation = rotation;
            part.rotation = rotation;
            var shape = part.gameObject.AddComponent<BoxCollider>();
            shape.size = size; shape.contactOffset = .001f; shape.sharedMaterial = material; shape.providesContacts = true;
            part.ResetCenterOfMass(); part.ResetInertiaTensor();
            _shapes[i] = shape;
            return part;
        }

        public void SetUpperBodies(params Rigidbody[] bodies) => _upper = bodies;

        public void Prepare(Vector3 intended, Vector3? explicitDemand, float carriedWeight)
        {
            var momentum = _pelvis.linearVelocity;
            var offset = _estimated - _origin;
            var command = explicitDemand ?? new Vector3(Mathf.Clamp((intended.x - _origin.x) * 2.1f, -.65f, .65f),
                0f, Mathf.Clamp((intended.z + .40f) * 2.1f, -.24f, .68f));
            var demand = new NVector2(command.x, command.z);
            _filteredSupport = Vector3.Lerp(_filteredSupport, new Vector3(Reading.Seat.Normal, Reading.Left.Normal, Reading.Right.Normal), .24f);
            _plan = SeatedLoadTransfer.Plan(_setup.Mode, demand, _filteredSupport.x, _filteredSupport.y, _filteredSupport.z,
                new NVector2(offset.x + .06f * momentum.x, offset.z + .06f * momentum.z), carriedWeight);
            _demand = Vector3.MoveTowards(_demand, new Vector3(_plan.Lean.X, 0f, _plan.Lean.Y), .13f);
            // A research ablation keeps neutral load feedback while withholding the changed leg geometry.
            var legInput = DemandsLegGeometry ? new NVector2(demand.X, 0f) : NVector2.Zero;
            bool extension = (_setup.Sagittal & SagittalLegDemand.Extension) != 0;
            var legPlan = DemandsLegGeometry && extension ? _plan : SeatedLoadTransfer.Plan(_setup.Mode, legInput,
                _filteredSupport.x, _filteredSupport.y, _filteredSupport.z,
                new NVector2(offset.x + .06f * momentum.x, offset.z + .06f * momentum.z), carriedWeight);
            _lift = Mathf.MoveTowards(_lift, legPlan.Lift, .0012f);
            _bias = Mathf.MoveTowards(_bias, legPlan.Bias, .0008f);
            for (int i = 0; i < _contacts.Length; i++) _contacts[i].BeginTick();
        }

        public void Drive(float dt)
        {
            _collision = false;
            var legDemand = DemandsLegGeometry ? _demand : Vector3.zero;
            float sagittalSpan = (_setup.Sagittal & SagittalLegDemand.Span) != 0 ? .052f * legDemand.z : 0f;
            for (int side = 0; side < 2; side++)
            {
                int start = side * 3;
                float handed = side == 0 ? -1f : 1f;
                var hip = _hip[side];
                var foot = _foot[side];
                float elevation = _lift + handed * _bias;
                var rest = _setup.Mode < PelvicSupportMode.Reactive ? _rest[side] :
                    GroundedGait.FitLeg(_thigh, _shin, hip.y - foot.y + elevation, foot.z - hip.z - sagittalSpan);
                float roll = -.10f * legDemand.x;
                DriveJoint(start, rest.Hip, roll, dt);
                DriveJoint(start + 1, rest.Knee, 0f, dt);
                DriveJoint(start + 2, rest.Ankle, -roll, dt);
            }
        }

        void DriveJoint(int joint, float pitch, float roll, float dt)
        {
            var drive = _drives[joint];
            drive.Apply(true, 0f, roll, pitch, 0f, dt, _setup.Tone * (_setup.Mode == PelvicSupportMode.Passive ? .65f : .91f));
            _work += (Mathf.Abs(drive.Torque * drive.Velocity) + Mathf.Abs(drive.RollTorque * drive.RollVelocity)) * dt;
            _effort += (Mathf.Abs(drive.Torque) + Mathf.Abs(drive.RollTorque)) * dt;
        }

        public void Disturb(Vector3 impulse)
        { if (Movable && impulse != Vector3.zero) _pelvis.AddForce(impulse, ForceMode.Impulse); }

        public void EndSubstep(float dt)
        {
            if (_collision) _collisionSeconds += dt;
            _safety = _guard == null ? Vector3.zero : _guard.currentForce;
            _safetyTorque = _guard == null ? Vector3.zero : _guard.currentTorque;
            _safetyImpulse += _safety.magnitude * dt;
            _angularImpulse += _safetyTorque.magnitude * dt;
            for (int i = 0; i < _contacts.Length; i++) _contacts[i].EndSubstep(dt);
        }

        public void Sample(Rigidbody ball = null)
        {
            _depth = Mathf.Max(_depth, Mathf.Max(-_shapes[2].bounds.min.y, -_shapes[5].bounds.min.y));
            Vector3 center = Vector3.zero;
            float mass = 0f;
            AddMass(_pelvis, ref center, ref mass);
            foreach (var body in _legs) AddMass(body, ref center, ref mass);
            if (_upper != null) foreach (var body in _upper) AddMass(body, ref center, ref mass);
            if (ball != null) AddMass(ball, ref center, ref mass);
            // Ideal pelvic proprioception and a fixed seated mass calibration, with no true COM fed back.
            _estimated = _pelvis.position + _pelvis.rotation * new Vector3(0f, .105f, .048f);
            Reading = new PelvisReading(_setup.Mode, _pelvis.position, _pelvis.rotation, _pelvis.linearVelocity, center / mass,
                _estimated, _safety, _safetyTorque, _demand, _seat.transform.position,
                _contacts[0].Read(), _contacts[1].Read(), _contacts[2].Read(),
                _setup.SeatHeight, _plan.TargetFeet, _work, _effort, _collisionSeconds, _collisionImpulse, _depth, _safetyImpulse, _angularImpulse);
        }

        static void AddMass(Rigidbody body, ref Vector3 sum, ref float mass)
        { sum += body.mass * body.worldCenterOfMass; mass += body.mass; }

        public Collider ColliderById(int id)
        {
            if (_pelvisShape.GetInstanceID() == id) return _pelvisShape;
            foreach (var shape in _shapes) if (shape.GetInstanceID() == id) return shape;
            return null;
        }

        public (Vector3 Position, Quaternion Rotation, Vector3 Size) Part(int index) =>
            (_legs[index].position, _legs[index].rotation, _shapes[index].size);

        public Collider SoleCollider(bool right) => _shapes[right ? 5 : 2];
        public Transform SegmentFrame(BodySegment segment) => segment switch
        {
            BodySegment.LeftThigh => _legs[0].transform, BodySegment.LeftShin => _legs[1].transform,
            BodySegment.LeftFoot => _legs[2].transform, BodySegment.RightThigh => _legs[3].transform,
            BodySegment.RightShin => _legs[4].transform, BodySegment.RightFoot => _legs[5].transform,
            _ => null
        };

        public void Record(Collider a, Collider b, Vector3 point, Vector3 impulse, Vector3 normal)
        {
            float normalForce = Mathf.Abs(Vector3.Dot(impulse, normal));
            if (normalForce < .00001f || a == null || b == null) return;
            Collider body = a == _floor || a == _seat ? b : a;
            bool floor = a == _floor || b == _floor;
            bool seat = a == _seat || b == _seat;
            int region = seat ? 0 : floor && body == _shapes[2] ? 1 : floor && body == _shapes[5] ? 2 : -1;
            if (region >= 0)
            {
                var speed = body.attachedRigidbody.GetPointVelocity(point);
                _contacts[region].Add(normalForce, Vector3.ProjectOnPlane(impulse, normal).magnitude,
                    Vector3.ProjectOnPlane(speed, normal).magnitude, point);
                if (region > 0) return;
            }
            else
            {
                _collision = true;
                _collisionImpulse += normalForce;
            }
            var x = a.transform; var y = b.transform;
            if (Physics.ComputePenetration(a, x.position, x.rotation, b, y.position, y.rotation, out _, out float depth))
                _depth = Mathf.Max(_depth, depth);
        }

        struct Contact
        {
            float _normal, _tangent, _duration, _slip;
            Vector3 _moment;
            bool _touch;

            public void BeginTick()
            { _normal = _tangent = _slip = 0f; _moment = Vector3.zero; _touch = false; }
            public void Add(float normal, float tangent, float slip, Vector3 point)
            { _normal += normal; _tangent += tangent; _moment += normal * point; _slip = Mathf.Max(_slip, slip); _touch = true; }
            public void EndSubstep(float dt)
            { if (_touch) _duration += dt; _touch = false; }
            public SupportContact Read() => new SupportContact(_normal / WorldSimulation.Dt, _tangent / WorldSimulation.Dt, _duration,
                _slip, _normal > .001f ? _moment / _normal : Vector3.zero, _normal > .015f);
        }
    }
}
