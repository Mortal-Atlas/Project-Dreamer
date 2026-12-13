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
        readonly (Rigidbody Anchor, Rigidbody Surface)[] _matActivitySurfaces = new (Rigidbody, Rigidbody)[2];

        void BuildInvestigationWorkshop(Transform room)
        {
            var workshop = new GameObject("Investigation materials").transform;
            workshop.SetParent(room, false);
            workshop.localPosition = new Vector3(0f, 0f, .84f);
            var cup = NewPiece("Open wooden cup", -.64f);
            Box(cup, .116f, .095f, "#527F87");
            FinishPiece(cup, .11f);
            var pebble = NewPiece("Rounded stone", 0f);
            SolidPiece(pebble, PrimitiveType.Sphere, "Stone surface", Vector3.up * .037f,
                new Vector3(.12f, .071f, .091f), "#737663");
            FinishPiece(pebble, .25f);
            var scoop = NewPiece("Wooden scoop", .64f);
            SolidPiece(scoop, PrimitiveType.Sphere, "Scoop bowl", new Vector3(0f, .021f, .048f),
                new Vector3(.081f, .037f, .075f), "#CDA55F");
            SolidPiece(scoop, PrimitiveType.Cube, "Handle", new Vector3(0f, .022f, -.041f),
                new Vector3(.031f, .026f, .12f), "#CDA55F");
            FinishPiece(scoop, .08f);
            BuildWorkshopPads(room);
            BuildMatActivitySurfaces(room);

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

        void BuildMatActivitySurfaces(Transform room)
        {
            var rail = new GameObject("Play mat activity surfaces").transform;
            rail.SetParent(room, false);
            for (int i = 0; i < _matActivitySurfaces.Length; i++)
            {
                var backing = new GameObject("Activity surface anchor");
                backing.transform.SetParent(rail, false);
                var mat = InfantMatHomePosition(i + FamilySeats.Son);
                backing.transform.localPosition = mat + Vector3.up * .31f;
                var anchor = backing.AddComponent<Rigidbody>();
                anchor.isKinematic = true;
                var carrier = new GameObject("Compliant activity surface").transform;
                carrier.SetParent(rail, false);
                carrier.localPosition = backing.transform.localPosition;
                var surface = SolidPiece(carrier, PrimitiveType.Sphere, "High-contrast soft pad", Vector3.zero,
                    new Vector3(.12f, .07f, .105f), i == 0 ? "#29A995" : "#D89531");
                surface.gameObject.layer = HouseholdPropLayer;
                var body = carrier.gameObject.AddComponent<Rigidbody>();
                body.mass = .04f;
                CompliantSurface.Fit(anchor, body, 115f, 11f, .018f);
                _workshopBodies.Add(body.gameObject.AddComponent<HouseholdPropContact>());
                _matActivitySurfaces[i] = (anchor, body);
            }
        }

        // Install once from the founding supported pose. The targets never follow gaze or movement.
        void PositionMatActivitySurfaces()
        {
            for (int slot = 0; slot < _matActivitySurfaces.Length; slot++)
            {
                var (anchor, surface) = _matActivitySurfaces[slot];
                var actor = _livingActors[FamilySeats.Son + slot];
                var head = actor?.Body?.RigPivot("head");
                if (anchor == null || surface == null || head == null || head.forward.y < .45f) continue;
                var neck = actor.Body.RigPivot("chest");
                Vector3 towardChest = neck == null ? Vector3.zero :
                    Vector3.ProjectOnPlane(neck.position - head.position, Vector3.up).normalized;
                Vector3 position = head.position + Vector3.up * .195f + towardChest * .075f;
                var driver = actor.Body.GetComponent<EmbodimentDriver>();
                if (driver != null && driver.HasRoot)
                {
                    float best = float.NegativeInfinity;
                    Vector3 side = Vector3.Cross(Vector3.up, towardChest);
                    for (int h = 0; h < 2; h++)
                    {
                        var palm = driver.Palm(h == 1);
                        if (palm == null) continue;
                        for (int step = 0; step < 7; step++)
                        {
                            float advance = .075f + .015f * step;
                            for (int level = 0; level < 3; level++)
                            {
                                Vector3 center = head.position + Vector3.up * (.15f + .02f * level) +
                                    towardChest * advance + side * (h == 0 ? -.048f : .048f);
                                if (Vector3.Dot(head.forward, (center - head.position).normalized) < .73f) continue;
                                Vector3 nearest = center + (palm.PalmCentre - center).normalized * .035f;
                                var reach = driver.EvaluateArmReach(h == 1, nearest);
                                if (!reach.Reachable || reach.Margin <= best) continue;
                                best = reach.Margin;
                                position = center;
                            }
                        }
                    }
                }
                anchor.position = surface.position = position;
                surface.linearVelocity = surface.angularVelocity = Vector3.zero;
            }
        }

        void BuildWorkshopPads(Transform room)
        {
            var rack = new GameObject("Floor contact surfaces").transform;
            rack.SetParent(room, false);
            AddPad(-.73f, 0f, 0f, 0f);
            AddPad(0f, 280f, 7f, .021f);
            AddPad(.73f, 85f, 14f, .032f);

            void AddPad(float x, float stiffness, float damping, float stroke)
            {
                var support = new GameObject("Pad backing");
                support.transform.SetParent(rack, false);
                support.transform.localPosition = new Vector3(x, 0f, 1.99f);
                var backing = support.AddComponent<Rigidbody>();
                backing.isKinematic = true;
                var face = SolidPiece(support.transform, PrimitiveType.Cube, "Contact pad", Vector3.up * .085f,
                    new Vector3(.14f, .065f, .13f), "#6D8F87");
                // Primitive scaling belongs on the shape. Keep the rigidbody and joint in metre coordinates.
                var carrier = new GameObject("Pad face").transform;
                carrier.SetParent(rack, false);
                carrier.position = face.position;
                face.SetParent(carrier, worldPositionStays: true);
                face.gameObject.layer = HouseholdPropLayer;
                var body = carrier.gameObject.AddComponent<Rigidbody>();
                body.mass = .13f;
                CompliantSurface.Fit(backing, body, stiffness, damping, stroke);
                _workshopBodies.Add(carrier.gameObject.AddComponent<HouseholdPropContact>());
            }
        }

        void RecordWorkshopOpportunity(int seat, InfantState infant, EmbodimentDriver driver, bool sleeping)
        {
            if (!_traceInquiry) return;
            int slot = seat - FamilySeats.Son;
            if (_lastWorkshopOpportunity[slot] == _sim.TickCount) return;
            _lastWorkshopOpportunity[slot] = _sim.TickCount;
            TraceInquiry(seat, sleeping ? InquiryGate.WorkshopOpportunityAsleep :
                infant.BeingHeld ? InquiryGate.WorkshopOpportunityHeld :
                infant.NeedsCaregiverAttention ? InquiryGate.WorkshopOpportunityNeed :
                driver == null || !driver.HasGroundContact ? InquiryGate.WorkshopOpportunityUnsupported :
                InquiryGate.WorkshopOpportunityFloor, details: infant.BeingHeld ? $"{infant.CarePhase}/{infant.PrimaryNeed}" : "");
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
                if (_traceInquiry)
                    TraceInquiry(seat, InquiryGate.WorkshopReachNotReady, track.Id,
                        $"focus={attention.Focus}; samples={attention.Samples}; age={_sim.TickCount - attention.LastTick} ticks");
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
            if (_traceInquiry)
                TraceInquiry(seat, InquiryGate.WorkshopForecast, track.Id,
                    System.FormattableString.Invariant($"forecast={attempt.WorkshopPrediction.Forecast:F3}; uncertainty={attempt.WorkshopPrediction.Uncertainty:F3}; support={attempt.WorkshopPrediction.Supporting}; counterevidence={attempt.WorkshopPrediction.Contradicting}"));
            _sim.RecallObjectTouch(seat, attention.Percept);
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

        Vector3 ConstrainWorkshopHandTarget(SquireAttempt attempt, SegmentedBody rig, Vector3 target)
        {
            Vector3 start = attempt.Palm.PalmCentre;
            Vector3 offset = target - start;
            float distance = offset.magnitude;
            if (distance <= .001f) return target;
            Vector3 direction = offset / distance;
            var palm = attempt.Palm.GetComponent<CapsuleCollider>();
            Vector3 scale = palm.transform.lossyScale;
            float radius = Mathf.Max(.006f, palm.radius * Mathf.Min(Mathf.Abs(scale.x), Mathf.Abs(scale.z)) * .8f);
            int count = Physics.SphereCastNonAlloc(start, radius, direction, _toySightHits, distance,
                ~0, QueryTriggerInteraction.Ignore);
            float clear = count == _toySightHits.Length ? 0f : distance;
            for (int i = 0; i < count; i++)
            {
                var hit = _toySightHits[i];
                if (hit.rigidbody == attempt.Body || hit.collider.GetComponentInParent<SegmentedBody>() == rig) continue;
                clear = Mathf.Min(clear, Mathf.Max(0f, hit.distance - .002f));
            }
            if (clear >= distance) return target;
            attempt.BlockedReachSteps++;
            return start + direction * clear;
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
                    if (track.Confidence < .55f)
                        TraceInquiry(seat, InquiryGate.WorkshopWeakTrack, track.Id,
                            System.FormattableString.Invariant($"identityConfidence={track.IdentityConfidence:F3}; spatialSupport={track.SpatialSupport:F3}"));
                    if (eyes == null || eyes.FixationConfidence < .55f || eyes.FixatedTrack != track.Id)
                        TraceInquiry(seat, InquiryGate.WorkshopNotFixated, track.Id);
                    if (eyes != null && eyes.FixatedTrack != track.Id)
                        TraceInquiry(seat, InquiryGate.WorkshopCompetingGaze, track.Id,
                            $"selected={eyes.FixatedTrack}");
                    else if (eyes != null)
                    {
                        var ray = actor.ReachViewRotation * new Vector3((2f * track.X - 1f) * tangent * aspect,
                            (2f * track.Y - 1f) * tangent, 1f);
                        TraceInquiry(seat, InquiryGate.WorkshopFixationRun, track.Id,
                            System.FormattableString.Invariant($"selectedFor={_sim.TickCount - eyes.FixationStartTick} ticks; gazeError={Vector3.Angle(actor.CapturedGaze, ray):F2} deg; confidence={track.Confidence:F3}"));
                    }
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
                    ToNumerics(attempt.Palm.LocalContactPoint), assisted, attempt.Palm.SkinPatch);
            }
            bool cleared = attempt.Plan.ReleasedFromLift;
            bool stalled = attempt.Plan.Completed && attempt.Plan.Outcome == ManipulationOutcome.Misplaced;
            if (!grip || (!cleared && !stalled)) return;
            if (!attempt.WorkshopConsequenceSeen)
                TraceInquiry(seat, InquiryGate.WorkshopConsequence, attempt.WorkshopTrack, cleared ? "cleared" : "held but stalled");
            attempt.WorkshopConsequenceSeen = true;
            attempt.WorkshopObserved = _sim.ObserveObjectEffect(seat, attempt.WorkshopTrack, ObjectTrial.LiftClearance,
                attempt.WorkshopPercept, cleared, .75f, attempt.WorkshopPrediction, assisted);
            if (attempt.WorkshopObserved)
            {
                TraceInquiry(seat, InquiryGate.WorkshopOutcomeAdmitted, attempt.WorkshopTrack);
                if (_traceInquiry)
                {
                    var updated = _sim.ForecastObjectEffect(seat, ObjectTrial.LiftClearance, attempt.WorkshopPercept);
                    TraceInquiry(seat, InquiryGate.WorkshopEffectRevision, attempt.WorkshopTrack,
                        System.FormattableString.Invariant($"observed={cleared}; previous={attempt.WorkshopPrediction.Forecast:F3}; updated={updated.Forecast:F3}; uncertainty={updated.Uncertainty:F3}; support={updated.Supporting}; counterevidence={updated.Contradicting}"));
                }
            }
        }

        void CaptureHouseholdPalmSomatics()
        {
            for (int seat = FamilySeats.Son; seat < FamilySeats.Count; seat++)
            {
                var actor = _livingActors[seat];
                var driver = actor?.Body?.GetComponent<EmbodimentDriver>();
                if (driver == null || actor.State == null) continue;
                ReadPalm(driver.Palm(false), BodySegment.LeftHand);
                ReadPalm(driver.Palm(true), BodySegment.RightHand);

                void ReadPalm(GraspPoint palm, BodySegment hand)
                {
                    if (palm == null || !palm.HasRecentSkinContact) return;
                    var field = actor.State.Somatic ??= new SomaticField();
                    int site = SomaticSite.Skin(hand, palm.SkinPatch);
                    long time = _sim.CoordinateMilliseconds;
                    float duration = Time.fixedDeltaTime;
                    bool sampled = field.Record(site, SomaticChannel.NormalForce, time, palm.SkinNormalForce,
                        0f, duration, .8f, SomaticSource.PalmCollision);
                    if (!sampled) return;
                    field.Record(site, SomaticChannel.ShearForce, time, palm.SkinShearForce,
                        0f, duration, .8f, SomaticSource.PalmCollision);
                    if (palm.SkinContactBody == null ||
                        !palm.SkinContactBody.TryGetComponent<HouseholdPropContact>(out var contact)) return;
                    bool isWorkshop = _workshopBodies.Contains(contact);
                    if (_traceInquiry && isWorkshop)
                        TraceInquiry(seat, InquiryGate.WorkshopPalmContact, details: $"{hand} patch {palm.SkinPatch}");
                    if (palm.SkinNormalForce < .05f || (contact.App != this && !isWorkshop)) return;
                    int tick = _sim.TickCount;
                    if (tick - actor.LastObjectContactTick > 4)
                        actor.TactileCue = (palm, palm.SkinContactLocalPoint, tick);
                    actor.LastObjectContactTick = tick;
                }
            }
        }

        void RecordWorkshopReach(int seat, AgentPersistentState learner, SquireAttempt attempt)
        {
            bool touched = attempt.Palm.ContactCount > attempt.ContactAtStart || attempt.Plan.Grasped;
            if (attempt.BlockedReachSteps > 0)
                TraceInquiry(seat, InquiryGate.WorkshopBlockedReach, attempt.WorkshopTrack, attempt.BlockedReachSteps.ToString());
            TraceInquiry(seat, InquiryGate.WorkshopReachFinished, attempt.WorkshopTrack,
                System.FormattableString.Invariant($"{attempt.Plan.Outcome}; contact={touched}; max penetration={attempt.Palm.PeakContactDepth:F4} m"));
            learner.Library.AppendExperience($"workshop:reach:{_sim.TickCount}", "Workshop reach",
                $"Native reach outcome {attempt.Plan.Outcome}; contact {touched}; observed clearance {attempt.WorkshopObserved}",
                touched ? .70f : .45f, _sim.TickCount, attempt.Plan.Initiation.ToString());
        }
    }
}
