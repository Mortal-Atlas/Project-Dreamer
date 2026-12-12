using System;
using System.Collections.Generic;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Sim;
using DreamMachine.Social;
using UnityEngine;

namespace DreamMachine.UnityBridge
{
    public sealed partial class DreamMachineApp
    {
        readonly bool[] _activeLessonNovelties = new bool[2];
        readonly float[] _attemptStartDist = new float[2];
        readonly SquireAttempt[] _lessonAttempts = new SquireAttempt[2];
        readonly HouseholdBody[] _learnedAttemptProp = { HouseholdBody.BlockA, HouseholdBody.BlockA };
        readonly string[] _referentReadouts = new string[2];
        readonly WorldSimulation[] _referentWorlds = new WorldSimulation[2];
        readonly (WorldSimulation World, HeardExpression Heard)[] _incomingPeerExpressions =
            new (WorldSimulation, HeardExpression)[2];
        readonly (WorldSimulation World, int Utterance, Rigidbody Left, Rigidbody Right)[] _preResponseHolds =
            new (WorldSimulation, int, Rigidbody, Rigidbody)[2];
        readonly (WorldSimulation World, bool Active, float Started, float Next)[] _drawingGrip =
            new (WorldSimulation, bool, float, float)[2];
        readonly (int Heard, bool Recognized, HouseholdBody? Selected, bool Started, int Visible)[] _peerInterpretations =
            new (int, bool, HouseholdBody?, bool, int)[2];

        // An assessment provides speech and candidate visibility. Only the learner selects a body.
        public (bool Recognized, HouseholdBody? Selected, bool Started, float Confidence, int Heard, int Visible) OfferSquireReferentChoice(
            int mentorSeat, string learnerId, string spokenPrompt, bool attemptMovement = true)
        {
            if (_sim?.Home == null || (uint)mentorSeat >= 2u || _sim.IsNight || _governor.Paused)
                return default;
            int seat = _sim.Home.FindPerson(learnerId);
            if (seat < FamilySeats.Son || seat >= FamilySeats.Count) return default;
            var actor = _livingActors[seat];
            var mentor = _livingActors[mentorSeat];
            var rig = actor?.Body;
            var eye = rig?.RigPivot("head");
            var driver = rig?.GetComponent<EmbodimentDriver>();
            var infant = _sim.GetInfantStateBySeat(seat);
            var learner = _sim.Find(learnerId);
            if (eye == null || mentor == null || driver == null || infant == null || learner == null) return default;

            Vector3 listener = eye.position;
            Vector3 speaker = mentor.Pos;
            uint[] words = _sim.DeliverReferentPrompt(mentorSeat, seat, spokenPrompt,
                speaker.x, speaker.z, listener.x, listener.z);
            var (props, cues) = ReadVisibleReferents(rig, eye);
            int slot = seat - FamilySeats.Son;
            _referentWorlds[slot] = _sim;
            if (!learner.State.Lexicon.TryChooseSpokenReferent(words, cues,
                    out int selected, out bool recognized, out float confidence))
            {
                _referentReadouts[slot] = $"Heard {words.Length} acoustic units. Visible candidates {cues.Length}. No referent selected.";
                return (recognized, null, false, 0f, words.Length, cues.Length);
            }

            HouseholdBody choice = props[selected];
            bool started = attemptMovement && BeginManipulation(seat, driver, infant, ManipulationIntent.Drop, choice,
                initiationOverride: ManipulationInitiation.MentorPrompted);
            _referentReadouts[slot] = FormattableString.Invariant(
                $"Selected {choice} from {cues.Length} visible candidates at confidence {confidence:0.00}. ") +
                (started ? "Physical attempt started." : attemptMovement ? "Motor controller could not start the reach." : "Delayed comprehension check.");
            return (recognized, choice, started, confidence, words.Length, cues.Length);
        }

        (List<HouseholdBody> Bodies, SensoryFeatureCue[] Cues) ReadVisibleReferents(SegmentedBody rig, Transform eye)
        {
            var props = new List<HouseholdBody>();
            var cues = new List<SensoryFeatureCue>();
            Vector3 listener = eye.position;
            for (int i = 0; i < _householdBodies.Length; i++)
            {
                var body = _householdBodies[i];
                var id = (HouseholdBody)i;
                if (body == null || _householdEscaped[i] || body.isKinematic ||
                    id is HouseholdBody.BlockBase or HouseholdBody.Box or HouseholdBody.BoxLid or
                        HouseholdBody.FoodContainer or HouseholdBody.PushWalker || id >= HouseholdBody.CedarLid)
                    continue;
                Vector3 direction = ClosestSurface(body, listener) - listener;
                if (direction.sqrMagnitude > .75f * .75f || Vector3.Dot(eye.forward, direction.normalized) < .15f ||
                    !SeesProp(rig, listener, body)) continue;
                props.Add(id);
                cues.Add(PerceivePropFeatures(body));
            }
            return (props, cues.ToArray());
        }

        public bool ObserveVisibleExpressiveProp(string learnerId, HouseholdBody prop)
        {
            int seat = _sim?.Home?.FindPerson(learnerId) ?? -1;
            if (seat < FamilySeats.Son || seat >= FamilySeats.Count) return false;
            var rig = _livingActors[seat]?.Body;
            var eye = rig?.RigPivot("head");
            if (eye == null) return false;
            var (bodies, cues) = ReadVisibleReferents(rig, eye);
            int index = bodies.IndexOf(prop);
            return index >= 0 && _sim.ObserveExpressiveReferent(seat, cues[index]);
        }

