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
    }
}
