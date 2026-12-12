using DreamMachine.Sim;
using DreamMachine.Social;
using UnityEngine;
using Numerics = System.Numerics;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        public readonly struct NativeMotionEvent
        {
            public readonly int Tick;
            public readonly string Subject, Context;
            public readonly NativeMotionChange Change;
            public readonly HouseholdBodyState Before, After;
            public readonly int PreviousAttachment, Attachment;
            public readonly float Elapsed;
            public readonly float SupportN;

            internal NativeMotionEvent(int tick, string subject, string context, NativeMotionChange change,
                HouseholdBodyState before, HouseholdBodyState after, int previousAttachment, int attachment, float elapsed,
                float supportN)
            {
                Tick = tick; Subject = subject; Context = context; Change = change;
                Before = before; After = after; PreviousAttachment = previousAttachment; Attachment = attachment; Elapsed = elapsed;
                SupportN = supportN;
            }
        }

        const int MotionHistoryCapacity = 256;
        const int VisitorMotionSlot = FamilySeats.Count + (int)HouseholdBody.Count;
        const int LearnerLimbStart = VisitorMotionSlot + 1;
        readonly NativeMotionEvent[] _motionHistory = new NativeMotionEvent[MotionHistoryCapacity];
        readonly (bool Seen, double Time, HouseholdBodyState State, int Attached)[] _motionBaseline =
            new (bool, double, HouseholdBodyState, int)[LearnerLimbStart + 2 * EmbodimentDriver.MotionLimbCount];
        readonly string[] _motionLimbNames = CreateLimbSubjects();
        bool _motionLimbsWereVisible;
        MentorEmbodiment _motionVisitor;
        int _motionEventCount;
        public int NativeMotionEventCount => _motionEventCount;

        public NativeMotionEvent ReadNativeMotionEvent(int sequence)
        {
            if (sequence < System.Math.Max(0, _motionEventCount - MotionHistoryCapacity) || sequence >= _motionEventCount)
                throw new System.ArgumentOutOfRangeException(nameof(sequence));
            return _motionHistory[sequence % MotionHistoryCapacity];
        }

        void ClearNativeMotionBaseline()
        {
            System.Array.Clear(_motionBaseline, 0, _motionBaseline.Length);
            _motionEventCount = 0;
        }

        void ObserveNativeMotion()
        {
            if (_sim.Home == null || _awaitingLifeChoice || _governor.Paused) return;
            double now = _nativeClockOwner == this ? _nativeClock : Time.fixedTimeAsDouble;
            if (_motionLimbsWereVisible && !_researchPresentation)
                System.Array.Clear(_motionBaseline, LearnerLimbStart, _motionLimbNames.Length);
            _motionLimbsWereVisible = _researchPresentation;
            for (int seat = 0; seat < _livingActors.Length; seat++)
            {
                var body = _livingActors[seat]?.Body;
                if (body == null) continue;
                if (seat < FamilySeats.Son)
                {
                    var mentor = body.GetComponent<MentorEmbodiment>();
                    if (mentor == null) continue;
                    Observe(seat, _sim.Home.PersonId(seat), "adult-controller", MentorMotionPose(mentor), 0);
                }
                else
                {
                    var driver = body.GetComponent<EmbodimentDriver>();
                    if (driver == null || driver.MotionRoot == null) continue;
                    string id = _sim.Home.PersonId(seat);
                    int attached = driver.IsHeldByCaregiver ? GetActiveCaregiverSeatForInfant(id) + 2 : 0;
                    string context = attached != 0 ? "caregiver-support" : driver.HasGroundContact ? "support-contact" : "learner-body";
                    Observe(seat, id, context, BodyState(driver.MotionRoot, false), attached,
                        attached != 0 ? driver.CaregiverVerticalForceN : driver.TotalGroundReactionForceN);
                    if (!_researchPresentation) continue;
                    for (int limb = 0; limb < EmbodimentDriver.MotionLimbCount; limb++)
                    {
                        int sample = (seat - FamilySeats.Son) * EmbodimentDriver.MotionLimbCount + limb;
                        var rigidbody = driver.MotionLimb(limb, out float support);
                        if (rigidbody == null) continue;
                        Observe(LearnerLimbStart + sample, _motionLimbNames[sample],
                            limb < 2 ? "learner-hand-anchor" : "learner-foot-reaction", BodyState(rigidbody, false), 0, support);
                    }
                }
            }

            if (_neighbor == null || !ReferenceEquals(_motionVisitor, _neighbor))
            {
                _motionBaseline[VisitorMotionSlot] = default;
                _motionVisitor = _neighbor;
            }
            if (_neighbor != null)
                Observe(VisitorMotionSlot, _neighbor.GetComponent<SegmentedBody>().PersonId, "visitor-controller",
                    MentorMotionPose(_neighbor), 0);

            for (int i = 0; i < _householdBodies.Length; i++)
            {
                var body = _householdBodies[i];
                if (body == null) continue;
                var contact = body.GetComponent<HouseholdPropContact>();
                int attached = contact != null ? contact.AttachmentIdentity : 0;
                string context = attached != 0 ? "grip-joint" :
                    contact != null && DreamMachineApp.HouseholdFixedTime - contact.LastCollisionTime <= .06f ? "recent-collision" : "household-rigidbody";
                Observe(FamilySeats.Count + i, _motionSubjectNames[i], context, BodyState(body, _householdEscaped[i]), attached);
            }

            void Observe(int slot, string subject, string context, HouseholdBodyState measured, int attached, float supportN = 0f)
            {
                var last = _motionBaseline[slot];
                _motionBaseline[slot] = (measured.Valid, now, measured, attached);
                if (!last.Seen) return;
                float elapsed = (float)(now - last.Time);
                var flags = NativeMotionCheck.Compare(last.State, measured, elapsed, last.Attached, attached);
                if (flags == NativeMotionChange.None) return;
                if (slot >= FamilySeats.Son && slot < FamilySeats.Count && (flags & NativeMotionChange.Position) != 0)
                {
                    NativePositionDiscontinuities++;
                    LastNativePositionDiscontinuity = $"tick={_sim.TickCount}, person={subject}, context={context}, " +
                        $"displacement={Numerics.Vector3.Distance(last.State.Position, measured.Position):F3}m";
                }
                _motionHistory[_motionEventCount++ % MotionHistoryCapacity] = new NativeMotionEvent(
                    _sim.TickCount, subject, context, flags, last.State, measured, last.Attached, attached, elapsed, supportN);
            }
        }

        static readonly string[] _motionSubjectNames = System.Enum.GetNames(typeof(HouseholdBody));
        static string[] CreateLimbSubjects()
        {
            var names = new string[2 * EmbodimentDriver.MotionLimbCount];
            for (int learner = 0; learner < 2; learner++)
            for (int limb = 0; limb < EmbodimentDriver.MotionLimbCount; limb++)
                names[learner * EmbodimentDriver.MotionLimbCount + limb] =
                    FamilySeats.Keys[FamilySeats.Son + learner] + "/" + EmbodimentDriver.MotionLimbName(limb);
            return names;
        }
        static HouseholdBodyState MentorMotionPose(MentorEmbodiment mentor) =>
            new HouseholdBodyState(ToNumerics(mentor.WorldPosition),
                ToNumerics(Quaternion.Euler(0f, mentor.YawDegrees, 0f)), ToNumerics(mentor.MotionVelocity),
                ToNumerics(mentor.MotionAngularVelocity), false, false);

        static Numerics.Quaternion ToNumerics(Quaternion value) => new Numerics.Quaternion(value.x, value.y, value.z, value.w);

        readonly Rigidbody[] _householdBodies = new Rigidbody[(int)HouseholdBody.Count];
        readonly HouseholdBodyState[] _householdDefaults = new HouseholdBodyState[(int)HouseholdBody.Count];
        readonly HouseholdBodyState[] _householdPaused = new HouseholdBodyState[(int)HouseholdBody.Count];
        readonly bool[] _householdEscaped = new bool[(int)HouseholdBody.Count];
        PhysicsMaterial _householdWood, _householdRubber;
        const int HouseholdPropLayer = 8;
        readonly System.Collections.Generic.List<(Transform Pivot, Rigidbody Body)> _mentorContactBodies =
            new System.Collections.Generic.List<(Transform, Rigidbody)>();
        bool _householdBodiesPaused, _ballInTransfer;

        Mesh _ballSeamMesh;

        void BuildBallSeam(Transform ball, float radius)
        {
            const int segments = 64;
            const float halfBand = .006f;
            var vertices = new Vector3[segments * 2];
            var normals = new Vector3[vertices.Length];
            var triangles = new int[segments * 6];
            float edgeRadius = Mathf.Sqrt(radius * radius - halfBand * halfBand) + .0008f;
            for (int i = 0; i < segments; i++)
            {
                float angle = i * (2f * Mathf.PI / segments);
                var edge = new Vector3(Mathf.Cos(angle) * edgeRadius, 0f, Mathf.Sin(angle) * edgeRadius);
                int lower = 2 * i, upper = lower + 1, next = (lower + 2) % vertices.Length;
                vertices[lower] = edge + Vector3.down * halfBand;
                vertices[upper] = edge + Vector3.up * halfBand;
                normals[lower] = vertices[lower].normalized;
                normals[upper] = vertices[upper].normalized;
                int t = i * 6;
                triangles[t] = lower; triangles[t + 1] = upper; triangles[t + 2] = next;
                triangles[t + 3] = upper; triangles[t + 4] = next + 1; triangles[t + 5] = next;
            }
            var seam = new GameObject("Ball seam", typeof(MeshFilter), typeof(MeshRenderer));
            seam.transform.SetParent(ball, false);
            _ballSeamMesh = new Mesh { name = "Ball seam", vertices = vertices, normals = normals, triangles = triangles };
            seam.GetComponent<MeshFilter>().sharedMesh = _ballSeamMesh;
            seam.GetComponent<MeshRenderer>().sharedMaterial = CharacterFactory.MakeMaterial(_unlit, CharacterFactory.Hex("#F4D09F"), 0);
        }

        Rigidbody RegisterHouseholdBody(HouseholdBody id, Transform root, float mass)
        {
            var body = root.gameObject.AddComponent<Rigidbody>();
            var contact = root.gameObject.AddComponent<HouseholdPropContact>();
            contact.App = this;
            contact.Id = id;
            foreach (var collider in root.GetComponentsInChildren<Collider>())
                collider.gameObject.layer = HouseholdPropLayer;
            body.mass = mass;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.linearDamping = 0.04f;
            body.angularDamping = 0.09f;
            body.maxAngularVelocity = 40f;
            body.maxLinearVelocity = 16f;
            body.maxDepenetrationVelocity = 2f;
            body.solverIterations = 12;
            body.solverVelocityIterations = 6;
            // Use simulation poses directly for the renderer, contact sensors, and the checkpoint.
            body.interpolation = RigidbodyInterpolation.None;
            _householdBodies[(int)id] = body;
            _householdDefaults[(int)id] = BodyState(body, false);
            return body;
        }

        void BuildMentorContacts(Actor actor)
        {
            Add("leftHand", new Vector3(.09f, .13f, .10f), Vector3.down * .055f);
            Add("rightHand", new Vector3(.09f, .13f, .10f), Vector3.down * .055f);
            Add("leftFoot", new Vector3(.11f, .07f, .22f), new Vector3(0f, -.05f, .065f));
            Add("rightFoot", new Vector3(.11f, .07f, .22f), new Vector3(0f, -.05f, .065f));
            Add("chest", new Vector3(.32f, .28f, .20f), Vector3.zero);

            void Add(string name, Vector3 size, Vector3 center)
            {
                var pivot = actor.Body.RigPivot(name);
                var go = new GameObject(actor.Spec.Id + " " + name + " contact");
                go.transform.SetParent(transform, false);
                go.transform.SetPositionAndRotation(pivot.position, pivot.rotation);
                var collider = go.AddComponent<BoxCollider>();
                collider.size = size;
                collider.center = center;
                collider.excludeLayers = ~(1 << HouseholdPropLayer);
                collider.layerOverridePriority = 10;
                var contact = go.AddComponent<HouseholdMentorContact>();
                contact.PersonId = actor.Spec.Id;
                var body = go.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                _mentorContactBodies.Add((pivot, body));
            }
        }

        void FixedUpdate()
        {
            if (ScriptedHouseholdPhysics || !_ready || _sim?.Home == null) return;
            UpdateMentorContacts(snap: false);
            if (!_governor.Paused && !_awaitingLifeChoice)
            {
                StepPeerResponseSensing();
                CaptureHouseholdPalmSomatics();
                StepSquireManipulation();
                StepDrawingGrip();
                StepPark(Time.fixedDeltaTime);
            }
        }

        void UpdateMentorContacts(bool snap)
        {
            float maxStep = 2.8f * Time.fixedDeltaTime;
            float maxDeg = 360f * Time.fixedDeltaTime;
            foreach (var (pivot, body) in _mentorContactBodies)
            {
                Vector3 targetPos = pivot.position;
                Quaternion targetRot = pivot.rotation;
                if (snap || (targetPos - body.position).sqrMagnitude > .22f * .22f)
                {
                    body.position = targetPos;
                    body.rotation = targetRot;
                }
                else
                {
                    body.MovePosition(Vector3.MoveTowards(body.position, targetPos, maxStep));
                    body.MoveRotation(Quaternion.RotateTowards(body.rotation, targetRot, maxDeg));
                }
            }
        }

        static HouseholdBodyState BodyState(Rigidbody body, bool escaped)
        {
            Quaternion q = body.rotation;
            return new HouseholdBodyState(ToNumerics(body.position), new Numerics.Quaternion(q.x, q.y, q.z, q.w),
                ToNumerics(body.linearVelocity), ToNumerics(body.angularVelocity), body.IsSleeping(), escaped);
        }

        static Numerics.Vector3 ToNumerics(Vector3 v) => new Numerics.Vector3(v.x, v.y, v.z);
        static Vector3 ToUnity(Numerics.Vector3 v) => new Vector3(v.X, v.Y, v.Z);

        static void ApplyBodyState(Rigidbody body, HouseholdBodyState state, bool paused)
        {
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            body.isKinematic = paused;
            body.detectCollisions = true;
            body.position = ToUnity(state.Position);
            var q = state.Rotation;
            body.rotation = new Quaternion(q.X, q.Y, q.Z, q.W);
            body.transform.SetPositionAndRotation(body.position, body.rotation);
            if (paused) return;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.linearVelocity = ToUnity(state.Velocity);
            body.angularVelocity = ToUnity(state.AngularVelocity);
            if (state.Sleeping) body.Sleep();
            else body.WakeUp();
        }

        void RestoreHouseholdBodies()
        {
            if (_sim.Home == null || _householdBodies[0] == null) return;
            if (_walkingEquipmentRoom != null && _householdBodies[(int)HouseholdBody.PushWalker] == null &&
                _sim.Home.ReadPhysicalBody(HouseholdBody.PushWalker, out _))
                BuildWalkingEquipment(_walkingEquipmentRoom);
            _ballInTransfer = false;
            System.Array.Clear(_propContacts, 0, _propContacts.Length);
            _householdBodiesPaused = _governor.Paused || _awaitingLifeChoice;
            for (int i = 0; i < _householdBodies.Length; i++)
            {
                var id = (HouseholdBody)i;
                var body = _householdBodies[i];
                if (body == null) continue;
                if (!_sim.Home.ReadPhysicalBody(id, out var state))
                {
                    state = _householdDefaults[i];
                    if (id == HouseholdBody.Ball)
                    {
                        var ball = _sim.Home.ReadBallPose();
                        state = new HouseholdBodyState(ToNumerics(BallPosition(ball)),
                            new Numerics.Quaternion(ball.Qx, ball.Qy, ball.Qz, ball.Qw),
                            Numerics.Vector3.Zero, Numerics.Vector3.Zero, false, false);
                    }
                    if (id is HouseholdBody.RedBoat or HouseholdBody.StripedBoat)
                    {
                        int toy = id == HouseholdBody.RedBoat ? HouseholdLife.TargetToy : HouseholdLife.SimilarToy;
                        int box = _sim.Home.ReferenceToyPlacement(toy).Box;
                        if (box >= 0)
                        {
                            var crate = _sim.Home.ReadItem(HouseholdLife.FirstSearchBox + box);
                            state = new HouseholdBodyState(new Numerics.Vector3(crate.X, .054f, crate.Z),
                                Numerics.Quaternion.Identity, Numerics.Vector3.Zero, Numerics.Vector3.Zero, false, false);
                        }
                    }
                    int lidBox = (int)id - (int)HouseholdBody.CedarLid;
                    bool openSearchLid = (uint)lidBox < HouseholdLife.SearchBoxCount &&
                        _sim.Home.ReadItem(HouseholdLife.FirstSearchBox + lidBox).Value >= 4;
                    if (openSearchLid || id == HouseholdBody.BoxLid && _sim.Home.ReadItem(3).Value != 0)
                    {
                        var open = Quaternion.Euler(-73f, 0f, 0f);
                        state = new HouseholdBodyState(state.Position, new Numerics.Quaternion(open.x, open.y, open.z, open.w),
                            Numerics.Vector3.Zero, Numerics.Vector3.Zero, false, false);
                    }
                }
                _householdEscaped[i] = state.Escaped;
                _householdPaused[i] = state;
                ApplyBodyState(body, state, _householdBodiesPaused);
            }
            RestoreWalkerAxles(_householdBodiesPaused);
            Physics.SyncTransforms();
            ObserveHouseholdBodies();
        }

        void SetHouseholdBodiesPaused(bool paused)
        {
            if (paused == _householdBodiesPaused || _householdBodies[0] == null) return;
            for (int i = 0; i < _householdBodies.Length; i++)
            {
                var body = _householdBodies[i];
                if (body == null || (i == 0 && _ballInTransfer)) continue;
                if (paused) _householdPaused[i] = BodyState(body, _householdEscaped[i]);
                ApplyBodyState(body, _householdPaused[i], paused);
            }
            SetWalkerWheelsPaused(paused);
            SetWorkshopPaused(paused);
            _householdBodiesPaused = paused;
        }

        void ObserveHouseholdBodies()
        {
            var home = _sim.Home;
            if (home == null || _householdBodies[0] == null) return;
            for (int i = 0; i < _householdBodies.Length; i++)
            {
                var body = _householdBodies[i];
                if (body == null || (i == 0 && _ballInTransfer)) continue;
                Vector3 pos = body.position;
                if (!_householdEscaped[i] && (pos.y < -0.25f || Mathf.Abs(pos.x) > 16f || Mathf.Abs(pos.z) > 16f))
                {
                    _householdEscaped[i] = true;
                    Debug.LogError($"Household physics failure at tick {_sim.TickCount}: {(HouseholdBody)i} left the world at {pos}.", body);
                }
                var sample = _householdBodiesPaused ? _householdPaused[i] : BodyState(body, _householdEscaped[i]);
                if (sample.Valid) home.ObservePhysicalBody((HouseholdBody)i, sample);
                var candidate = _propContacts[i];
                if (!candidate.Pending) continue;
                if (DreamMachineApp.HouseholdFixedTime > candidate.Deadline || _householdEscaped[i])
                    _propContacts[i] = default;
                else if (!_householdBodiesPaused && (Vector3.Distance(pos, candidate.Position) >= .015f ||
                    Quaternion.Angle(body.rotation, candidate.Rotation) >= 8f))
                {
                    home.ObserveObjectContact(candidate.Actor, (HouseholdBody)i);
                    _propContacts[i] = default;
                }
            }
        }

        readonly (bool Pending, int Actor, Vector3 Position, Quaternion Rotation, float Deadline)[] _propContacts =
            new (bool, int, Vector3, Quaternion, float)[(int)HouseholdBody.Count];

        internal bool ObservePropCollision(HouseholdBody id, Collision collision)
        {
            int i = (int)id;
            if (_householdBodiesPaused || (id == HouseholdBody.Ball && _ballInTransfer) ||
                _householdEscaped[i] || collision.contactCount == 0) return false;
            var person = collision.collider.GetComponentInParent<SegmentedBody>();
            var mentor = collision.collider.GetComponent<HouseholdMentorContact>();
            string actor = person != null ? person.PersonId : mentor != null ? mentor.PersonId : null;
            if (actor == null) return false;
            bool palmContact = collision.collider.GetComponent<GraspPoint>() != null;
            if (!palmContact && collision.impulse.magnitude < .00005f) return false;
            int seat = _sim.Home.FindPerson(actor);
            if (seat < 0) return false;
            var body = _householdBodies[i];
            _propContacts[i] = (true, seat, body.position, body.rotation, DreamMachineApp.HouseholdFixedTime + .18f);
            return true;
        }

        void UpdateBallTransferBody()
        {
            var body = _householdBodies[(int)HouseholdBody.Ball];
            if (body == null) return;
            bool transferring = _sim.Home.BallTransferRunning && _practiceHand != null;
            if (transferring)
            {
                if (!_ballInTransfer)
                {
                    body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                    body.isKinematic = true;
                    body.detectCollisions = false;
                    _ballInTransfer = true;
                }
                body.transform.SetPositionAndRotation(_ballOrigin + _practiceHand.ObjectPosition, _practiceHand.ObjectRotation);
            }
            else if (_ballInTransfer)
            {
                _ballInTransfer = false;
                var pose = _sim.Home.ReadBallTransferPose();
                var state = new HouseholdBodyState(ToNumerics(BallPosition(pose)),
                    new Numerics.Quaternion(pose.Qx, pose.Qy, pose.Qz, pose.Qw),
                    Numerics.Vector3.Zero, Numerics.Vector3.Zero, false, false);
                _householdPaused[0] = state;
                ApplyBodyState(body, state, _householdBodiesPaused);
                _sim.Home.ObservePhysicalBody(HouseholdBody.Ball, state);
            }
        }
    }
}