        public int OfferPeerExpression(
            string speakerId, string recipientId, bool respectTurn = true)
        {
            if (_sim?.Home == null || _sim.IsNight || _governor.Paused) return 0;
            int speaker = _sim.Home.FindPerson(speakerId);
            int recipient = _sim.Home.FindPerson(recipientId);
            if (speaker < FamilySeats.Son || recipient < FamilySeats.Son || speaker >= FamilySeats.Count ||
                recipient >= FamilySeats.Count || speaker == recipient) return 0;
            int slot = recipient - FamilySeats.Son;
            if (ReferenceEquals(_incomingPeerExpressions[slot].World, _sim)) return 0;
            var speakerEye = _livingActors[speaker]?.Body?.RigPivot("head");
            var receiver = _livingActors[recipient]?.Body;
            var eye = receiver?.RigPivot("head");
            if (speakerEye == null || eye == null) return 0;
            Vector3 a = speakerEye.position, b = eye.position;
            var sample = _sim.OfferExpressionOpportunity(speaker, recipient, true, a.x, a.z, b.x, b.z, respectTurn);
            return QueuePeerExpression(slot, sample);
        }

        int QueuePeerExpression(int slot, in HeardExpression sample)
        {
            if (sample.Utterance == 0) return 0;
            _peerInterpretations[slot] = default;
            _incomingPeerExpressions[slot] = (_sim, sample);
            return sample.Utterance;
        }

        void StepSpontaneousPeerExpression(int seat, EmbodimentDriver driver, InfantState infant)
        {
            int other = seat == FamilySeats.Son ? FamilySeats.Daughter : FamilySeats.Son;
            int slot = other - FamilySeats.Son;
            var peerDriver = _livingActors[other]?.Body?.GetComponent<EmbodimentDriver>();
            var peerInfant = _sim.GetInfantStateBySeat(other);
            Vector3 a = driver.WorldPosition;
            Vector3 b = peerDriver != null ? peerDriver.WorldPosition : a;
            bool available = peerDriver != null && peerDriver.HasGroundContact && peerInfant != null &&
                !peerInfant.BeingHeld && !peerInfant.NeedsCaregiverAttention && !infant.BeingHeld &&
                _squireAttempts[seat - FamilySeats.Son] == null &&
                Vector3.Distance(a, b) < 1.2f && !ReferenceEquals(_incomingPeerExpressions[slot].World, _sim);
            int senderSlot = seat - FamilySeats.Son;
            var intent = _sim.Find(_sim.Home.PersonId(seat))?.State.Intention;
            bool gesture = available && intent != null && intent.ReachPractices >= 2;
            var sample = _sim.StepSpontaneousExpression(seat, other, available, a.x, a.z, b.x, b.z, gestureAvailable: gesture);
            if (QueuePeerExpression(slot, sample) != 0 || !gesture ||
                intent.EvaluatedAt != _sim.TickCount || intent.Selection != IntentSelection.Share) return;
            var rig = driver.GetComponent<SegmentedBody>();
            var eye = rig?.RigPivot("head");
            if (eye == null) return;
            var (objects, cues) = ReadVisibleReferents(rig, eye);
            int option = _sim.PlanDemonstrativeReach(seat, cues);
            if (option < 0 || !BeginManipulation(seat, driver, infant, ManipulationIntent.Explore, objects[option]))
                return;
            _squireAttempts[senderSlot].GestureRecipient = other;
            _sim.CommitDemonstrativeReach(seat);
        }

        (bool Interpreted, bool Started) ObserveDemonstrativeReach(SquireAttempt attempt)
        {
            int peer = attempt.GestureRecipient;
            var observer = _livingActors[peer]?.Body;
            var eye = observer?.RigPivot("head");
            if (eye == null) return default;
            var hand = attempt.Palm.ContactPoint;
            var direction = hand - eye.position;
            if (Vector3.Dot(eye.forward, direction.normalized) < .18f || direction.sqrMagnitude > 1.2f) return default;
            int hits = Physics.RaycastNonAlloc(eye.position, direction.normalized, _toySightHits,
                Mathf.Max(0f, direction.magnitude - .045f), ~0, QueryTriggerInteraction.Ignore);
            if (hits >= _toySightHits.Length) return default;
            for (int i = 0; i < hits; i++)
                if (_toySightHits[i].collider.GetComponentInParent<SegmentedBody>() != observer) return default;
            var rig = attempt.Driver.GetComponent<SegmentedBody>();
            bool right = ReferenceEquals(attempt.Palm, attempt.Driver.Palm(true));
            var shoulder = rig.RigPivot(right ? "rightShoulder" : "leftShoulder");
            if (shoulder == null) return default;
            var (bodies, _) = ReadVisibleReferents(observer, eye);
            var positions = new List<System.Numerics.Vector3>(bodies.Count);
            foreach (HouseholdBody body in bodies)
                positions.Add(ToNumerics(_householdBodies[(int)body].position));
            int result = VisualDeixis.Interpret(ToNumerics(shoulder.position), ToNumerics(hand), positions);
            if (result < 0) return default;
            var driver = observer.GetComponent<EmbodimentDriver>();
            return (true, BeginManipulation(peer, driver, _sim.GetInfantStateBySeat(peer), ManipulationIntent.Drop, bodies[result],
                initiationOverride: ManipulationInitiation.PeerPrompted));

            static System.Numerics.Vector3 ToNumerics(Vector3 p) => new System.Numerics.Vector3(p.x, p.y, p.z);
        }

