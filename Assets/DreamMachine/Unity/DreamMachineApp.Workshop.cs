using System.Collections.Generic;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Vision;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        readonly HashSet<HouseholdPropContact> _workshopBodies = new HashSet<HouseholdPropContact>();
        readonly Dictionary<Rigidbody, HouseholdBodyState> _pausedWorkshop = new Dictionary<Rigidbody, HouseholdBodyState>();

        void BuildInvestigationWorkshop(Transform room)
        {
            var workshop = new GameObject("Investigation materials").transform;
            workshop.SetParent(room, false);
            workshop.localPosition = new Vector3(1.32f, 0f, .94f);
            var cup = NewPiece("Open wooden cup", 0f);
            Box(cup, .116f, .095f, "#527F87");
            FinishPiece(cup, .11f);
            var pebble = NewPiece("Rounded stone", .22f);
            SolidPiece(pebble, PrimitiveType.Sphere, "Stone surface", Vector3.up * .037f,
                new Vector3(.12f, .071f, .091f), "#737663");
            FinishPiece(pebble, .25f);
            var scoop = NewPiece("Wooden scoop", .44f);
            SolidPiece(scoop, PrimitiveType.Sphere, "Scoop bowl", new Vector3(0f, .021f, .048f),
                new Vector3(.081f, .037f, .075f), "#CDA55F");
            SolidPiece(scoop, PrimitiveType.Cube, "Handle", new Vector3(0f, .022f, -.041f),
                new Vector3(.031f, .026f, .12f), "#CDA55F");
            FinishPiece(scoop, .08f);

            Transform NewPiece(string pieceName, float offset)
            {
                var piece = new GameObject(pieceName).transform;
                piece.SetParent(workshop, false);
                piece.localPosition = new Vector3(offset, .016f, 0f);
                return piece;
            }

            void FinishPiece(Transform piece, float mass)
            {
                foreach (var collider in piece.GetComponentsInChildren<Collider>())
                    collider.gameObject.layer = HouseholdPropLayer;
                var body = piece.gameObject.AddComponent<Rigidbody>();
                body.mass = mass;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                _workshopBodies.Add(piece.gameObject.AddComponent<HouseholdPropContact>());
            }
        }

        void SetWorkshopPaused(bool paused)
        {
            if (paused)
            {
                foreach (var prop in _workshopBodies)
                {
                    if (prop == null) continue;
                    var body = prop.GetComponent<Rigidbody>();
                    var state = BodyState(body, false);
                    _pausedWorkshop[body] = state;
                    ApplyBodyState(body, state, true);
                }
                return;
            }
            foreach (var pair in _pausedWorkshop)
                if (pair.Key != null) ApplyBodyState(pair.Key, pair.Value, false);
            _pausedWorkshop.Clear();
        }

        bool ConsiderWorkshopReach(int seat, EmbodimentDriver driver, InfantState infant,
            CameraWorldModel.ImageTrack track, HouseholdPropContact prop)
        {
            var actor = _livingActors[seat];
            var attention = actor.State.ObjectAttention;
            if (attention.Focus != track.Id || attention.Samples < 3 || _sim.TickCount - attention.LastTick > 12)
            {
                TraceInquiry(seat, InquiryGate.WorkshopReachNotReady, track.Id);
                return false;
            }
            if (!BeginManipulation(seat, driver, infant, ManipulationIntent.Explore,
                traceInquiry: _traceInquiry ? track.Id : 0, workshop: prop.GetComponent<Rigidbody>()))
            {
                TraceInquiry(seat, InquiryGate.WorkshopReachRejected, track.Id);
                return false;
            }
            TraceInquiry(seat, InquiryGate.WorkshopReachStarted, track.Id);
            var attempt = _squireAttempts[seat - FamilySeats.Son];
            attempt.WorkshopTrack = track.Id;
            attempt.WorkshopPercept = attention.Percept;
            attempt.WorkshopPrediction = _sim.ForecastObjectEffect(seat, ObjectTrial.LiftClearance, attention.Percept);
            ReflectiveInquiry.RecordDecision(actor.State.Library, "object:LiftClearance:Visual",
                attempt.WorkshopPrediction, _sim.TickCount, "self-initiated native workshop reach");
            return true;
        }

        bool IsNearWorkshop(Vector3 head)
        {
            foreach (var prop in _workshopBodies)
                if (prop != null && (prop.transform.position - head).sqrMagnitude <= .81f) return true;
            return false;
        }

        void ObserveWorkshopFixation(Actor actor)
        {
            if (_sim.Home == null || _sim.IsNight || _workshopBodies.Count == 0) return;
            int seat = _sim.Home.FindPerson(actor.Spec.Id);
            if (seat < FamilySeats.Son) return;
            if (_traceInquiry) TraceWorkshopView(actor, seat);
            if (!IsNearWorkshop(actor.ReachViewOrigin)) return;
            var eyes = actor.State.Ocular;
            if (eyes == null || eyes.Mode != OcularMode.Adaptive || eyes.FixationConfidence < .55f) return;
            CameraWorldModel.ImageTrack track = null;
            foreach (var candidate in actor.State.CameraModel.Tracks)
            {
                if (candidate.Id != eyes.FixatedTrack || candidate.MissedViews != 0 ||
                    candidate.Tick != actor.ReachViewTick || candidate.Confidence < .55f)
                    continue;
                track = candidate;
                break;
            }
            if (track == null || !ResolveRetinalRegion(actor, track, out var marker, out _) || !_workshopBodies.Contains(marker))
                return;
            TraceInquiry(seat, InquiryGate.WorkshopFixated, track.Id);
            var cue = new SensoryFeatureCue(((track.Rgb >> 16) & 255) / 255f,
                ((track.Rgb >> 8) & 255) / 255f, (track.Rgb & 255) / 255f,
                Mathf.Clamp01(Mathf.Max(track.Width, track.Height)), 0f, salience: track.Confidence);
            var percept = new ObjectPercept(ObjectSenses.Visual, cue, 0f, 0f, 0f);
            if (_sim.ObserveObjectAttention(seat, track.Id, percept, Mathf.Min(track.Confidence, eyes.FixationConfidence)))
                TraceInquiry(seat, InquiryGate.WorkshopEncoded, track.Id);
            if (actor.State.ObjectAttention.ReinspectionTarget(_sim.TickCount) == track.Id &&
                track.EstimatedDepth is float depth && track.DepthConfidence >= .20f && depth > 0f && depth <= .75f)
            {
                float aspect = (float)BinocularVision.Width / BinocularVision.Height;
                Vector3 retinalRay = new Vector3((2f * track.X - 1f) * EyeProjectionTangent * aspect,
                    (2f * track.Y - 1f) * EyeProjectionTangent, 1f);
                actor.WorkshopSightPoint = actor.ReachViewOrigin + actor.ReachViewRotation * (depth * retinalRay);
                actor.WorkshopSightTick = _sim.TickCount;
            }
        }

        bool TryWorkshopApproach(int seat, Vector3 position, InfantState infant, out Vector3 goal, out float score)
        {
            var actor = _livingActors[seat];
            goal = default;
            score = 0f;
            if (actor == null || actor.WorkshopSightTick < 0 || _sim.TickCount - actor.WorkshopSightTick > 12 ||
                infant.NeedsCaregiverAttention || infant.PersistentCuriosity < .52f) return false;
            var sight = actor.WorkshopSightPoint;
            if (sight.x < -1.35f || sight.x > 1.35f || sight.z < .85f || sight.z > 2.05f) return false;
            var delta = new Vector3(sight.x - position.x, 0f, sight.z - position.z);
            float distance = delta.magnitude;
            if (distance < .5f || distance > .85f) return false;
            goal = new Vector3(sight.x, 0f, sight.z) - delta.normalized * .22f;
            score = 2f - distance + .2f * infant.PersistentCuriosity;
            return true;
        }

        void TraceWorkshopView(Actor actor, int seat)
        {
            const float aspect = (float)BinocularVision.Width / BinocularVision.Height;
            float tangent = EyeProjectionTangent;
            bool withinView = false;
            foreach (var marker in _workshopBodies)
            {
                if (marker == null) continue;
                Vector3 offset = ClosestSurface(marker.GetComponent<Rigidbody>(), actor.ReachViewOrigin) - actor.ReachViewOrigin;
                Vector3 view = Quaternion.Inverse(actor.ReachViewRotation) * offset;
                if (view.z <= 0f || Mathf.Abs(view.x) > view.z * tangent * aspect || Mathf.Abs(view.y) > view.z * tangent)
                {
                    TraceInquiry(seat, InquiryGate.WorkshopOutsideView);
                    continue;
                }
                withinView = true;
                if (!ReadTouchableRay(actor, actor.ReachViewOrigin, offset.normalized, out var hit, out var gate) || hit != marker)
                {
                    TraceInquiry(seat, offset.magnitude > .75f ? InquiryGate.WorkshopOutOfRange : InquiryGate.WorkshopOccluded,
                        details: gate.ToString());
                    continue;
                }
                TraceInquiry(seat, InquiryGate.WorkshopInView);
                bool tracked = false;
                foreach (var track in actor.State.CameraModel.Tracks)
                {
                    if (track.MissedViews != 0 || track.Tick != actor.ReachViewTick ||
                        !ResolveRetinalRegion(actor, track, out var trackedProp, out _) || trackedProp != marker) continue;
                    tracked = true;
                    var eyes = actor.State.Ocular;
                    if (eyes == null || eyes.FixationConfidence < .55f || eyes.FixatedTrack != track.Id)
                        TraceInquiry(seat, InquiryGate.WorkshopNotFixated, track.Id);
                    break;
                }
                if (!tracked) TraceInquiry(seat, InquiryGate.WorkshopUntracked);
            }
            if (withinView && IsNearWorkshop(actor.ReachViewOrigin)) TraceInquiry(seat, InquiryGate.WorkshopInRange);
        }

        void SampleWorkshopReach(int seat, SquireAttempt attempt, bool grip)
        {
            if (attempt.WorkshopObserved) return;
            var actor = _livingActors[seat];
            var head = actor.Body.RigPivot("head");
            if (head == null || Vector3.Dot(head.forward, (attempt.Body.position - head.position).normalized) < .70f ||
                !SeesProp(actor.Body, head.position, attempt.Body)) return;
            _sim.MaintainObjectAttention(seat, attempt.WorkshopTrack);
            bool assisted = attempt.Plan.Initiation == ManipulationInitiation.ControlledMotor;
            if (!attempt.WorkshopTouchRecorded && attempt.Palm.ContactSteps >= 2)
            {
                BodySegment palm = attempt.Palm == attempt.Driver.Palm(true) ? BodySegment.RightHand : BodySegment.LeftHand;
                attempt.WorkshopTouchRecorded = _sim.ObserveObjectTouch(seat, attempt.WorkshopTrack, palm,
                    attempt.Palm.PeakContactForce, attempt.Palm.ContactSteps * Time.fixedDeltaTime,
                    ToNumerics(attempt.Palm.LocalContactPoint), assisted);
            }
            bool cleared = attempt.Plan.ReleasedFromLift;
            bool stalled = attempt.Plan.Completed && attempt.Plan.Outcome == ManipulationOutcome.Misplaced;
            if (!grip || (!cleared && !stalled)) return;
            if (!attempt.WorkshopConsequenceSeen)
                TraceInquiry(seat, InquiryGate.WorkshopConsequence, attempt.WorkshopTrack, cleared ? "cleared" : "held but stalled");
            attempt.WorkshopConsequenceSeen = true;
            attempt.WorkshopObserved = _sim.ObserveObjectEffect(seat, attempt.WorkshopTrack, ObjectTrial.LiftClearance,
                attempt.WorkshopPercept, cleared, .75f, attempt.WorkshopPrediction, assisted);
            if (attempt.WorkshopObserved) TraceInquiry(seat, InquiryGate.WorkshopOutcomeAdmitted, attempt.WorkshopTrack);
        }

        void RecordWorkshopReach(int seat, AgentPersistentState learner, SquireAttempt attempt)
        {
            bool touched = attempt.Palm.ContactCount > attempt.ContactAtStart || attempt.Plan.Grasped;
            TraceInquiry(seat, InquiryGate.WorkshopReachFinished, attempt.WorkshopTrack,
                $"{attempt.Plan.Outcome}; contact={touched}");
            learner.Library.AppendExperience($"workshop:reach:{_sim.TickCount}", "Workshop reach",
                $"Native reach outcome {attempt.Plan.Outcome}; contact {touched}; observed clearance {attempt.WorkshopObserved}",
                touched ? .70f : .45f, _sim.TickCount, attempt.Plan.Initiation.ToString());
        }
    }
}
