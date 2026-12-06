using System;
using DreamMachine.Audio;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class VocalAndLinguisticAtlasTests
    {
        [Test]
        public void OralSensoryTopology_CapturesAllTenRegionsAndPreservesTopologyAcrossGrowth()
        {
            var infantScale = TractScale.FromBodySize(0.25f);
            var adultScale = TractScale.FromBodySize(1.00f);

            VoiceParams infantVowel = VoiceVowels.Pose(1, infantScale); // /i/-like tight tongue front constriction
            VoiceParams adultVowel = VoiceVowels.Pose(1, adultScale);

            var synth = new VoiceSynth(22050);
            var buf = new float[2048];
            AcousticSignature infantSig = AcousticSignature.ExtractFromPinkTrombone(synth, infantVowel, buf);
            AcousticSignature adultSig = AcousticSignature.ExtractFromPinkTrombone(synth, adultVowel, buf);

            OralSensoryFrame infantOral = OralSensoryFrame.FromArticulation(infantVowel, infantSig.RmsLoudness, infantSig.NasalBalance, 0.75f, 0.25f);
            OralSensoryFrame adultOral = OralSensoryFrame.FromArticulation(adultVowel, adultSig.RmsLoudness, adultSig.NasalBalance, 0.75f, 1.00f);

            Assert.AreEqual(10, OralSensoryFrame.RegionCount);
            Assert.IsTrue(infantOral.UsesKellyLochbaumTractApproximation);
            StringAssert.Contains("PinkTrombone", infantOral.PhysicalVsApproximationNote);

            // Oral regions respond distinctly to constriction & voicing and preserve region topology across growth.
            Assert.Greater(infantOral.ContactOf(OralRegion.TongueTip), 0.1f);
            Assert.Greater(infantOral.VibrationOf(OralRegion.VocalFolds), 0.05f);
            Assert.Less(infantOral.TractLengthMetres, adultOral.TractLengthMetres);
            Assert.AreEqual(infantOral.ProprioceptionOf(OralRegion.Lips), adultOral.ProprioceptionOf(OralRegion.Lips), 1e-4f);
        }

        [Test]
        public void IndependentVocalLearning_LearnsFromAcousticTargetOnly_AndDivergesAcrossIndividuals()
        {
            // Mentor renders a sound via PinkTrombone; ONLY the resulting AcousticSignature reaches Squires
            // (teacher VoiceParams motor settings are NEVER shared with unassisted learners).
            var mentorSynth = new VoiceSynth(22050);
            VoiceParams mentorUtterance = VoiceVowels.Pose(2, TractScale.FromBodySize(1.0f)); // /u/-like rounded
            mentorUtterance.Velum = 0.35f;
            AcousticSignature heardSound = AcousticSignature.ExtractFromPinkTrombone(mentorSynth, mentorUtterance, new float[2048]);

            var arthurVocal = new VocalDevelopmentState(birthSeed: 303);
            var aliceVocal = new VocalDevelopmentState(birthSeed: 404);

            LearnedArticulation arthurPass1 = arthurVocal.PracticeTargetAcoustic("heard-vowel-u", heardSound, bodySize: 0.40f, iterations: 6);
            LearnedArticulation arthurPass2 = arthurVocal.PracticeTargetAcoustic("heard-vowel-u", heardSound, bodySize: 0.40f, iterations: 12);
            LearnedArticulation alicePass2 = aliceVocal.PracticeTargetAcoustic("heard-vowel-u", heardSound, bodySize: 0.40f, iterations: 18);

            Assert.GreaterOrEqual(arthurPass2.BestAcousticSimilarity, arthurPass1.BestAcousticSimilarity);
            Assert.Greater(arthurPass2.BestAcousticSimilarity, 0.45f);
            Assert.IsFalse(arthurPass2.MatureSpeechAssisted, "Unassisted vocal learning must not carry assisted flag.");
            Assert.Greater(arthurPass2.AssociatedOralFeedback.VibrationOf(OralRegion.VocalFolds), 0.01f);

            // Distinct individuals discover non-identical motor parameters for similar acoustic goals.
            float motorDelta = Math.Abs(arthurPass2.LearnedMotorParams.TonguePosition - alicePass2.LearnedMotorParams.TonguePosition) +
                               Math.Abs(arthurPass2.LearnedMotorParams.LipOpening - alicePass2.LearnedMotorParams.LipOpening);
            Assert.Greater(motorDelta, 0.005f);
            Assert.Greater(arthurVocal.CurrentStage, VocalStage.Babbling);
        }

        [Test]
        public void PersonalLinguisticAtlas_SeparatesFrequencyFromComprehension_SupportsRevisionsAndDivergence()
        {
            var arthurAtlas = new PersonalLinguisticAtlas("son", 303);
            var aliceAtlas = new PersonalLinguisticAtlas("daughter", 404);

            // High ungrounded repetition of "quux" must NOT produce high comprehension.
            LinguisticAtlasNode ungrounded = null;
            for (int i = 0; i < 15; i++)
            {
                ungrounded = arthurAtlas.ObserveWordOrUnit(
                    "word:quux", "quux", LinguisticUnitKind.Word, "overheard",
                    "unknown-guess", "no-multimodal-verification",
                    verifiedGroundedOutcome: false, emotionalValence: 0f,
                    provenance: ExperienceOrigin.ExternalCommunicated, timestampMs: 100L + i * 50L);
            }
            Assert.AreEqual(15, ungrounded.UsageFrequency);
            Assert.Less(ungrounded.Comprehension, 0.1f, "Word frequency must never be equated with comprehension.");

            // Grounded multimodal experiences on "lantern" + polysemy + contradiction revision.
            LinguisticAtlasNode lantern = arthurAtlas.ObserveWordOrUnit(
                "word:lantern", "lantern", LinguisticUnitKind.Word, "workshop",
                "warm-bench-light", "amber-glow+metal-switch+click",
                verifiedGroundedOutcome: true, emotionalValence: 0.4f,
                provenance: ExperienceOrigin.Lived, timestampMs: 1200L, linkedL3Id: "env:workshop:lantern", articulationKey: "spoken-lantern");

            arthurAtlas.ObserveWordOrUnit(
                "word:lantern", "lantern", LinguisticUnitKind.Word, "festival",
                "stage-signal-beacon", "distant-lamp+crowd-cue",
                verifiedGroundedOutcome: true, emotionalValence: 0.6f,
                provenance: ExperienceOrigin.Observed, timestampMs: 1600L);

            Assert.AreEqual(2, lantern.Meanings.Count);
            Assert.Greater(lantern.Comprehension, ungrounded.Comprehension);

            Assert.IsTrue(arthurAtlas.ReviseMeaning("word:lantern", "stage-signal-beacon", "portable-work-lamp", "inspected-close-up", 1900L));
            Assert.IsTrue(lantern.Meanings.Exists(m => m.Contradicted && m.Revised));
            Assert.IsTrue(lantern.Meanings.Exists(m => !m.Contradicted && m.MeaningKey == "portable-work-lamp"));

            arthurAtlas.ObserveWordOrUnit(
                "word:switch", "switch", LinguisticUnitKind.Word, "workshop",
                "power-contact", "brass-toggle", verifiedGroundedOutcome: true,
                emotionalValence: 0.2f, provenance: ExperienceOrigin.Lived, timestampMs: 1950L);
            arthurAtlas.LinkAssociation("word:lantern", "word:switch", 0.45f);
            arthurAtlas.RecordPronunciationAttempt("word:lantern", 0.78f, "v1-attempt", 2000L);
            arthurAtlas.RecordDevelopmentalSnapshot(2000L, VocalStage.WordFormation);

            // Alice learns different vocabulary & associations in the garden.
            aliceAtlas.ObserveWordOrUnit(
                "word:chime", "chime", LinguisticUnitKind.Word, "music-room",
                "resonant-bar", "silver-tone+mallet", verifiedGroundedOutcome: true,
                emotionalValence: 0.7f, provenance: ExperienceOrigin.Lived, timestampMs: 1500L);

            Assert.IsFalse(aliceAtlas.Nodes.ContainsKey("word:lantern"));
            Assert.Greater(PersonalLinguisticAtlas.MetricValue(lantern, AtlasVisualizationMetric.Comprehension, 2000L), 0.2f);
            Assert.Greater(PersonalLinguisticAtlas.MetricValue(lantern, AtlasVisualizationMetric.PronunciationQuality, 2000L), 0.7f);

            // Read-only snapshot isolation guarantees observatory edits cannot touch live learner state.
            PersonalLinguisticAtlas snap = arthurAtlas.CaptureReadOnlySnapshot();
            snap.Nodes.Clear();
            Assert.AreEqual(3, arthurAtlas.Nodes.Count);
        }

        [Test]
        public void VocalAndLinguisticState_RoundTripsThroughAgentPersistentStateCheckpoint()
        {
            var arthur = AgentPersistentState.CreateNew(new PersonSpec { Id = "son", DisplayName = "Arthur", BirthSeed = 303 });
            VocalDevelopmentState vocal = arthur.EnsureVocalDevelopment();
            PersonalLinguisticAtlas atlas = arthur.EnsureLinguisticAtlas();

            var mentorSynth = new VoiceSynth(22050);
            VoiceParams target = VoiceVowels.Pose(0, TractScale.FromBodySize(1.0f));
            AcousticSignature sig = AcousticSignature.ExtractFromPinkTrombone(mentorSynth, target, new float[2048]);
            LearnedArticulation learned = vocal.PracticeTargetAcoustic("word:bell", sig, 0.45f, 8);

            atlas.ObserveWordOrUnit("word:bell", "bell", LinguisticUnitKind.Word, "courtyard",
                "ringing-chime", "metallic-ring", true, 0.5f, ExperienceOrigin.Lived, 3000L, articulationKey: "word:bell");
            atlas.RecordPronunciationAttempt("word:bell", learned.BestAcousticSimilarity, "ckpt-check", 3050L);

            string json = arthur.ToJson();
            AgentPersistentState restored = AgentPersistentState.FromJson(json, beginNewSession: false);

            Assert.IsNotNull(restored.VocalDevelopment);
            Assert.IsNotNull(restored.LinguisticAtlas);
            Assert.AreEqual(vocal.Repertoire.Count, restored.VocalDevelopment.Repertoire.Count);
            Assert.AreEqual(learned.BestAcousticSimilarity, restored.VocalDevelopment.Repertoire["word:bell"].BestAcousticSimilarity, 1e-5f);
            Assert.AreEqual(1, restored.LinguisticAtlas.Nodes.Count);
            Assert.AreEqual(atlas.Nodes["word:bell"].Comprehension, restored.LinguisticAtlas.Nodes["word:bell"].Comprehension, 1e-5f);
        }
    }
}