        public (int Heard, bool Recognized, HouseholdBody? Selected, bool Started, int Visible) ReadPeerInterpretation(string recipient)
        {
            int slot = (_sim?.Home?.FindPerson(recipient) ?? -1) - FamilySeats.Son;
            return (uint)slot < (uint)_peerInterpretations.Length ? _peerInterpretations[slot] : default;
        }

        void StepPeerInterpretation(int slot)
        {
            var incoming = _incomingPeerExpressions[slot];
            if (incoming.World == null) return;
            if (!ReferenceEquals(incoming.World, _sim))
            {
                _incomingPeerExpressions[slot] = default;
                _peerInterpretations[slot] = default;
                return;
            }
            var sample = incoming.Heard;
            if (_sim.SimSeconds < sample.AvailableAtSimSeconds) return;
            _incomingPeerExpressions[slot] = default;
            if (sample.HeardUnits == 0 || _sim.IsNight) return;
            int recipient = sample.Listener;
            var receiver = _livingActors[recipient]?.Body;
            var eye = receiver?.RigPivot("head");
            if (eye == null) return;
            var (bodies, cues) = ReadVisibleReferents(receiver, eye);
            if (!_sim.InterpretExpression(sample, cues, out int selected, out bool recognized, out _))
            {
                _peerInterpretations[slot] = (sample.HeardUnits, recognized, null, false, cues.Length);
                return;
            }
            var body = bodies[selected];
            bool started = BeginManipulation(recipient, receiver.GetComponent<EmbodimentDriver>(),
                _sim.GetInfantStateBySeat(recipient), ManipulationIntent.Drop, body,
                initiationOverride: ManipulationInitiation.PeerPrompted);
            _peerInterpretations[slot] = (sample.HeardUnits, recognized, body, started, cues.Length);
        }

        void StepPeerResponseSensing()
        {
            for (int speaker = FamilySeats.Son; speaker < FamilySeats.Count; speaker++)
            {
                var expression = _sim.Find(_sim.Home.PersonId(speaker))?.State.Expression;
                if (expression == null || expression.PendingUtterance == 0) continue;
                int recipient = expression.PendingRecipient;
                if (recipient < FamilySeats.Son || recipient >= FamilySeats.Count) continue;
                var observer = _livingActors[speaker]?.Body;
                var eye = observer?.RigPivot("head");
                var peer = _livingActors[recipient]?.Body;
                var driver = peer?.GetComponent<EmbodimentDriver>();
                if (eye == null || driver == null) continue;

                int slot = speaker - FamilySeats.Son;
                ref var baseline = ref _preResponseHolds[slot];
                if (!ReferenceEquals(baseline.World, _sim) || baseline.Utterance != expression.PendingUtterance)
                    baseline = (_sim, expression.PendingUtterance, null, null);
                bool responseWindow = _sim.TickCount >= expression.ResponseStartTick;
                var chest = peer.RigPivot("chest");
                if (responseWindow && chest != null && SeesPeerResponsePoint(eye, observer, chest.position, null, peer, .16f))
                    _sim.ObserveExpressionAudience(speaker, recipient);

                for (int handIndex = 0; handIndex < 2; handIndex++)
                {
                    var palm = driver.Palm(handIndex != 0);
                    var held = palm?.GrabbedBody;
                    if (palm == null || !SeesPeerResponsePoint(eye, observer, palm.ContactPoint, held, peer, .08f)) continue;
                    ref Rigidbody prior = ref (handIndex == 0 ? ref baseline.Left : ref baseline.Right);
                    if (held == null)
                    {
                        prior = null;
                        continue;
                    }
                    if (!held.TryGetComponent<HouseholdPropContact>(out var prop) || prop.App != this) continue;
                    Vector3 point = ClosestSurface(held, eye.position);
                    if (!SeesPeerResponsePoint(eye, observer, point, held)) continue;
                    if (!responseWindow)
                    {
                        prior = held;
                        continue;
                    }
                    if (prior == held) continue;
                    // The attribution comes from a visible hand/object relation, independent of the recipient's decision trace.
                    if (_sim.ObserveExpressionResponse(speaker, recipient, expression.PendingUtterance,
                        PerceivePropFeatures(held))) break;
                }
            }
        }

        void StepDrawingGrip()
        {
            for (int slot = 0; slot < _drawingTools.Length; slot++)
            {
                int seat = FamilySeats.Son + slot;
                ref var attempt = ref _drawingGrip[slot];
                if (!ReferenceEquals(attempt.World, _sim)) attempt = (_sim, false, 0f, 0f);
                if (_squireAttempts[slot] != null) { attempt.Active = false; continue; }
                var actor = _livingActors[seat]?.Body;
                var driver = actor?.GetComponent<EmbodimentDriver>();
                var palm = driver?.Palm(true);
                var tool = _drawingTools[slot];
                var sheet = _drawingSheets[slot];
                if (palm == null || tool == null || sheet == null) continue;
                var child = _sim.Find(_sim.Home.PersonId(seat));
                var infant = _sim.GetInfantStateBySeat(seat);
                float now = HouseholdFixedTime;
                bool ready = child != null && infant != null && !_sim.IsNight && child.Body.Energy >= .24f &&
                    child.State.Sketch.Stage == SketchStage.Imagining && child.State.Sketch.NativeMarks.Count < 2048 &&
                    !_sim.ActiveLessons[slot].IsActive && !infant.BeingHeld && !infant.NeedsCaregiverAttention &&
                    driver.HasGroundContact && Vector3.Distance(driver.WorldPosition, sheet.position) < .48f;
                if (attempt.Active && (!ready || now - attempt.Started > 2.8f))
                {
                    driver.StopHandTarget(palm);
                    attempt = (_sim, false, 0f, now + 6f);
                }
                if (!ready || now < attempt.Next) continue;
                if (!attempt.Active)
                {
                    var eye = actor.RigPivot("head");
                    if (palm.GrabbedBody != null || eye == null || !SeesPeerResponsePoint(eye, actor, tool.position, tool) ||
                        !driver.EvaluateArmReach(true, tool.position).Reachable) continue;
                    attempt = (_sim, true, now, 0f);
                }
                Vector3 goal = tool.position;
                if (palm.GrabbedBody == tool)
                {
                    float elapsed = Mathf.Clamp01((now - attempt.Started) / 2.8f);
                    Vector3 point = sheet.position + sheet.up * .007f + sheet.right * Mathf.Lerp(-.045f, .045f, elapsed);
                    goal = point + (palm.ContactPoint - _drawingTips[slot].TipPosition);
                }
                if (driver.EvaluateArmReach(true, goal).Reachable)
                    driver.OfferHandTarget(palm, goal, tool, .46f, levelWrist: true);
            }
        }

