using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using DreamMachine.Audio;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Social;
using DreamMachine.Wetware;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class SymphonicAndMusicalDevelopmentTests
    {
        sealed class WallOcclusion : ISoundOcclusion
        {
            readonly float _factor;
            public WallOcclusion(float factor) { _factor = factor; }
            public float Transmission(Vector3 source, Vector3 head) => _factor;
        }

        [Test]
        public void SymphonicStreams_MatchesTotalEnergyBetweenStructuredAndShuffled_AndDrivesBothWetwareBackends()
        {
            List<SymphonicExperienceFrame> structured = SymphonicStreamScheduler.GenerateStream(SymphonicStreamMode.Structured, 48, seed: 79);
            List<SymphonicExperienceFrame> shuffled = SymphonicStreamScheduler.GenerateStream(SymphonicStreamMode.TemporallyShuffled, 48, seed: 79);

            float structuredEnergy = structured.Sum(f => f.TotalEnergy);
            float shuffledEnergy = shuffled.Sum(f => f.TotalEnergy);
            Assert.AreEqual(structuredEnergy, shuffledEnergy, 1e-4f, "TemporallyShuffled control must preserve exact stimulus energy.");
            Assert.IsTrue(structured.Any(f => f.Season == DevelopmentalSeason.Spring));
            Assert.IsTrue(structured.Any(f => f.Season == DevelopmentalSeason.Winter));

            // Test both SyntheticWetwareBackend AND ConnectomeSubstrateBackend under Structured vs Shuffled streams.
            ConnectomeGraph adapted = ConnectomeAdapter.AdaptForHumanoidSquire(
                FlyWireConnectomeImporter.BuildMushroomBodyCentralComplexFixture(783));

            var latStruct = new ReciprocalWetwareBridge("son", 41, WetwareBridgeMode.ReciprocalPlastic, 128);
            var latShuff = new ReciprocalWetwareBridge("son", 41, WetwareBridgeMode.ReciprocalPlastic, 128);
            var conStruct = new ReciprocalWetwareBridge("son", 41, WetwareBridgeMode.ReciprocalPlastic,
                new ConnectomeSubstrateBackend(adapted, 41, plastic: true, developmentalPlasticity: true), WetwareBackendKind.ConnectomeAdaptedPlastic);
            var conShuff = new ReciprocalWetwareBridge("son", 41, WetwareBridgeMode.ReciprocalPlastic,
                new ConnectomeSubstrateBackend(adapted, 41, plastic: true, developmentalPlasticity: true), WetwareBackendKind.ConnectomeAdaptedPlastic);

            for (int t = 0; t < structured.Count; t++)
            {
                SymphonicStreamScheduler.ApplyToBridge(latStruct, structured[t]);
                SymphonicStreamScheduler.ApplyToBridge(latShuff, shuffled[t]);
                SymphonicStreamScheduler.ApplyToBridge(conStruct, structured[t]);
                SymphonicStreamScheduler.ApplyToBridge(conShuff, shuffled[t]);
                if (t % 8 == 7)
                {
                    latStruct.ApplyExperiencedOutcome(t, "sym:" + t, true, 0.55f);
                    latShuff.ApplyExperiencedOutcome(t, "sym:" + t, true, 0.55f);
                    conStruct.ApplyExperiencedOutcome(t, "sym:" + t, true, 0.55f);
                    conShuff.ApplyExperiencedOutcome(t, "sym:" + t, true, 0.55f);
                }
            }

            float latDiff = SymphonicStreamScheduler.NeuralDifferentiation(latStruct, latShuff);
            float conDiff = SymphonicStreamScheduler.NeuralDifferentiation(conStruct, conShuff);
            Assert.Greater(latStruct.TotalSpikes, 0L);
            Assert.Greater(conStruct.TotalSpikes, 0L);
            Assert.Greater(latDiff, 0f);
            Assert.Greater(conDiff, 0f);
            TestContext.WriteLine($"Symphonic differentiation (Structured vs Shuffled): latticeDiff={latDiff:F4}, connectomeDiff={conDiff:F4}");
        }

        [Test]
        public void ClassicalRepertoire_HasAllSevenWorksWithRights_AndObserverMuteIsIndependentOfLearners()
        {
            IReadOnlyList<MusicalScore> catalog = ClassicalRepertoire.BuildInitialClassicalCatalog();
            Assert.AreEqual(7, catalog.Count);
            string[] expectedIds =
            {
                "bach_goldberg", "bach_wtc", "vivaldi_four_seasons", "mozart_sonatas",
                "beethoven_symphony_5", "debussy_clair_de_lune", "saint_saens_carnival"
            };
            foreach (string id in expectedIds)
            {
                MusicalScore s = catalog.FirstOrDefault(w => w.WorkId == id);
                Assert.IsNotNull(s, "Missing required classical score " + id);
                StringAssert.Contains("Public Domain", s.CompositionRights);
                StringAssert.Contains("Local Symbolic Synthesis", s.RecordingRights);
                Assert.Greater(s.Notes.Count, 8);
            }

            // Spatial & wall-occluded hearing, completely invariant to ObserverMuted = true/false.
            var env = new MusicalEnvironment();
            env.Sources.Add(new MusicalSoundSource
            {
                SourceId = "piano-corner",
                Position = new Vector3(1f, 0f, 1f),
                ActiveScore = catalog[0],
                IsPlayableInstrument = true,
                BaseLoudness = 0.90f
            });

            env.ObserverMuted = true;
            env.ObserverVolume = 0.0f;
            List<PerceivedMusicalEvent> heardMuted = env.StepAndPerceiveAtEar(new Vector3(1.5f, 0f, 1f), new WallOcclusion(1f));
            Assert.AreEqual(1, heardMuted.Count, "Squire hearing must remain active even when ObserverMuted is true.");

            env.ObserverMuted = false;
            env.ObserverVolume = 1.0f;
            env.Sources[0].CurrentNoteIndex = 0;
            List<PerceivedMusicalEvent> heardUnmuted = env.StepAndPerceiveAtEar(new Vector3(1.5f, 0f, 1f), new WallOcclusion(1f));
            Assert.AreEqual(heardMuted[0].AttenuatedLoudness, heardUnmuted[0].AttenuatedLoudness, 1e-6f);

            // Wall occlusion reduces ear loudness.
            env.Sources[0].CurrentNoteIndex = 0;
            List<PerceivedMusicalEvent> heardOccluded = env.StepAndPerceiveAtEar(new Vector3(1.5f, 0f, 1f), new WallOcclusion(0.35f));
            Assert.Less(heardOccluded[0].AttenuatedLoudness, heardUnmuted[0].AttenuatedLoudness);
        }

        [Test]
        public void MusicalPerception_ConnectsToAtlasAndLibrary_AndDevelopsDistinctPreferences()
        {
            IReadOnlyList<MusicalScore> catalog = ClassicalRepertoire.BuildInitialClassicalCatalog();
            MusicalScore bach = catalog[0];
            MusicalScore debussy = catalog[5];

            var arthur = AgentPersistentState.CreateNew(new PersonSpec { Id = "son", DisplayName = "Arthur", BirthSeed = 303 });
            var alice = AgentPersistentState.CreateNew(new PersonSpec { Id = "daughter", DisplayName = "Alice", BirthSeed = 404 });

            var arthurMusic = new MusicalPerceptionState(303);
            var aliceMusic = new MusicalPerceptionState(404);
            var env = new MusicalEnvironment();
            env.Sources.Add(new MusicalSoundSource { SourceId = "mentor-inst", Position = Vector3.Zero, ActiveScore = bach, IsMentorDemonstration = true });
            env.Sources.Add(new MusicalSoundSource { SourceId = "room-piano", Position = new Vector3(1f, 0f, 0f), ActiveScore = debussy });

            for (int i = 0; i < 16; i++)
            {
                List<PerceivedMusicalEvent> heard = env.StepAndPerceiveAtEar(Vector3.Zero);
                arthurMusic.ObserveMusicalEvent(heard[0], arthur.EnsureLinguisticAtlas(), arthur.Library, i * 50L, activeParticipation: i % 2 == 0);
                aliceMusic.ObserveMusicalEvent(heard[1], alice.EnsureLinguisticAtlas(), alice.Library, i * 50L, activeParticipation: false);
            }

            Assert.Greater(arthurMusic.AnticipationAccuracy, 0.4f);
            Assert.IsTrue(arthur.LinguisticAtlas.Nodes.ContainsKey("music:bach_goldberg"));
            Assert.IsTrue(alice.LinguisticAtlas.Nodes.ContainsKey("music:debussy_clair_de_lune"));
            Assert.AreNotEqual(
                arthurMusic.EmergentWorkPreference.Keys.First(),
                aliceMusic.EmergentWorkPreference.Keys.First());
        }

        [Test]
        public void MusicDevelopmentalCohorts_A_Through_F_RunMatchedExperimentAndPreserveHonestResults()
        {
            IReadOnlyList<MusicalScore> catalog = ClassicalRepertoire.BuildInitialClassicalCatalog();
            MusicalScore vivaldi = catalog[2];
            MusicalScore vivaldiShuffled = vivaldi.CreateTemporallyShuffledCopy(seed: 111);
            MusicalScore repetitive = ClassicalRepertoire.BuildRepetitiveSimpleScore();
            MusicalScore diverse = ClassicalRepertoire.BuildDiverseGenreScore();

            var baselineBridge = new ReciprocalWetwareBridge("son", 303, WetwareBridgeMode.ReciprocalPlastic, 128);

            foreach (MusicCohortCondition cohort in Enum.GetValues(typeof(MusicCohortCondition)))
            {
                var musicState = new MusicalPerceptionState(303);
                var atlas = new PersonalLinguisticAtlas("son", 303);
                var bridge = new ReciprocalWetwareBridge("son", 303, WetwareBridgeMode.ReciprocalPlastic, 128);
                var symStream = SymphonicStreamScheduler.GenerateStream(
                    cohort == MusicCohortCondition.D_TemporallyShuffledClassical ? SymphonicStreamMode.TemporallyShuffled
                    : cohort == MusicCohortCondition.E_DiverseGenres ? SymphonicStreamMode.DiverseStructured
                    : cohort == MusicCohortCondition.B_RepetitiveSimple ? SymphonicStreamMode.RepetitiveLowVariation
                    : SymphonicStreamMode.Structured,
                    steps: 32,
                    seed: 303);

                MusicalScore score = cohort == MusicCohortCondition.B_RepetitiveSimple ? repetitive
                    : cohort == MusicCohortCondition.C_ClassicalStructuredVariation ? vivaldi
                    : cohort == MusicCohortCondition.D_TemporallyShuffledClassical ? vivaldiShuffled
                    : cohort == MusicCohortCondition.E_DiverseGenres ? diverse
                    : cohort == MusicCohortCondition.F_ActiveParticipationEnsemble ? vivaldi
                    : null;

                for (int step = 0; step < 32; step++)
                {
                    if (score != null)
                    {
                        MusicNoteEvent n = score.Notes[step % score.Notes.Count];
                        var evt = new PerceivedMusicalEvent("cohort-src", score.WorkId, n.MidiNote, 0.7f, score.TempoBpm, 1f, n.Timbre);
                        musicState.ObserveMusicalEvent(evt, atlas, null, step * 50L, cohort == MusicCohortCondition.F_ActiveParticipationEnsemble);
                    }

                    SymphonicStreamScheduler.ApplyToBridge(bridge, symStream[step], 0.05f);
                    if (step % 8 == 7)
                        bridge.ApplyExperiencedOutcome(step, "cohort:" + step, musicState.AnticipationAccuracy >= 0.5f, 0.5f);
                }

                float diffFromBaseline = SymphonicStreamScheduler.NeuralDifferentiation(bridge, baselineBridge);
                Assert.Greater(bridge.TotalSpikes, 0L);
                TestContext.WriteLine(
                    $"[{cohort}] anticipation={musicState.AnticipationAccuracy:F3} atlasUnits={atlas.Nodes.Count} " +
                    $"spikes={bridge.TotalSpikes} neuralDiff={diffFromBaseline:F4}");
            }
        }
    }
}
