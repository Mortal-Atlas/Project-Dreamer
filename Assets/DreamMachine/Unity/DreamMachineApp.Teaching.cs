using System;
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
        readonly HouseholdBody[] _learnedAttemptProp = { HouseholdBody.BlockA, HouseholdBody.BlockA };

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
                        if (freeMentor >= 0 && TryFindNearbyPropForLesson(driver, out HouseholdBody nearProp))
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
                        if (child.Body.Energy < 0.24f || infant.Discomfort > 0.45f)
                        {
                            session.RecordLearnerDecline();
                            break;
                        }
                        if (session.PhaseElapsed >= 0.45f)
                        {
                            if (!session.DemoSpoken)
                            {
                                SensoryFeatureCue cue = BuildSensoryCueForProp(session.TargetProp);
                                SensoryFeatureCue[] distractors = BuildDistractorsForProp(session.TargetProp);
                                string line = session.Strategy == TeachingStrategy.QuietIndependentSpace
                                    ? $"Take your time exploring the {session.SpokenConcept}."
                                    : $"Watch how this {session.SpokenConcept} moves.";
                                _sim.SpeakHouseholdUtterance(session.MentorSeat, seat, UtteranceKind.MentorToLearner,
                                    SpeechProsody.Warm, line, cue, distractors,
                                    mentorPos.x, mentorPos.z, babyPos.x, babyPos.z, hasJointAttention: true);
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
                            SensoryFeatureCue cue = BuildSensoryCueForProp(session.TargetProp);
                            SensoryFeatureCue[] distractors = BuildDistractorsForProp(session.TargetProp);
                            _sim.SpeakHouseholdUtterance(session.MentorSeat, seat, UtteranceKind.MentorToLearner,
                                SpeechProsody.Descriptive, session.SpokenConcept, cue, distractors,
                                mentorPos.x, mentorPos.z, babyPos.x, babyPos.z, hasJointAttention: true);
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
                            ManipulationIntent intent = infant.Milestones.Crawling
                                ? ManipulationIntent.Carry
                                : ManipulationIntent.Drop;
                            bool started = BeginManipulation(seat, driver, infant, intent, session.TargetProp,
                                researcherAssigned: false, pressureOverride: null);
                            session.AttemptStarted = true;
                            _attemptStartDist[slot] = propBody != null
                                ? Vector3.Distance(driver.WorldPosition, propBody.position)
                                : 0.35f;
                            if (!started && session.PhaseElapsed >= 0.4f)
                                session.RecordObservedAttempt(ManipulationOutcome.None, 0.05f);
                        }
                        else if (_squireAttempts[slot] == null && session.PhaseElapsed >= 0.35f)
                        {
                            ManipulationOutcome outcome = _lastManipulation[slot];
                            float endDist = propBody != null ? Vector3.Distance(driver.WorldPosition, propBody.position) : 0.35f;
                            float progress = outcome is ManipulationOutcome.Lifted or ManipulationOutcome.Carried or
                                ManipulationOutcome.Dropped or ManipulationOutcome.Thrown
                                ? 0.90f
                                : outcome == ManipulationOutcome.Slipped
                                    ? 0.32f
                                    : Mathf.Clamp01(0.20f + Mathf.Abs(_attemptStartDist[slot] - endDist));
                            session.RecordObservedAttempt(outcome, progress);
                        }
                        else if (session.PhaseElapsed >= 5.5f)
                        {
                            CancelManipulation(slot);
                            session.RecordObservedAttempt(_lastManipulation[slot], 0.15f);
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
                            if (!session.LearnerDeclined && session.AttemptStarted)
                            {
                                float stabilityCost = Mathf.Clamp01(driver.CurrentTiltErrorDeg / 90f);
                                _sim.RecordAutonomousLearnerOutcome(learnerId, session.TargetProp,
                                    session.LastObservedOutcome, session.ObservedProgress,
                                    stabilityCost, 0.25f, _activeLessonNovelties[slot]);
                            }

                            _sim.TeachingMemory[memIdx].RecordOutcome(session.Strategy,
                                engaged: !session.LearnerDeclined && session.LastObservedOutcome != ManipulationOutcome.None,
                                succeeded: succeeded,
                                declined: session.LearnerDeclined);

                            string feedback = session.LearnerDeclined ? "Okay, rest or explore on your own."
                                : session.LastObservedOutcome == ManipulationOutcome.Slipped ? $"That {session.SpokenConcept} slipped, try a firmer hold."
                                : succeeded ? $"You moved the {session.SpokenConcept} yourself!"
                                : $"Good effort reaching the {session.SpokenConcept}.";

                            SensoryFeatureCue cue = BuildSensoryCueForProp(session.TargetProp);
                            SensoryFeatureCue[] distractors = BuildDistractorsForProp(session.TargetProp);
                            _sim.SpeakHouseholdUtterance(session.MentorSeat, seat, UtteranceKind.MentorToLearner,
                                SpeechProsody.Encouraging, feedback, cue, distractors,
                                mentorPos.x, mentorPos.z, babyPos.x, babyPos.z, hasJointAttention: true);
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

        public SensoryFeatureCue BuildSensoryCueForProp(HouseholdBody id)
        {
            Rigidbody body = (uint)(int)id < (uint)_householdBodies.Length ? _householdBodies[(int)id] : null;
            if (body == null) return default;

            Color c = new Color(0.75f, 0.50f, 0.40f);
            var rend = body.GetComponentInChildren<Renderer>();
            if (rend != null && rend.sharedMaterial != null) c = rend.sharedMaterial.color;

            float roundness = id == HouseholdBody.Ball || id == HouseholdBody.RoundPiece ? 0.92f : 0.12f;
            float extent = 0.28f;
            var col = body.GetComponentInChildren<Collider>();
            if (col != null)
                extent = Mathf.Clamp01(col.bounds.size.magnitude * 0.9f);
            float motion = Mathf.Clamp01(Mathf.Abs(body.linearVelocity.y) * 0.5f + Mathf.Max(0f, body.position.y - 0.08f) * 2.5f);
            return new SensoryFeatureCue(c.r, c.g, c.b, extent, roundness, motion, 0f, 1f);
        }

        SensoryFeatureCue[] BuildDistractorsForProp(HouseholdBody focus)
        {
            HouseholdBody other = focus == HouseholdBody.RoundPiece ? HouseholdBody.BlockA : HouseholdBody.RoundPiece;
            return new[] { BuildSensoryCueForProp(other) };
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