        bool SeesPeerResponsePoint(Transform eye, SegmentedBody observer, Vector3 point, Rigidbody held,
            SegmentedBody visiblePeer = null, float expectedSurfaceExtent = .035f)
        {
            Vector3 sight = point - eye.position;
            float distance = sight.magnitude;
            if (distance < .01f || distance > 1.35f || Vector3.Dot(eye.forward, sight / distance) < .12f) return false;
            int hits = Physics.RaycastNonAlloc(eye.position, sight / distance, _toySightHits,
                Mathf.Max(0f, distance - .035f), ~0, QueryTriggerInteraction.Ignore);
            if (hits == _toySightHits.Length) return false;
            for (int i = 0; i < hits; i++)
            {
                var collider = _toySightHits[i].collider;
                var owner = collider.GetComponentInParent<SegmentedBody>();
                if (owner == observer || (held != null && collider.attachedRigidbody == held)) continue;
                if (visiblePeer != null && owner == visiblePeer &&
                    distance - _toySightHits[i].distance <= expectedSurfaceExtent) continue;
                return false;
            }
            return true;
        }

        public bool TryStartActiveLesson(int mentorSeat, string learnerId, HouseholdBody prop,
            TeachingStrategy? strategyOverride = null)
        {
            if (_sim?.Home == null || (uint)mentorSeat >= 2u || _sim.IsNight || _governor.Paused)
                return false;
            int seat = _sim.Home.FindPerson(learnerId);
            if (seat < FamilySeats.Son) return false;
            int slot = seat - FamilySeats.Son;
            var infant = _sim.GetInfantStateBySeat(seat);
            var child = _sim.Find(learnerId);
            if (infant == null || child == null || infant.BeingHeld || infant.NeedsCaregiverAttention)
                return false;

            ActiveLessonSession session = _sim.ActiveLessons[slot];
            if (session.IsActive) return false;
            if (strategyOverride.HasValue)
            {
                session.AutonomyCooldownSec = 0f;
            }
            else if (session.AutonomyCooldownSec > 0f)
            {
                return false;
            }

            // Ensure no other mentor is already running a lesson or holding this learner.
            if (IsInfantAssignedToAnyParent(seat)) return false;

            int memIdx = mentorSeat * 2 + slot;
            TeachingStrategy strategy = strategyOverride ??
                _sim.TeachingMemory[memIdx].SelectStrategy(_sim.TickCount, child.Body.MeanFatigue,
                    infant.PersistentCuriosity, recentDecline: false);

            string concept = SpokenConceptForProp(prop);
            if (!session.BeginLesson(mentorSeat, seat, strategy, prop, concept)) return false;
            _lessonAttempts[slot] = null;
            _learnedAttemptProp[slot] = prop;
            _activeLessonNovelties[slot] = _sim.Find(learnerId)?.State.Library.GetOrNull($"learn:attempt:{prop}") == null;
            return true;
        }

        public string GetConversationSummary()
        {
            if (_sim?.Conversation == null) return "none";
            var c = _sim.Conversation;
            return $"total={c.TotalUtterances}, m2m={c.MentorToMentorCount}, m2l={c.MentorToLearnerCount}, last=\"{c.LastUtterance.Text}\"";
        }

