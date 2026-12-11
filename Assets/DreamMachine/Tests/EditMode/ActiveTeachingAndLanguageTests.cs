using System;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class ActiveTeachingAndLanguageTests
    {
        static WorldSimulation CreateWorld(int seed = 41)
        {
            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, seed);
            Assert.IsTrue(sim.EnableHouseholdLife());
            return sim;
        }

        [Test]
        public void MentorToMentorAndMentorToSquireConversationsTakeTurnsWithoutLeakingTranscripts()
        {
            var sim = CreateWorld();
            sim.RunTicks(160); // ~8 seconds awake daytime -> Merlin <-> Marie exchange

            Assert.GreaterOrEqual(sim.Conversation.MentorToMentorCount, 1);
            Assert.IsFalse(string.IsNullOrEmpty(sim.Conversation.LastUtterance.Text));

            var son = sim.Find("son");
            Assert.AreEqual(0, son.State.Lexicon.VocabularyCount,
                "Passive mentor-to-mentor speech alone must never grant learner vocabulary.");
            Assert.Greater(sim.Skeleton.Ears[FamilySeats.Son].Count, 0,
                "Learner ears should receive acoustic PhonemeEvents via occlusion gating.");

            // Direct mentor-to-Squire speech with joint attention vs attenuated occlusion
            var blockCue = new SensoryFeatureCue(0.75f, 0.25f, 0.20f, 0.35f, 0.10f);
            var utt = sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son,
                UtteranceKind.MentorToLearner, SpeechProsody.Warm, "block",
                blockCue, null, speakerX: 0f, speakerZ: 1.5f, listenerX: -0.4f, listenerZ: 1.4f,
                hasJointAttention: true);

            Assert.AreEqual(1, sim.Conversation.MentorToLearnerCount);
            Assert.GreaterOrEqual(utt.Phonemes.Length, 3);
            Assert.GreaterOrEqual(utt.DurationSec, 0.50f);
        }

        [Test]
        public void AdultConversationUsesEachMeasuredListenerPosition()
        {
            var sim = CreateWorld();
            sim.Conversation.NativeSpeechPosition = seat => seat == FamilySeats.Daughter
                ? new System.Numerics.Vector2(100f, 100f)
                : new System.Numerics.Vector2(0f, 1f);
            sim.SimSeconds = 1f;
            sim.TickCount = 20;
            sim.Conversation.StepAutoConversation(sim, false);

            var son = sim.Skeleton.Ears[FamilySeats.Son];
            var daughter = sim.Skeleton.Ears[FamilySeats.Daughter];
            Assert.Greater(son.Count, 0);
            Assert.AreEqual(son.Count, daughter.Count);
            Assert.Greater(son.At(0).Level, .12f);
            Assert.Less(daughter.At(0).Level, .12f);
            Assert.AreEqual(son.At(0).Id, daughter.At(0).Id);
            Assert.AreEqual(0, sim.Find("son").State.Lexicon.VocabularyCount);
        }

        [Test]
        public void AdultsLeaveSilenceWhenNativePositionsAreTooFarApart()
        {
            var sim = CreateWorld();
            sim.Conversation.NativeSpeechPosition = seat =>
                new System.Numerics.Vector2(seat == FamilySeats.Father ? 0f : 12f, 0f);
            sim.TickCount = 20;
            sim.SimSeconds = 1f;
            sim.Conversation.StepAutoConversation(sim, false);
            Assert.That(sim.Conversation.MentorToMentorCount, Is.Zero);
        }

        [Test]
        public void UnchangedIntentionDoesNotRepeatAfterCheckpoint()
        {
            var sim = CreateWorld();
            sim.TickCount = 20;
            sim.SimSeconds = 1f;
            sim.Conversation.StepAutoConversation(sim, false);
            sim.TickCount = 100;
            sim.SimSeconds = 5f;
            sim.Conversation.StepAutoConversation(sim, false);
            Assert.That(sim.Conversation.MentorToMentorCount, Is.EqualTo(2));

            var restored = WorldSimulation.RestoreCheckpoint(sim.CaptureCheckpoint());
            restored.TickCount = 260;
            restored.SimSeconds = 13f;
            restored.Conversation.StepAutoConversation(restored, false);
            Assert.That(restored.Conversation.MentorToMentorCount, Is.EqualTo(2));
        }

        [Test]
        public void GroundedLanguageRequiresRepeatedCoOccurrenceRetainsAcrossSleepAndGeneralizes()
        {
            var sim = CreateWorld(73);
            var son = sim.Find("son");
            var blockCue = new SensoryFeatureCue(0.78f, 0.26f, 0.20f, 0.35f, 0.10f);
            var roundCue = new SensoryFeatureCue(0.90f, 0.78f, 0.32f, 0.30f, 0.92f);
            var distractors = new[] { roundCue };

            // Single and double exposures are NOT sufficient for vocabulary acquisition
            sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Descriptive, "block", blockCue, distractors, 0f, 1.5f, -0.4f, 1.4f, true);
            Assert.AreEqual(0, son.State.Lexicon.VocabularyCount, "1 exposure cannot grant word knowledge.");

            sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Descriptive, "block", blockCue, distractors, 0f, 1.5f, -0.4f, 1.4f, true);
            Assert.AreEqual(0, son.State.Lexicon.VocabularyCount, "2 exposures cannot grant word knowledge.");

            // Without joint attention, exposure does not count toward grounded binding
            sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Descriptive, "block", blockCue, distractors, 0f, 1.5f, -0.4f, 1.4f, hasJointAttention: false);
            Assert.AreEqual(0, son.State.Lexicon.VocabularyCount);

            // 3rd & 4th grounded joint-attention exposures acquire "block" purely by phoneme signature + perceptual cue
            sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Descriptive, "block", blockCue, distractors, 0f, 1.5f, -0.4f, 1.4f, true);
            sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Descriptive, "block", blockCue, distractors, 0f, 1.5f, -0.4f, 1.4f, true);

            Assert.GreaterOrEqual(son.State.Lexicon.VocabularyCount, 1);
            Assert.AreEqual(0, son.State.Lexicon.RetainedVocabularyCount,
                "Post-sleep retention cannot be marked verified before sleep + re-test.");

            // Sleep consolidation & checkpoint round-trip
            sim.ConsolidateNightLearning();
            byte[] snap = sim.CaptureCheckpoint();
            WorldSimulation restored = WorldSimulation.RestoreCheckpoint(snap);
            SimChild restoredSon = restored.Find("son");
            Assert.GreaterOrEqual(restoredSon.State.Lexicon.VocabularyCount, 1);

            // Generalize to a novel boxy prop (different shade) vs a round distractor purely from perceptual similarity
            var novelYellowBlock = new SensoryFeatureCue(0.86f, 0.72f, 0.42f, 0.34f, 0.14f);
            var novelSphere = new SensoryFeatureCue(0.92f, 0.80f, 0.30f, 0.32f, 0.94f);
            var testSet = new[] { novelSphere, novelYellowBlock };
            uint blockSig = PhonemeWordCodec.ComputeWordSignature("block");

            Assert.IsTrue(restoredSon.State.Lexicon.VerifyPostSleepComprehension(blockSig, testSet, expectedIndex: 1));
            Assert.GreaterOrEqual(restoredSon.State.Lexicon.RetainedVocabularyCount, 1);
        }

        [Test]
        public void LearnerSelfEvaluationImprovesStrategyAutonomouslyAndBeatsFrozenBaseline()
        {
            var adaptiveWorld = CreateWorld(91);
            var frozenWorld = CreateWorld(91);
            var adaptiveSon = adaptiveWorld.Find("son");
            var frozenSon = frozenWorld.Find("son");
            frozenSon.State.Competence.FrozenPolicy = true;

            for (int trial = 0; trial < 5; trial++)
            {
                bool adaptedSuccess = adaptiveSon.State.Competence.GripPressureOffset >= 0.12f;
                var outcomeA = adaptedSuccess ? ManipulationOutcome.Carried : ManipulationOutcome.Slipped;
                float progA = adaptedSuccess ? 0.90f : 0.25f;
                adaptiveWorld.RecordAutonomousLearnerOutcome("son", HouseholdBody.BlockA,
                    outcomeA, progA, adaptedSuccess ? 0.15f : 0.35f, 0.20f, isNovelObject: trial >= 3);

                // Frozen policy never raises grip pressure after slipping
                bool frozenSuccess = frozenSon.State.Competence.GripPressureOffset >= 0.12f;
                var outcomeF = frozenSuccess ? ManipulationOutcome.Carried : ManipulationOutcome.Slipped;
                frozenWorld.RecordAutonomousLearnerOutcome("son", HouseholdBody.BlockA,
                    outcomeF, frozenSuccess ? 0.90f : 0.25f, 0.35f, 0.20f, isNovelObject: trial >= 3);
            }

            Assert.Greater(adaptiveSon.State.Competence.GripPressureOffset, 0.10f);
            Assert.AreEqual(0f, frozenSon.State.Competence.GripPressureOffset, 1e-5f);
            Assert.Greater(adaptiveSon.State.Competence.RollingCompetence, frozenSon.State.Competence.RollingCompetence);
            Assert.Greater(adaptiveSon.State.Competence.NovelObjectSuccesses, 0);
            Assert.IsNotNull(adaptiveSon.State.Library.GetOrNull("learn:attempt:BlockA"));
        }

        [Test]
        public void AdaptiveMentorLearnsEffectiveStrategyPerLearnerAndRespectsRefusalAndAutonomy()
        {
            var sim = CreateWorld(55);
            int memIdx = FamilySeats.Mother * 2 + 0; // Marie teaching Arthur
            MentorTeachingMemory mem = sim.TeachingMemory[memIdx];

            // Repeated declines under GuidedScaffold shift mentor away from high-pressure scaffolding
            mem.RecordOutcome(TeachingStrategy.GuidedScaffold, engaged: false, succeeded: false, declined: true);
            mem.RecordOutcome(TeachingStrategy.GuidedScaffold, engaged: false, succeeded: false, declined: true);
            mem.RecordOutcome(TeachingStrategy.VisualDemo, engaged: true, succeeded: true, declined: false);
            mem.RecordOutcome(TeachingStrategy.VisualDemo, engaged: true, succeeded: true, declined: false);

            TeachingStrategy chosenCalm = mem.SelectStrategy(sim.TickCount + 10, learnerFatigue: 0.20f,
                learnerCuriosity: 0.80f, recentDecline: false);
            Assert.AreNotEqual(TeachingStrategy.GuidedScaffold, chosenCalm);
            Assert.Greater(mem.EffectivenessFor(TeachingStrategy.VisualDemo), mem.EffectivenessFor(TeachingStrategy.GuidedScaffold));

            // Recent decline or high fatigue immediately selects QuietIndependentSpace
            TeachingStrategy chosenTired = mem.SelectStrategy(sim.TickCount + 12, learnerFatigue: 0.80f,
                learnerCuriosity: 0.50f, recentDecline: false);
            Assert.AreEqual(TeachingStrategy.QuietIndependentSpace, chosenTired);

            // Autonomy cooldown blocks back-to-back intervention after finishing a session
            var session = sim.ActiveLessons[0];
            session.AutonomyCooldownSec = 0f;
            Assert.IsTrue(session.BeginLesson(FamilySeats.Mother, FamilySeats.Son, TeachingStrategy.VisualDemo,
                HouseholdBody.BlockA, "block"));
            session.RecordLearnerDecline();
            session.FinishSession(8.5f);
            Assert.IsFalse(session.BeginLesson(FamilySeats.Mother, FamilySeats.Son, TeachingStrategy.VisualDemo,
                HouseholdBody.BlockA, "block"),
                "Autonomy cooldown must block immediate back-to-back teaching intervention.");
        }

        [Test]
        public void LessonCompletionAloneNeverAwardsMotorOrLanguageCompetence()
        {
            var sim = CreateWorld(12);
            var infant = sim.GetInfantState("son");
            var son = sim.Find("son");

            var session = sim.ActiveLessons[0];
            session.AutonomyCooldownSec = 0f;
            Assert.IsTrue(session.BeginLesson(FamilySeats.Mother, FamilySeats.Son, TeachingStrategy.VisualDemo,
                HouseholdBody.BlockA, "block"));
            session.MarkDemoPhysicalContact();
            session.FinishSession(8f);

            Assert.IsFalse(infant.Milestones.ReachGrasp);
            Assert.AreEqual(0f, infant.Milestones.ReachGraspProgress, 1e-5f);
            Assert.AreEqual(0, son.State.Lexicon.VocabularyCount);
            Assert.AreEqual(0, son.State.Competence.IndependentAttempts);

            // Controlled motor execution also never grants ReachGrasp milestone
            var controlled = new HouseholdManipulation(ManipulationIntent.Drop, ManipulationInitiation.ControlledMotor);
            controlled.Advance(.02f, true, 0f, 0f, 0f, false, false, false, false, false);
            controlled.Advance(.3f, true, .08f, 0f, 0f, false, false, false, false, false);
            controlled.Advance(.2f, false, 0f, 0f, 0f, true, true, false, false, false);
            sim.RecordHouseholdManipulation("son", HouseholdBody.BlockA, controlled, 3);
            Assert.IsFalse(infant.Milestones.ReachGrasp);
        }

        [Test]
        public void GroundedLanguageResistsMisleadingAssociationsOcclusionAndConflictingLabels()
        {
            var sim = CreateWorld(103);
            var son = sim.Find("son");
            var redCube = new SensoryFeatureCue(0.80f, 0.22f, 0.20f, 0.35f, 0.12f);
            var blueSphere = new SensoryFeatureCue(0.18f, 0.38f, 0.85f, 0.28f, 0.95f);

            // 1. Conflicting labels ("zav" applied alternately to opposite perceptual cues) fail specificity/evidence gates
            uint conflictSig = PhonemeWordCodec.ComputeWordSignature("zav");
            for (int i = 0; i < 6; i++)
            {
                var cue = (i % 2 == 0) ? redCube : blueSphere;
                sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                    SpeechProsody.Descriptive, "zav", cue, null, 0f, 1.5f, -0.4f, 1.4f, true);
            }
            var conflictEntry = son.State.Lexicon.FindBySignature(conflictSig);
            Assert.IsNotNull(conflictEntry);
            Assert.IsFalse(conflictEntry.Acquired, "Conflicting referent shapes must not falsely acquire word.");
            Assert.Greater(conflictEntry.DistractorExposures, 0);

            // 2. Occluded speech across stone grid wall fails acoustic threshold (<0.25f) and does not acquire
            int wallRow = sim.GridSize / 2;
            for (int gx = 0; gx < sim.GridSize; gx++)
                sim.Elements.Material[sim.Elements.Index(gx, wallRow)] = DreamMachine.Elements.ElementGrid.Stone;
            uint muffleSig = PhonemeWordCodec.ComputeWordSignature("stone");
            for (int i = 0; i < 4; i++)
            {
                sim.SpeakHouseholdUtterance(FamilySeats.Father, FamilySeats.Son, UtteranceKind.MentorToLearner,
                    SpeechProsody.Calm, "stone", redCube, null,
                    speakerX: 0f, speakerZ: -3.0f, listenerX: 0f, listenerZ: 3.0f, hasJointAttention: true, loudness: 0.45f);
            }
            Assert.IsNull(son.State.Lexicon.FindBySignature(muffleSig), "Sub-threshold occluded/distant speech must not bind words.");
        }

        [Test]
        public void GroundedLanguageGeneralizesAcrossVaryingSpeakersAndUnfamiliarObjects()
        {
            var sim = CreateWorld(209);
            var son = sim.Find("son");
            var cueRound = new SensoryFeatureCue(0.92f, 0.78f, 0.32f, 0.24f, 0.94f);
            var distractors = new[] { new SensoryFeatureCue(0.25f, 0.35f, 0.80f, 0.40f, 0.12f) };

            // Varying speakers (Merlin + Marie) alternate teaching "orb"
            sim.SpeakHouseholdUtterance(FamilySeats.Father, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Conversational, "orb", cueRound, distractors, -0.2f, 1.6f, -0.44f, 1.42f, true);
            sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Warm, "orb", cueRound, distractors, 0.1f, 1.7f, -0.44f, 1.42f, true);
            sim.SpeakHouseholdUtterance(FamilySeats.Father, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Encouraging, "orb", cueRound, distractors, -0.2f, 1.6f, -0.44f, 1.42f, true);

            uint orbSig = PhonemeWordCodec.ComputeWordSignature("orb");
            var unfamiliarRound = new SensoryFeatureCue(0.88f, 0.74f, 0.36f, 0.26f, 0.90f);
            var unfamiliarCube = new SensoryFeatureCue(0.20f, 0.32f, 0.78f, 0.42f, 0.12f);
            Assert.IsTrue(son.State.Lexicon.EvaluateComprehension(orbSig, new[] { unfamiliarCube, unfamiliarRound }, out int chosen, out float conf));
            Assert.AreEqual(1, chosen);
            Assert.Greater(conf, 0.55f);
        }

        [Test]
        public void SleepConsolidationNeverGrantsUnacquiredWordsOrUnverifiedRetention()
        {
            var sim = CreateWorld(311);
            var son = sim.Find("son");
            var cue = new SensoryFeatureCue(0.75f, 0.28f, 0.22f, 0.35f, 0.12f);

            // 2 exposures -> unacquired before sleep
            sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Descriptive, "brick", cue, null, 0f, 1.5f, -0.4f, 1.4f, true);
            sim.SpeakHouseholdUtterance(FamilySeats.Mother, FamilySeats.Son, UtteranceKind.MentorToLearner,
                SpeechProsody.Descriptive, "brick", cue, null, 0f, 1.5f, -0.4f, 1.4f, true);
            uint brickSig = PhonemeWordCodec.ComputeWordSignature("brick");
            var pre = son.State.Lexicon.FindBySignature(brickSig);
            Assert.IsNotNull(pre);
            Assert.IsFalse(pre.Acquired);
            float preWeight = pre.EvidenceWeight;

            sim.ConsolidateNightLearning();
            Assert.IsFalse(pre.Acquired, "Sleep must never upgrade unacquired words.");
            Assert.Less(pre.EvidenceWeight, preWeight, "Unacquired candidate should mildly decay overnight.");
            Assert.AreEqual(0, son.State.Lexicon.RetainedVocabularyCount);
        }

        [Test]
        public void DistinguishesControlledMentorPromptedAndSelfInitiatedActionsAndObserveOnlyLessons()
        {
            var sim = CreateWorld(412);
            var infant = sim.GetInfantState("son");
            var son = sim.Find("son");

            // MentorPrompted records mentor-prompted provenance & does NOT unlock independent ReachGrasp
            for (int i = 0; i < 6; i++)
            {
                var prompted = new HouseholdManipulation(ManipulationIntent.Drop, ManipulationInitiation.MentorPrompted);
                prompted.Advance(.02f, true, 0f, 0f, 0f, false, false, false, false, false);
                prompted.Advance(.10f, true, .05f, 0f, .04f, false, false, false, false, false);
                prompted.Advance(.20f, false, 0f, 0f, 0f, true, true, false, false, false);
                sim.RecordHouseholdManipulation("son", HouseholdBody.BlockA, prompted, 2);
            }
            Assert.AreEqual("mentor-prompted-attempt", son.State.Library.GetOrNull($"grasp:{HouseholdBody.BlockA}")?.Source);
            Assert.IsFalse(infant.Milestones.ReachGrasp, "Mentor-prompted attempts must not unlock self-initiated ReachGrasp milestone.");

            // SelfInitiated DOES unlock ReachGrasp after sufficient physical successes
            for (int i = 0; i < 6; i++)
            {
                var self = new HouseholdManipulation(ManipulationIntent.Drop, ManipulationInitiation.SelfInitiated);
                self.Advance(.02f, true, 0f, 0f, 0f, false, false, false, false, false);
                self.Advance(.10f, true, .05f, 0f, .04f, false, false, false, false, false);
                self.Advance(.20f, false, 0f, 0f, 0f, true, true, false, false, false);
                sim.RecordHouseholdManipulation("son", HouseholdBody.BlockB, self, 2);
            }
            Assert.AreEqual("independent-learner-manipulation", son.State.Library.GetOrNull($"grasp:{HouseholdBody.BlockB}")?.Source);
            Assert.IsTrue(infant.Milestones.ReachGrasp);

            // Observe-only lesson path works calmly without forcing an attempt or recording refusal
            var session = sim.ActiveLessons[0];
            session.AutonomyCooldownSec = 0f;
            Assert.IsTrue(session.BeginLesson(FamilySeats.Mother, FamilySeats.Son, TeachingStrategy.VisualDemo, HouseholdBody.BlockA, "block"));
            session.RecordObserveOnly();
            Assert.IsTrue(session.LearnerObservedOnly);
            Assert.IsFalse(session.LearnerDeclined);
            sim.TeachingMemory[FamilySeats.Mother * 2 + 0].RecordOutcome(TeachingStrategy.VisualDemo, false, false, false, observedOnly: true);
            Assert.AreEqual(0, sim.TeachingMemory[FamilySeats.Mother * 2 + 0].DeclinesFor(TeachingStrategy.VisualDemo));
        }
    }
}
