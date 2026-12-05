using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Sim;
using DreamMachine.Vision;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        sealed class SquireAttempt
        {
            public HouseholdManipulation Plan;
            public EmbodimentDriver Driver;
            public GraspPoint Palm;
            public Rigidbody Body;
            public HouseholdPropContact Prop;
            public Vector3 StartObject, StartPalm, FilteredGoal, Direction, PerceivedObject, PerceivedStack, ReachJitter;
            public float Pressure;
            public int SupportAtRelease, ContactAtStart;
            public ReachPrediction? ReachPrediction;
            public InquiryDecision? Inquiry;
        }

        readonly SquireAttempt[] _squireAttempts = new SquireAttempt[2];
        readonly float[] _nextExploration = new float[2];
        readonly ManipulationOutcome[] _lastManipulation = new ManipulationOutcome[2];
        readonly RaycastHit[] _toySightHits = new RaycastHit[24];
        readonly Collider[] _pathOverlapHits = new Collider[24];

        public ManipulationOutcome LastManipulation(string personId) => personId switch
        {
            "son" => _lastManipulation[0],
            "daughter" => _lastManipulation[1],
            _ => ManipulationOutcome.None
        };

        public bool TrySquireManipulation(string personId, ManipulationIntent intent, HouseholdBody? focus = null,
            float? pressureOverride = null)
        {
            if (_sim?.Home == null) return false;
            int seat = _sim.Home.FindPerson(personId);
            if (seat < 2 || _sim.IsNight || _governor.Paused) return false;
            var actor = _livingActors[seat];
            var driver = actor?.Body.GetComponent<EmbodimentDriver>();
            var infant = _sim.GetInfantStateBySeat(seat);
            return BeginManipulation(seat, driver, infant, intent, focus, researcherAssigned: focus.HasValue,
                pressureOverride: pressureOverride);
        }

        void RequestPracticeManipulation(ManipulationIntent intent)
        {
            string id = _sim.Home.PersonId(_ballActor);
            _practiceStatus = TrySquireManipulation(id, intent)
                ? LivingName(_pop.Find(id)) + " is attempting " + intent.ToString().ToLowerInvariant() + "."
                : "The learner needs to be awake and have a visible prop within reach.";
            RefreshPractice();
        }

        void ObserveManipulationOpportunity(int seat, EmbodimentDriver driver, InfantState infant, HomePersonView state, bool researching)
        {
            int slot = seat - 2;
            if (researching || infant == null || infant.BeingHeld || infant.NeedsCaregiverAttention || _sim.IsNight)
            {
                CancelManipulation(slot);
                return;
            }
            if (_governor.Paused || _squireAttempts[slot] != null || DreamMachineApp.HouseholdFixedTime < _nextExploration[slot]) return;
            if (infant.PostureMode == InfantPostureMode.QuadrupedCrawl || !driver.HasGroundContact) return;
            bool exploring = infant.CurrentBehavior is InfantMotorBehavior.GraspExplore or InfantMotorBehavior.PlayExploreToy;
            bool acting = state.Phase == HomePhase.Act;
            HouseholdBody? target = acting && state.Activity == HomeActivity.FindToy
                ? HouseholdLife.SearchLid(state.Item - HouseholdLife.FirstSearchBox) :
                acting && state.Activity == HomeActivity.Open ? HouseholdBody.BoxLid : null;
            if (!exploring && !target.HasValue && (!acting || state.Activity != HomeActivity.Stack)) return;
            var intent = target.HasValue ? ManipulationIntent.Open : state.Activity == HomeActivity.Stack
                ? ManipulationIntent.Stack : infant.Milestones.Crawling ? ManipulationIntent.Carry : ManipulationIntent.Explore;
            if (!target.HasValue && intent == ManipulationIntent.Explore && TryVisualReach(seat, driver, infant)) return;
            if (!BeginManipulation(seat, driver, infant, intent, target)) _nextExploration[slot] = DreamMachineApp.HouseholdFixedTime + .5f;
        }

        bool TryVisualReach(int seat, EmbodimentDriver driver, InfantState infant)
        {
            var actor = _livingActors[seat];
            var model = actor.State?.CameraModel;
            if (model == null || _sim.TickCount - actor.ReachViewTick > 20 ||
                model.LastObservedTick != actor.ReachViewTick) return false;
            var head = actor.Body.RigPivot("head");
            if (head == null || Vector3.Distance(head.position, actor.ReachViewPosition) > .05f ||
                Quaternion.Angle(head.rotation, actor.ReachViewRotation) > 10f) return false;
            var self = actor.State.ReachModel;
            var left = (Track: (CameraWorldModel.ImageTrack)null, Target: default(HouseholdBody), Option: default(InquiryOption));
            var right = left;
            foreach (var track in model.Tracks)
            {
                if (track.MissedViews != 0 || track.Tick != actor.ReachViewTick || track.Confidence < .50f) continue;
                var expected = self?.Predict(track);
                var prior = StatisticalLibraryOne.ObserveReachPrior(track.Confidence,
                    expected?.Probability ?? .5f, expected?.Uncertainty ?? 1f);
                bool onRight = track.X >= .5f;
                if (onRight ? right.Track != null && prior.Estimate <= right.Option.Prior :
                    left.Track != null && prior.Estimate <= left.Option.Prior) continue;
                float optical = EyeProjectionTangent;
                Vector3 ray = actor.ReachViewRotation * new Vector3(
                    (2f * track.X - 1f) * optical * BinocularVision.Width / BinocularVision.Height,
                    (2f * track.Y - 1f) * optical, 1f);
                if (!ReadTouchableRay(actor, head.position, ray.normalized, out var hit)) continue;
                int cues = (track.DepthConfidence >= .15f ? 1 : 0) |
                    (track.EstimatedDepth is float depth && depth < .35f ? 2 : 0) |
                    (track.Confidence >= .75f ? 4 : 0) |
                    (Mathf.Abs(track.DxPerTick) + Mathf.Abs(track.DyPerTick) >= .04f ? 8 : 0) |
                    (track.Reappearances > 0 ? 16 : 0);
                var option = new InquiryOption(onRight ? 1 : 0, cues, .08f, prior.Estimate, prior.Source);
                if (onRight) right = (track, hit, option);
                else left = (track, hit, option);
            }
            if (left.Track == null && right.Track == null) return false;
            InquiryOption[] options = left.Track == null ? new[] { right.Option } : right.Track == null
                ? new[] { left.Option } : new[] { left.Option, right.Option };
            var decision = ReflectiveInquiry.Plan(actor.State.Library, "visual-reach", options,
                InquiryStrategy.Reflective, ReflectiveAccess.All, 0);
            var selected = decision.Option.Action == 0 ? left : right;
            if (!BeginManipulation(seat, driver, infant, ManipulationIntent.Explore, selected.Target)) return false;
            self ??= new ReachSelfModel();
            actor.State.ReachModel = self;
            _squireAttempts[seat - 2].ReachPrediction = self.Predict(selected.Track);
            _squireAttempts[seat - 2].Inquiry = decision;
            ReflectiveInquiry.RecordDecision(actor.State.Library, "visual-reach", decision, _sim.TickCount,
                "self-initiated retinal reach");
            return true;
        }

        bool ReadTouchableRay(Actor actor, Vector3 origin, Vector3 direction, out HouseholdBody body)
        {
            body = default;
            int hits = Physics.RaycastNonAlloc(origin, direction, _toySightHits, .75f, ~0, QueryTriggerInteraction.Ignore);
            if (hits == _toySightHits.Length) return false;
            float nearest = float.PositiveInfinity;
            HouseholdPropContact prop = null;
            for (int i = 0; i < hits; i++)
            {
                var hit = _toySightHits[i];
                if (hit.distance >= nearest || hit.collider.GetComponentInParent<SegmentedBody>() == actor.Body) continue;
                nearest = hit.distance;
                prop = hit.rigidbody != null ? hit.rigidbody.GetComponent<HouseholdPropContact>() : null;
            }
            if (prop == null) return false;
            body = prop.Id;
            return true;
        }

        bool BeginManipulation(int seat, EmbodimentDriver driver, InfantState infant, ManipulationIntent intent,
            HouseholdBody? target = null, bool researcherAssigned = false, float? pressureOverride = null,
            ManipulationInitiation? initiationOverride = null)
        {
            int slot = seat - 2;
            if (FamilyOutingActive || driver == null || infant == null || !driver.HasRoot || infant.BeingHeld ||
                infant.NeedsCaregiverAttention || _squireAttempts[slot] != null || _sim.Home.BallTransferRunning ||
                _sim.PhysicalPractice?.Active == true) return false;
            var rig = driver.GetComponent<SegmentedBody>();
            Vector3 eye = rig.RigPivot("head").position;
            GraspPoint palm = null;
            Rigidbody prop = null;
            float distance = rig.Dimensions.UpperArm + rig.Dimensions.Forearm + rig.Dimensions.Hand + .11f;

            if (!researcherAssigned && intent == ManipulationIntent.Stack &&
                !SeesProp(rig, eye, _householdBodies[(int)HouseholdBody.BlockBase])) return false;
            Rigidbody support = _householdBodies[(int)HouseholdBody.BlockBase];
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < _householdBodies.Length; i++)
            {
                var body = _householdBodies[i];
                var item = (HouseholdBody)i;
                if (body == null || _householdEscaped[i] || body.isKinematic || item is HouseholdBody.BlockBase or HouseholdBody.Box or HouseholdBody.FoodContainer or HouseholdBody.PushWalker ||
                    (intent == ManipulationIntent.Stack && item != HouseholdBody.BlockA && item != HouseholdBody.BlockB)) continue;
                bool lid = item == HouseholdBody.BoxLid || item >= HouseholdBody.CedarLid;
                if (target.HasValue && item != target.Value || (intent == ManipulationIntent.Open) != lid) continue;
                if (!researcherAssigned && !SeesProp(rig, eye, body)) continue;
                for (int h = 0; h < 2; h++)
                {
                    bool right = h != 0;
                    var candidate = driver.Palm(right);
                    if (candidate == null || candidate.GrabbedBody != null) continue;
                    Vector3 point = ClosestSurface(body, candidate.PalmCentre);
                    float gap = Vector3.Distance(candidate.PalmCentre, point);
                    if (gap >= distance) continue;
                    var reachProp = driver.EvaluateArmReach(right, point);
                    bool allowCloseNewborn = gap < .16f && reachProp.Margin > -.12f;
                    if (!reachProp.Reachable && !allowCloseNewborn) continue;
                    float score = reachProp.Margin - gap * .35f;
                    if (intent == ManipulationIntent.Stack)
                    {
                        float supportTop = PropTopY(support);
                        float half = PropHalfHeight(body);
                        Vector3 stackDest = new Vector3(support.position.x, supportTop + half + .016f, support.position.z);
                        Vector3 stackClear = stackDest + Vector3.up * .035f;
                        var reachDest = driver.EvaluateArmReach(right, stackDest, levelWrist: true);
                        var reachClear = driver.EvaluateArmReach(right, stackClear, levelWrist: true);
                        if (!reachDest.Reachable || !reachClear.Reachable) continue;
                        score = Mathf.Min(reachProp.Margin, Mathf.Min(reachDest.Margin, reachClear.Margin)) - gap * .15f;
                    }
                    if (score <= bestScore) continue;
                    bestScore = score;
                    palm = candidate;
                    prop = body;
                }
            }
            if (prop == null) return false;
            var marker = prop.GetComponent<HouseholdPropContact>();
            string learnerId = _sim.Home.PersonId(seat);
            float learned = _sim.ReadGripAdaptation(learnerId, marker.Id);
            float policyOffset = _sim.Find(learnerId)?.State.Competence.GripPressureOffset ?? 0f;
            float pressure = pressureOverride.HasValue
                ? Mathf.Clamp(pressureOverride.Value, .05f, .95f)
                : Mathf.Clamp(.38f + infant.MotorCommand.HandGrasp * .22f + (infant.Milestones.Crawling ? .16f : 0f) + learned + policyOffset,
                    .12f, .95f);
            Vector3 direction = Vector3.ProjectOnPlane(prop.position - driver.WorldPosition, Vector3.up).normalized;
            if (direction.sqrMagnitude < .01f) direction = driver.GetSpineForwardHorizontal();
            Vector3 surface = ClosestSurface(prop, palm.PalmCentre);
            Vector3 reachJitter = DevelopmentalReachOffset(seat, infant.MotorPrecision, marker.Id, researcherAssigned);
            Vector3 estimate = surface + (prop.worldCenterOfMass - surface).normalized * .016f + reachJitter;
            ManipulationInitiation initiation = initiationOverride ?? (researcherAssigned
                ? ManipulationInitiation.ControlledMotor
                : ManipulationInitiation.SelfInitiated);
            _squireAttempts[slot] = new SquireAttempt
            {
                Plan = new HouseholdManipulation(intent, initiation), Driver = driver, Palm = palm,
                Body = prop, Prop = marker, StartObject = prop.position, StartPalm = palm.PalmCentre,
                FilteredGoal = palm.PalmCentre, Direction = direction, Pressure = pressure,
                ContactAtStart = palm.ContactCount, PerceivedObject = estimate,
                PerceivedStack = _householdBodies[(int)HouseholdBody.BlockBase].position,
                ReachJitter = reachJitter
            };
            _lastManipulation[slot] = ManipulationOutcome.None;
            return true;
        }

        bool SeesProp(SegmentedBody observer, Vector3 eye, Rigidbody body)
        {
            if (body == null) return false;
            Vector3 ray = ClosestSurface(body, eye) - eye;
            float distance = ray.magnitude;
            if (distance < .001f || distance > .75f) return false;
            ray /= distance;
            Vector3 gaze = observer.RigPivot("head").forward;
            if (Vector3.Dot(gaze, ray) < -.15f) return false;
            int count = Physics.RaycastNonAlloc(eye, ray, _toySightHits, distance + .012f, ~0, QueryTriggerInteraction.Ignore);
            for (int n = 0; n < count; n++)
            {
                Collider hit = _toySightHits[n].collider;
                if (hit.attachedRigidbody == body || hit.GetComponentInParent<SegmentedBody>() == observer) continue;
                if (_toySightHits[n].distance < distance - .009f) return false;
            }
            return true;
        }

        static Vector3 ClosestSurface(Rigidbody body, Vector3 point)
        {
            Vector3 best = body.worldCenterOfMass;
            float nearest = float.PositiveInfinity;
            foreach (var collider in body.GetComponent<HouseholdPropContact>().Surfaces)
            {
                if (collider == null || !collider.enabled || collider.isTrigger || collider.attachedRigidbody != body) continue;
                var hit = collider.ClosestPoint(point);
                float gap = (hit - point).sqrMagnitude;
                if (gap >= nearest) continue;
                best = hit;
                nearest = gap;
            }
            return best;
        }

        static float PropTopY(Rigidbody body)
        {
            if (body == null) return .15f;
            float top = float.NegativeInfinity;
            var contact = body.GetComponent<HouseholdPropContact>();
            if (contact != null && contact.Surfaces != null)
            {
                foreach (var col in contact.Surfaces)
                {
                    if (col == null || !col.enabled || col.isTrigger || col.attachedRigidbody != body) continue;
                    if (col.bounds.max.y > top) top = col.bounds.max.y;
                }
            }
            return float.IsNegativeInfinity(top) ? body.position.y + .075f : top;
        }

        static float PropHalfHeight(Rigidbody body)
        {
            if (body == null) return .07f;
            float min = float.PositiveInfinity, max = float.NegativeInfinity;
            var contact = body.GetComponent<HouseholdPropContact>();
            if (contact != null && contact.Surfaces != null)
            {
                foreach (var col in contact.Surfaces)
                {
                    if (col == null || !col.enabled || col.isTrigger || col.attachedRigidbody != body) continue;
                    if (col.bounds.min.y < min) min = col.bounds.min.y;
                    if (col.bounds.max.y > max) max = col.bounds.max.y;
                }
            }
            return min < max ? Mathf.Clamp((max - min) * .5f, .02f, .20f) : .07f;
        }

        void StepSquireManipulation()
        {
            for (int slot = 0; slot < _squireAttempts.Length; slot++)
            {
                SquireAttempt a = _squireAttempts[slot];
                if (a == null) continue;
                if (a.Body == null || a.Body.isKinematic || a.Driver.IsHeldByCaregiver || _sim.IsNight ||
                    _householdEscaped[(int)a.Prop.Id] ||
                    (a.Plan.Initiation != ManipulationInitiation.ControlledMotor &&
                        _sim.GetInfantStateBySeat(slot + 2)?.PostureMode == InfantPostureMode.QuadrupedCrawl))
                {
                    CancelManipulation(slot);
                    continue;
                }
                var plan = a.Plan;
                bool grip = a.Palm.GrabbedBody == a.Body;
                if (grip && !plan.Grasped)
                {
                    a.StartPalm = a.Palm.PalmCentre;
                    a.StartObject = a.Body.position;
                }
                Vector3 movement = a.Body.position - a.StartObject;
                Vector3 lateral = Vector3.ProjectOnPlane(movement, Vector3.up);
                Rigidbody support = _householdBodies[(int)HouseholdBody.BlockBase];
                float half = a.Prop.Id == HouseholdBody.BlockA ? .07f : .0675f;
                Vector3 stackPoint = support.position + Vector3.up * (.15f + half);
                Vector3 alignment = a.Body.position - stackPoint;
                var t = a.Body.transform;
                float faceLevel = Mathf.Max(
                    Mathf.Abs(Vector3.Dot(t.up, Vector3.up)),
                    Mathf.Max(Mathf.Abs(Vector3.Dot(t.right, Vector3.up)), Mathf.Abs(Vector3.Dot(t.forward, Vector3.up))));
                bool stackAligned = Mathf.Abs(alignment.x) < .042f && Mathf.Abs(alignment.z) < .042f;
                bool stacked = stackAligned && Mathf.Abs(alignment.y) < .022f && faceLevel > .90f;
                bool releaseRange = Mathf.Abs(alignment.x) < .028f && Mathf.Abs(alignment.z) < .028f &&
                    alignment.y >= .008f && alignment.y < .052f &&
                    Vector3.ProjectOnPlane(a.Body.linearVelocity, Vector3.up).sqrMagnitude < .045f;
                bool slow = a.Body.linearVelocity.sqrMagnitude < .021f && a.Body.angularVelocity.sqrMagnitude < 3f;
                bool hitSupport = plan.Released && a.Prop.SupportContacts > a.SupportAtRelease;
                Vector3 releaseMotion = Vector3.ProjectOnPlane(a.Body.linearVelocity, Vector3.up);
                bool wasReleased = plan.Released;
                Quaternion lidParent = a.Prop.Id == HouseholdBody.BoxLid
                    ? _householdBodies[(int)HouseholdBody.Box].rotation : Quaternion.identity;
                bool opened = plan.Intent == ManipulationIntent.Open && Quaternion.Angle(lidParent, a.Body.rotation) > 44f;
                bool supported = DreamMachineApp.HouseholdFixedTime - a.Prop.LastSupportTime < Time.fixedDeltaTime * 1.5f;
                plan.Advance(Time.fixedDeltaTime, grip, supported ? 0f : movement.y, lateral.magnitude, releaseMotion.magnitude,
                    slow, hitSupport, stacked, opened, releaseRange);
                if (plan.Completed)
                {
                    RecordSquireManipulation(slot, a);
                    CancelManipulation(slot);
                    continue;
                }
                if (plan.Released)
                {
                    if (!wasReleased)
                    {
                        a.SupportAtRelease = a.Prop.SupportContacts;
                        a.Driver.StopHandTarget(a.Palm);
                    }
                    continue;
                }

                bool rightHand = a.Palm == a.Driver.Palm(true);
                var rig = a.Driver.GetComponent<SegmentedBody>();
                Vector3 shoulder = rig.RigPivot(rightHand ? "rightShoulder" : "leftShoulder").position;
                Vector3 inward = Vector3.ProjectOnPlane(shoulder - a.StartPalm, Vector3.up);
                if (inward.sqrMagnitude > .0001f) inward = inward.normalized * Mathf.Min(.10f, inward.magnitude * .70f);
                Vector3 liftBase = a.StartPalm + inward + Vector3.up * .185f;
                Vector3 goal = liftBase;
                float handSpeed = .75f;
                switch (plan.Phase)
                {
                    case ManipulationPhase.Reach:
                        if (plan.Intent == ManipulationIntent.Open)
                            goal = grip ? a.StartPalm + new Vector3(0f, .23f, -.13f) :
                                a.Body.transform.TransformPoint(new Vector3(0f, .035f, .29f));
                        else
                        {
                            Vector3 eye = rig.RigPivot("head").position;
                            if (SeesProp(rig, eye, a.Body))
                            {
                                var surface = ClosestSurface(a.Body, a.Palm.PalmCentre);
                                a.PerceivedObject = surface + (a.Body.worldCenterOfMass - surface).normalized * .016f + a.ReachJitter;
                            }
                            goal = a.PerceivedObject;
                        }
                        break;
                    case ManipulationPhase.Carry:
                        if (plan.Intent == ManipulationIntent.Stack)
                        {
                            Vector3 graspOffset = a.Palm.PalmCentre - a.Body.position;
                            if (SeesProp(rig, rig.RigPivot("head").position, support)) a.PerceivedStack = support.position;
                            float supportTopY = PropTopY(support);
                            float propHalf = PropHalfHeight(a.Body);
                            float obstacleTop = supportTopY;
                            Vector3 sweepStart = new Vector3(a.Body.position.x, supportTopY, a.Body.position.z);
                            Vector3 sweepEnd = new Vector3(a.PerceivedStack.x, supportTopY, a.PerceivedStack.z);
                            int hits = Physics.OverlapCapsuleNonAlloc(sweepStart, sweepEnd, propHalf + .02f,
                                _pathOverlapHits, ~0, QueryTriggerInteraction.Ignore);
                            for (int hi = 0; hi < hits; hi++)
                            {
                                var col = _pathOverlapHits[hi];
                                if (col == null || col.attachedRigidbody == a.Body ||
                                    col.GetComponentInParent<EmbodimentDriver>() == a.Driver || col.bounds.max.y < .02f) continue;
                                if (col.bounds.max.y > obstacleTop) obstacleTop = col.bounds.max.y;
                            }
                            float clearanceY = obstacleTop + propHalf + .035f;
                            float horizSq = Vector3.ProjectOnPlane(a.Body.position - a.PerceivedStack, Vector3.up).sqrMagnitude;
                            Vector3 targetObj;
                            if (a.Body.position.y < clearanceY - .015f && horizSq > .0030f)
                                targetObj = new Vector3(a.Body.position.x, clearanceY + .015f, a.Body.position.z);
                            else if (horizSq > .0020f)
                                targetObj = new Vector3(a.PerceivedStack.x, clearanceY, a.PerceivedStack.z);
                            else
                                targetObj = new Vector3(a.PerceivedStack.x, supportTopY + propHalf + .016f, a.PerceivedStack.z);
                            goal = targetObj + graspOffset;
                            float horizErr = Mathf.Sqrt(horizSq);
                            handSpeed = horizSq > .0020f ? .65f : Mathf.Clamp(horizErr * 4.5f, .16f, .40f);
                        }
                        else goal = liftBase + Vector3.Cross(Vector3.up, a.Direction) * .14f;
                        break;
                    case ManipulationPhase.Swing:
                        goal = liftBase + a.Direction * (plan.PhaseSeconds < .13f ? -.07f : .30f) + Vector3.up * .06f;
                        handSpeed = plan.PhaseSeconds < .13f ? .65f : 2.8f;
                        break;
                }
                a.FilteredGoal = Vector3.MoveTowards(a.FilteredGoal, goal, handSpeed * Time.fixedDeltaTime);
                bool levelNow = plan.Intent == ManipulationIntent.Stack && plan.Phase == ManipulationPhase.Carry &&
                    Vector3.ProjectOnPlane(a.Body.position - a.PerceivedStack, Vector3.up).sqrMagnitude <= .0036f;
                a.Driver.OfferHandTarget(a.Palm, a.FilteredGoal, a.Body, a.Pressure,
                    swingBoost: plan.Phase == ManipulationPhase.Swing,
                    levelWrist: levelNow);
            }
        }

        void RecordSquireManipulation(int slot, SquireAttempt attempt)
        {
            var plan = attempt.Plan;
            _lastManipulation[slot] = plan.Outcome;
            string id = _sim.Home.PersonId(slot + 2);
            var learner = _sim.Find(id);
            if (learner == null) return;
            int contacts = attempt.Palm.ContactCount - attempt.ContactAtStart;
            _sim.RecordHouseholdManipulation(id, attempt.Prop.Id, plan, contacts);
            if (attempt.ReachPrediction.HasValue)
                learner.State.ReachModel?.Observe(learner.State.Library, attempt.ReachPrediction.Value, plan, contacts, _sim.TickCount);
            if (attempt.Inquiry.HasValue)
                ReflectiveInquiry.Complete(learner.State.Library, "visual-reach", attempt.Inquiry.Value,
                    contacts > 0 || plan.Grasped, _sim.TickCount,
                    System.FormattableString.Invariant($"contact samples {contacts}; grasp {plan.Grasped}; duration {plan.Elapsed:F3} s"));
            _practiceStatus = $"{LivingName(learner.Spec)} · {plan.Intent}: {plan.Outcome}";
        }

        Vector3 DevelopmentalReachOffset(int seat, float motorPrecision, HouseholdBody objectId, bool researcherAssigned)
        {
            if (researcherAssigned || motorPrecision >= .85f) return Vector3.zero;
            float spread = (1f - Mathf.Clamp01(motorPrecision)) * .026f;
            int hash = (seat * 73856093) ^ ((int)objectId * 19349663) ^ (_sim.TickCount * 83492791);
            float angle = ((hash & 0xFF) / 255f) * Mathf.PI * 2f;
            float bias = (((hash >> 8) & 0x7F) / 127f) * spread;
            return new Vector3(Mathf.Cos(angle) * bias, bias * .25f, Mathf.Sin(angle) * bias);
        }

        void CancelManipulation(int slot)
        {
            var attempt = _squireAttempts[slot];
            if (attempt == null) return;
            attempt.Driver.StopHandTarget(attempt.Palm);
            _squireAttempts[slot] = null;
            _nextExploration[slot] = DreamMachineApp.HouseholdFixedTime + 4f;
        }
    }
}