        void StepActiveTeaching(float dt)
        {
            if (_sim?.Home == null || dt <= 0f) return;

            for (int slot = 0; slot < 2; slot++)
            {
                StepPeerInterpretation(slot);
                int seat = FamilySeats.Son + slot;
                ActiveLessonSession session = _sim.ActiveLessons[slot];
                session.TickCooldown(dt);

                string learnerId = _sim.Home.PersonId(seat);
                SimChild child = _sim.Find(learnerId);
                InfantState infant = _sim.GetInfantStateBySeat(seat);
                Actor babyActor = _livingActors[seat];
                EmbodimentDriver driver = babyActor?.Body?.GetComponent<EmbodimentDriver>();
                if (child == null || infant == null || driver == null) continue;

                if (!session.IsActive)
                {
                    if (!_governor.Paused)
                    {
                        StepSpontaneousPeerExpression(seat, driver, infant);
                        var sketch = child.State.Sketch;
                        if (sketch.HasEvidence && sketch.Stage is not (SketchStage.Completed or SketchStage.Abandoned))
                        {
                            var paper = _drawingSheets[slot];
                            var eye = babyActor.Body.RigPivot("head");
                            bool visiblePaper = paper != null && eye != null &&
                                SeesPeerResponsePoint(eye, babyActor.Body, paper.position, null);
                            _sim.ObserveDrawingAffordance(seat, visiblePaper, toolAccessible: false);
                        }
                    }
                    if (!_sim.IsNight && !_governor.Paused && !_sim.Home.BallTransferRunning &&
                        !(_sim.PhysicalPractice?.Active == true) && session.AutonomyCooldownSec <= 0f &&
                        _sim.SimSeconds > 8.0f && !infant.BeingHeld && !infant.NeedsCaregiverAttention &&
                        infant.PostureMode != InfantPostureMode.QuadrupedCrawl &&
                        (infant.CurrentBehavior is InfantMotorBehavior.GraspExplore or InfantMotorBehavior.PlayExploreToy) &&
                        driver.HasGroundContact && _squireAttempts[slot] == null &&
                        _infantDemoPlayCooldown[slot] <= 0f && !IsInfantAssignedToAnyParent(seat) &&
                        (_sim.TickCount % 45) == 0)
                    {
                        int freeMentor = PickAvailableParentForLesson();
                        if (freeMentor >= 0 && !TryTeachingFollowUp(freeMentor, seat, child, babyActor.Body) &&
                            TryFindNearbyPropForLesson(driver, out HouseholdBody nearProp))
                            TryStartActiveLesson(freeMentor, learnerId, nearProp);
                    }
                    continue;
                }

                if (_sim.IsNight || infant.BeingHeld || infant.NeedsCaregiverAttention)
                {
                    session.FinishSession(Math.Max(6f, _sim.LearnerProfiles[slot].AutonomyPreferenceSec));
                    continue;
                }

                int memIdx = Mathf.Clamp(session.MentorSeat, 0, 1) * 2 + slot;
                LearningProfile profile = _sim.LearnerProfiles[slot];
                Rigidbody propBody = (int)session.TargetProp < _householdBodies.Length
                    ? _householdBodies[(int)session.TargetProp]
                    : null;
                if (propBody == null)
                {
                    session.FinishSession(profile.AutonomyPreferenceSec);
                    continue;
                }

                session.PhaseElapsed += dt;
                Vector3 babyPos = driver.HasRoot ? driver.WorldPosition : InfantMatHomePosition(seat);
                Vector3 mentorPos = (uint)session.MentorSeat < 2u && _livingActors[session.MentorSeat] != null
                    ? _livingActors[session.MentorSeat].Pos
                    : babyPos + Vector3.forward * 0.8f;

                switch (session.Phase)
                {
                    case LessonPhase.Invite:
                    {
                        if (child.Body.Energy < 0.24f || infant.Discomfort > 0.45f ||
                            (child.State.Development.ActiveStim != StimBehavior.None && child.State.Development.SensoryLoad > 0.56f))
                        {
                            session.RecordLearnerDecline();
                            break;
                        }
                        float mentorDistToLearner = Vector3.Distance(
                            new Vector3(mentorPos.x, 0f, mentorPos.z),
                            new Vector3(babyPos.x, 0f, babyPos.z));
                        if ((mentorDistToLearner < 1.45f && session.PhaseElapsed >= 0.35f) || session.PhaseElapsed >= 2.2f)
                        {
                            if (!session.DemoSpoken)
                            {
                                string line = session.Strategy == TeachingStrategy.QuietIndependentSpace
                                    ? $"Take your time exploring the {session.SpokenConcept}."
                                    : $"Watch how this {session.SpokenConcept} moves.";
                                _sim.SpeakHouseholdUtterance(session.MentorSeat, seat, UtteranceKind.MentorToLearner,
                                    SpeechProsody.Warm, line,
                                    speakerX: mentorPos.x, speakerZ: mentorPos.z,
                                    listenerX: babyPos.x, listenerZ: babyPos.z);
                                session.DemoSpoken = true;
                            }
                            session.Phase = session.Strategy == TeachingStrategy.QuietIndependentSpace
                                ? LessonPhase.LearnerAttempt
                                : LessonPhase.Demonstrate;
                            session.PhaseElapsed = 0f;
                        }
                        break;
                    }
                    case LessonPhase.Demonstrate:
                    {
                        var contactMonitor = propBody.GetComponent<HouseholdPropContact>();
                        if (contactMonitor != null && contactMonitor.CharacterContactCount > 0)
                            session.MarkDemoPhysicalContact();

                        float demoLen = session.Strategy == TeachingStrategy.VisualDemo ? 1.5f : 1.0f;
                        if (session.PhaseElapsed >= demoLen)
                        {
                            var learnerRig = babyActor.Body.GetComponent<SegmentedBody>();
                            bool joint = MeasureJointAttention(learnerRig, mentorPos, propBody, out float salience);
                            SensoryFeatureCue cue = PerceivePropFeatures(propBody, salience);
                            SensoryFeatureCue[] distractors = BuildVisibleDistractors(learnerRig, propBody);
                            uint form = PhonemeWordCodec.ComputeWordSignature(session.SpokenConcept);
                            int priorExposure = child.State.Lexicon.FindBySignature(form)?.CoOccurrences ?? 0;
                            _sim.SpeakHouseholdUtterance(session.MentorSeat, seat, UtteranceKind.MentorToLearner,
                                SpeechProsody.Descriptive, session.SpokenConcept, cue, distractors,
                                mentorPos.x, mentorPos.z, babyPos.x, babyPos.z, hasJointAttention: joint);
                            if (joint)
                            {
                                _sim.ObserveExpressiveReferent(seat, cue);
                                if ((child.State.Lexicon.FindBySignature(form)?.CoOccurrences ?? 0) > priorExposure)
                                    child.State.Education.ObserveTeaching(session.SpokenConcept, (int)session.TargetProp, _sim.DayIndex);
                            }
                            session.Phase = LessonPhase.WaitForProcessing;
                            session.PhaseElapsed = 0f;
                        }
                        break;
                    }
                    case LessonPhase.WaitForProcessing:
                    {
                        float procWait = Mathf.Clamp(profile.ProcessingDelaySec, 0.55f, 1.50f);
                        if (session.PhaseElapsed >= procWait)
                        {
                            if (infant.Discomfort > 0.45f)
                            {
                                session.RecordLearnerDecline();
                            }
                            else if (infant.PersistentCuriosity < 0.52f || !MeasureJointAttention(babyActor.Body.GetComponent<SegmentedBody>(), mentorPos, propBody, out _))
                            {
                                session.RecordObserveOnly();
                            }
                            else
                            {
                                session.Phase = LessonPhase.LearnerAttempt;
                                session.PhaseElapsed = 0f;
                            }
                        }
                        break;
                    }
                    case LessonPhase.LearnerAttempt:
                    {
                        if (!session.AttemptStarted)
                        {
                            var lexicon = child.State.Lexicon;
                            uint label = PhonemeWordCodec.ComputeWordSignature(session.SpokenConcept);
                            if (lexicon.FindBySignature(label)?.Acquired == true)
                            {
                                var choice = OfferSquireReferentChoice(session.MentorSeat, learnerId, $"Find the {session.SpokenConcept}.");
                                if (!choice.Started)
                                {
                                    session.RecordObserveOnly();
                                    break;
                                }
                                _learnedAttemptProp[slot] = choice.Selected.Value;
                                session.AttemptStarted = true;
                                _lessonAttempts[slot] = _squireAttempts[slot];
                                _attemptStartDist[slot] = Vector3.Distance(driver.WorldPosition, _lessonAttempts[slot].Body.position);
                                break;
                            }
                            ManipulationIntent intent = infant.Milestones.Crawling
                                ? ManipulationIntent.Carry
                                : ManipulationIntent.Drop;
                            bool started = BeginManipulation(seat, driver, infant, intent, session.TargetProp,
                                researcherAssigned: false, pressureOverride: null,
                                initiationOverride: ManipulationInitiation.MentorPrompted);
                            if (started)
                            {
                                session.AttemptStarted = true;
                                _lessonAttempts[slot] = _squireAttempts[slot];
                                _attemptStartDist[slot] = Vector3.Distance(driver.WorldPosition, propBody.position);
                            }
                            else if (session.PhaseElapsed >= .4f) session.RecordObserveOnly();
                        }
                        else if (_lessonAttempts[slot]?.Plan.Completed == true)
                        {
                            ManipulationOutcome outcome = _lessonAttempts[slot].Plan.Outcome;
                            float endDist = Vector3.Distance(driver.WorldPosition, _lessonAttempts[slot].Body.position);
                            float progress = outcome is ManipulationOutcome.Lifted or ManipulationOutcome.Carried or
                                ManipulationOutcome.Dropped or ManipulationOutcome.Thrown
                                ? 0.90f
                                : outcome == ManipulationOutcome.Slipped
                                    ? 0.32f
                                    : Mathf.Clamp01(0.20f + Mathf.Abs(_attemptStartDist[slot] - endDist));
                            session.RecordObservedAttempt(outcome, progress);
                        }
                        else if (_lessonAttempts[slot] == null || _squireAttempts[slot] != _lessonAttempts[slot] ||
                            session.PhaseElapsed >= 5.5f)
                        {
                            if (_lessonAttempts[slot] != null && _squireAttempts[slot] == _lessonAttempts[slot])
                                CancelManipulation(slot);
                            session.RecordObserveOnly();
                        }
                        break;
                    }
                    case LessonPhase.ObserveFeedback:
                    {
                        if (!session.FeedbackSpoken)
                        {
                            bool succeeded = session.LastObservedOutcome is ManipulationOutcome.Lifted or
                                ManipulationOutcome.Carried or ManipulationOutcome.Dropped or
                                ManipulationOutcome.Thrown or ManipulationOutcome.Stacked or ManipulationOutcome.Opened;
                            if (!session.LearnerDeclined && !session.LearnerObservedOnly && session.AttemptStarted)
                            {
                                float stabilityCost = Mathf.Clamp01(driver.CurrentTiltErrorDeg / 90f);
                                HouseholdBody attemptedProp = _learnedAttemptProp[slot];
                                bool novel = attemptedProp == session.TargetProp ? _activeLessonNovelties[slot]
                                    : child.State.Library.GetOrNull($"learn:attempt:{attemptedProp}") == null;
                                _sim.RecordAutonomousLearnerOutcome(learnerId, attemptedProp,
                                    session.LastObservedOutcome, session.ObservedProgress,
                                    stabilityCost, 0.25f, novel);
                            }

                            _sim.TeachingMemory[memIdx].RecordOutcome(session.Strategy,
                                engaged: !session.LearnerDeclined && session.LastObservedOutcome != ManipulationOutcome.None,
                                succeeded: succeeded,
                                declined: session.LearnerDeclined,
                                observedOnly: session.LearnerObservedOnly);

                            string feedback = session.LearnerDeclined ? "Okay, rest or explore on your own."
                                : session.LearnerObservedOnly ? $"Just watching the {session.SpokenConcept} is fine, try whenever you are ready."
                                : session.LastObservedOutcome == ManipulationOutcome.Slipped ? "That slipped. Try a firmer hold."
                                : succeeded ? "You moved it yourself!"
                                : "Good effort reaching.";

                            var learnerRig = babyActor.Body.GetComponent<SegmentedBody>();
                            MeasureJointAttention(learnerRig, mentorPos, propBody, out float salience);
                            SensoryFeatureCue cue = PerceivePropFeatures(propBody, salience);
                            _sim.SpeakHouseholdUtterance(session.MentorSeat, seat, UtteranceKind.MentorToLearner,
                                SpeechProsody.Encouraging, feedback,
                                speakerX: mentorPos.x, speakerZ: mentorPos.z,
                                listenerX: babyPos.x, listenerZ: babyPos.z);
                            child.State.Development.StepRegulationAndPlay(_sim.TickCount, 0.1f, 0.25f, 0.25f,
                                false, false, false, child.Body.Energy, infant.PersistentCuriosity, cue);
                            session.FeedbackSpoken = true;
                        }
                        if (session.PhaseElapsed >= 0.70f)
                        {
                            session.FinishSession(Math.Max(6.5f, profile.AutonomyPreferenceSec));
                            _infantDemoPlayCooldown[slot] = Math.Max(_infantDemoPlayCooldown[slot], 8.0f);
                        }
                        break;
                    }
                }
            }
        }

        bool TryTeachingFollowUp(int mentor, int seat, SimChild learner, SegmentedBody rig)
        {
            var plan = learner.State.Education;
            var eye = rig.RigPivot("head");
            if (!plan.IsDue(_sim.DayIndex) || eye == null || _sim.Conversation.TryGetActive(_sim.SimSeconds, out _))
                return false;
            var (visible, _) = ReadVisibleReferents(rig, eye);
            HouseholdBody? example = null;
            foreach (var body in visible)
            {
                if (SpokenConceptForProp(body) != plan.Concept) continue;
                if (example.HasValue) return false;
                example = body;
            }
            if (!example.HasValue || visible.Count < 2) return false;
            string learnerId = _sim.Home.PersonId(seat);
            if (plan.PracticeDue) return TryStartActiveLesson(mentor, learnerId, example.Value);
            var response = OfferSquireReferentChoice(mentor, learnerId, $"Find the {plan.Concept}.", attemptMovement: false);
            if (response.Heard > 0 && response.Visible >= 2 &&
                plan.ObserveAssessment(_sim.DayIndex, (int)example.Value, response.Selected == example))
            {
                learner.State.Library.AppendExperience("education:follow-up:" + plan.Concept, "Delayed language assessment",
                    $"mode={((int)example.Value == plan.OriginalExemplar ? "retention" : "transfer")}; " +
                    $"recognized={response.Recognized}; selected={response.Selected}; exemplar={example}",
                    response.Confidence, _sim.TickCount, "observed-mentor-assessment");
            }
            return true;
        }

        bool DriveActiveTeachingMentor(int parentSeat, MentorEmbodiment mentor, float dt,
            ref Vector3 goal, ref Vector3? attention, ref Vector3? contact, ref bool teaching, ref bool seatedNow)
        {
            for (int slot = 0; slot < 2; slot++)
            {
                ActiveLessonSession session = _sim.ActiveLessons[slot];
                if (!session.IsActive || session.MentorSeat != parentSeat) continue;
                int idx = (int)session.TargetProp;
                Rigidbody propBody = (uint)idx < (uint)_householdBodies.Length ? _householdBodies[idx] : null;
                if (propBody == null) return false;

                Actor babyActor = _livingActors[session.LearnerSeat];
                EmbodimentDriver driver = babyActor?.Body?.GetComponent<EmbodimentDriver>();
                Vector3 babyWorld = driver != null && driver.HasRoot ? driver.WorldPosition : InfantMatHomePosition(session.LearnerSeat);
                Vector3 propPos = propBody.position;
                Vector3 awayFromBaby = propPos - babyWorld;
                awayFromBaby.y = 0f;
                if (awayFromBaby.sqrMagnitude < 0.01f) awayFromBaby = Vector3.forward;
                awayFromBaby.Normalize();

                Vector3 demoStand = propPos + awayFromBaby * 0.42f;
                Vector3 stage = ComputeSafeStagingSpot(parentSeat, session.LearnerSeat, demoStand, driver);

                seatedNow = false;
                if (session.Phase == LessonPhase.Invite || session.Phase == LessonPhase.Demonstrate)
                {
                    goal = stage;
                    attention = propPos + Vector3.up * 0.04f;
                    bool near = Vector3.Distance(new Vector3(mentor.WorldPosition.x, 0f, mentor.WorldPosition.z),
                        new Vector3(stage.x, 0f, stage.z)) < 0.35f;
                    bool touchPhase = session.Phase == LessonPhase.Demonstrate && near;
                    teaching = touchPhase;
                    contact = touchPhase ? propPos + Vector3.up * 0.03f : (Vector3?)null;
                    mentor.SetCaregivingPose(kneeling: near, holding: false, rocking: false, feeding: false, propPos);
                }
                else
                {
                    goal = stage + awayFromBaby * 0.35f;
                    attention = babyWorld + Vector3.up * 0.12f;
                    contact = null;
                    teaching = false;
                    mentor.ClearCaregivingPose();
                }
                return true;
            }
            return false;
        }

        int PickAvailableParentForLesson()
        {
            for (int p = 0; p < 2; p++)
            {
                if (_careAssignments[p].Phase != CaregivingPhase.Idle || _caregiverCooldown[p] > 0f) continue;
                bool busyLesson = _sim.ActiveLessons[0].IsActive && _sim.ActiveLessons[0].MentorSeat == p
                    || _sim.ActiveLessons[1].IsActive && _sim.ActiveLessons[1].MentorSeat == p;
                if (!busyLesson) return p;
            }
            return -1;
        }

        bool TryFindNearbyPropForLesson(EmbodimentDriver driver, out HouseholdBody prop)
        {
            prop = HouseholdBody.BlockA;
            bool found = false;
            float best = 0.72f;
            HouseholdBody[] candidates = { HouseholdBody.BlockA, HouseholdBody.BlockB, HouseholdBody.RoundPiece };
            for (int i = 0; i < candidates.Length; i++)
            {
                Rigidbody rb = _householdBodies[(int)candidates[i]];
                if (rb == null || _householdEscaped[(int)candidates[i]]) continue;
                float d = Vector3.Distance(driver.WorldPosition, rb.position);
                if (d < best)
                {
                    best = d;
                    prop = candidates[i];
                    found = true;
                }
            }
            return found;
        }

        bool MeasureJointAttention(SegmentedBody learnerRig, Vector3 mentorPos, Rigidbody propBody, out float visualSalience)
        {
            visualSalience = 0f;
            if (learnerRig == null || propBody == null) return false;
            Transform head = learnerRig.RigPivot("head");
            if (head == null) return false;
            Vector3 eye = head.position;
            Vector3 toProp = ClosestSurface(propBody, eye) - eye;
            float dist = toProp.magnitude;
            if (dist < 0.001f || dist > 0.95f) return false;
            Vector3 ray = toProp / dist;
            if (Vector3.Dot(head.forward, ray) < -0.35f) return false;

            int hits = Physics.RaycastNonAlloc(eye, ray, _toySightHits, dist + 0.012f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                Collider hit = _toySightHits[i].collider;
                if (hit.attachedRigidbody == propBody || hit.GetComponentInParent<SegmentedBody>() == learnerRig ||
                    hit.GetComponent<HouseholdMentorContact>() != null) continue;
                if (_toySightHits[i].distance < dist - 0.012f) return false;
            }

            float mentorDist = Vector3.Distance(new Vector3(eye.x, 0f, eye.z), new Vector3(mentorPos.x, 0f, mentorPos.z));
            if (mentorDist > 2.25f) return false;

            float gazeAlign = Mathf.Clamp01(0.55f + 0.45f * Vector3.Dot(head.forward, ray));
            float nearBonus = Mathf.Clamp01(1.15f - dist);
            visualSalience = Mathf.Clamp01(0.45f * gazeAlign + 0.55f * nearBonus);
            return visualSalience >= 0.25f;
        }

        public SensoryFeatureCue PerceivePropFeatures(Rigidbody body, float visualSalience = 1f)
        {
            if (body == null) return default;

            Color c = new Color(0.75f, 0.50f, 0.40f);
            var rend = body.GetComponentInChildren<Renderer>();
            if (rend != null && rend.sharedMaterial != null) c = rend.sharedMaterial.color;

            float roundness = 0.12f;
            float extent = 0.28f;
            var col = body.GetComponentInChildren<Collider>();
            if (col != null)
            {
                extent = Mathf.Clamp01(col.bounds.size.magnitude * 0.9f);
                if (col is SphereCollider) roundness = 0.95f;
                else if (col is CapsuleCollider) roundness = 0.88f;
            }
            float motion = Mathf.Clamp01(Mathf.Abs(body.linearVelocity.y) * 0.5f + Mathf.Max(0f, body.position.y - 0.08f) * 2.5f);
            return new SensoryFeatureCue(c.r, c.g, c.b, extent, roundness, motion, 0f, visualSalience);
        }

        public SensoryFeatureCue BuildSensoryCueForProp(HouseholdBody id)
        {
            Rigidbody body = (uint)(int)id < (uint)_householdBodies.Length ? _householdBodies[(int)id] : null;
            return PerceivePropFeatures(body, 1f);
        }

        SensoryFeatureCue[] BuildVisibleDistractors(SegmentedBody learnerRig, Rigidbody focusBody)
        {
            if (learnerRig == null) return Array.Empty<SensoryFeatureCue>();
            Vector3 eye = learnerRig.RigPivot("head").position;
            var list = new System.Collections.Generic.List<SensoryFeatureCue>(3);
            for (int i = 0; i < _householdBodies.Length && list.Count < 3; i++)
            {
                Rigidbody rb = _householdBodies[i];
                if (rb == null || rb == focusBody || _householdEscaped[i]) continue;
                if (SeesProp(learnerRig, eye, rb))
                    list.Add(PerceivePropFeatures(rb, 0.75f));
            }
            return list.ToArray();
        }

        static string SpokenConceptForProp(HouseholdBody prop) => prop switch
        {
            HouseholdBody.BlockA or HouseholdBody.BlockB or HouseholdBody.BlockBase or HouseholdBody.LongPiece => "block",
            HouseholdBody.RoundPiece or HouseholdBody.Ball => "round",
            HouseholdBody.RedBoat or HouseholdBody.StripedBoat => "boat",
            _ => "toy"
        };
    }
}
