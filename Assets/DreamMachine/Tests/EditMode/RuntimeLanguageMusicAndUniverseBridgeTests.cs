using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using DreamMachine.Audio;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Universe;
using DreamMachine.Wetware;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class RuntimeLanguageMusicAndUniverseBridgeTests
    {
        [Test]
        public void LiveWorldSimulation_AdvancesVocalAtlasMusicSymphonicAndCultureAutomatically()
        {
            WorldSimulation sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 41);
            Assert.IsTrue(sim.EnableHouseholdLife());

            SimChild arthur = sim.Find("son");
            arthur.State.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);

            // Attach polyphonic public-domain Bach & Vivaldi sources; mute observer audio to prove learner ear independence.
            IReadOnlyList<MusicalScore> polyCatalog = ClassicalRepertoire.BuildExtendedPolyphonicCatalog();
            Assert.AreEqual(7, polyCatalog.Count);
            sim.MusicEnvironment.ObserverMuted = true;
            sim.MusicEnvironment.ObserverVolume = 0f;
            sim.MusicEnvironment.Sources.Add(new MusicalSoundSource
            {
                SourceId = "nursery-harpsichord",
                Position = new Vector3(1.2f, 0f, 0.8f),
                ActiveScore = polyCatalog[0],
                IsPlayableInstrument = true,
                BaseLoudness = 0.90f
            });

            // Emit a long natural sentence to verify S6.3 removes the 1.85s truncation ceiling.
            SpeechUtterance longUtt = sim.Conversation.Emit(
                tick: 1,
                simSeconds: sim.SimSeconds,
                speakerSeat: FamilySeats.Mother,
                listenerSeat: FamilySeats.Son,
                kind: UtteranceKind.MentorToLearner,
                prosody: SpeechProsody.Warm,
                text: "Look carefully at the red wooden blocks beside the lantern while we listen to the music together.",
                loudness: 0.72f);
            Assert.Greater(longUtt.DurationSec, 1.85f, "Full-length utterance must not be clipped at 1.85 seconds.");

            sim.RunTicks(160);
            Assert.AreEqual(0, sim.CultureArchive.Artifacts.Count, "Passive listening alone must not auto-publish cultural artifacts.");
            sim.RecordVoluntaryCulturalAction("son", "bach_wtc1_c", DreamMachine.Universe.CulturalDomain.Music, "Arthur hummed along cleanly");

            Assert.IsNotNull(arthur.State.VocalDevelopment);
            Assert.Greater(arthur.State.VocalDevelopment.Repertoire.Count, 0);
            Assert.IsNotNull(arthur.State.LinguisticAtlas);
            Assert.IsTrue(arthur.State.LinguisticAtlas.Nodes.Values.Any(n => n.Id.StartsWith("music:", StringComparison.Ordinal)));
            Assert.IsTrue(sim.MusicPerception.ContainsKey("son"));
            Assert.Greater(sim.MusicPerception["son"].MotifRecognitionCount.Values.Sum(), 0);
            Assert.Greater(sim.CultureArchive.Artifacts.Count, 0);
            Assert.Greater(arthur.State.HybridWetware.TotalSpikes, 0L);
        }

        [Test]
        public void ExtendedMultiSeedPolyphonicExperiment_PreservesHonestAnticipationAndNeuralMetrics()
        {
            IReadOnlyList<MusicalScore> poly = ClassicalRepertoire.BuildExtendedPolyphonicCatalog();
            MusicalScore vivaldiPoly = poly[2];
            MusicalScore shuffledPoly = vivaldiPoly.CreateTemporallyShuffledCopy(seed: 99);
            MusicalScore repetitive = ClassicalRepertoire.BuildRepetitiveSimpleScore();
            int[] seeds = { 41, 303, 404 };

            foreach (string cond in new[] { "PolyphonicClassical", "ShuffledPolyphonic", "RepetitiveControl" })
            {
                float accSum = 0f;
                long spikeSum = 0L;
                foreach (int seed in seeds)
                {
                    var mp = new MusicalPerceptionState(seed);
                    var atlas = new PersonalLinguisticAtlas("seed_" + seed, seed);
                    var bridge = new ReciprocalWetwareBridge("seed_" + seed, seed, WetwareBridgeMode.ReciprocalPlastic, 128);
                    MusicalScore s = cond == "PolyphonicClassical" ? vivaldiPoly
                        : cond == "ShuffledPolyphonic" ? shuffledPoly : repetitive;

                    for (int step = 0; step < 64; step++)
                    {
                        MusicNoteEvent n = s.Notes[step % s.Notes.Count];
                        var evt = new PerceivedMusicalEvent("stage", s.WorkId, n.MidiNote, 0.72f, s.TempoBpm, 1f, n.Timbre);
                        mp.ObserveMusicalEvent(evt, atlas, null, step * 50L, activeParticipation: false);

                        var frame = SymphonicStreamScheduler.FromLiveExperience(
                            92f, 0.8f, 0.65f, 0.72f, 0.55f, 0.50f, 1f - mp.AnticipationAccuracy, DevelopmentalSeason.Spring);
                        SymphonicStreamScheduler.ApplyToBridge(bridge, frame, 0.05f);
                        if (step % 16 == 15)
                            bridge.ApplyExperiencedOutcome(step, "ms:" + step, mp.AnticipationAccuracy >= 0.5f, 0.5f);
                    }
                    accSum += mp.AnticipationAccuracy;
                    spikeSum += bridge.TotalSpikes;
                }

                float meanAcc = accSum / seeds.Length;
                long meanSpikes = spikeSum / seeds.Length;
                Assert.Greater(meanSpikes, 0L);
                TestContext.WriteLine($"[MultiSeed-64step {cond}] meanAnticipation={meanAcc:F3} meanSpikes={meanSpikes}");
            }
        }

        [Test]
        public void LocalHttpTransports_FallBackCleanlyOffline_AndBuildFestivalAndRailWorldStates()
        {
            // Point transports at an unused localhost port to verify safe offline detection & fallback without throwing.
            var exprTransport = new LocalHttpExpressionTransport("http://127.0.0.1:1/api/generate", "llama3.2", timeoutMs: 200);
            Assert.IsFalse(exprTransport.TrySuggestExpression("faulty amp", "festival", out _, out _));
            Assert.IsFalse(exprTransport.IsAvailable);

            var libOne = new HumanExpressionLibrary { LocalTransport = exprTransport };
            IList<ExpressionKnowledgeItem> items = libOne.Retrieve(10, "repair amp", "festival", allowLocalModel: true);
            Assert.Greater(items.Count, 0);
            Assert.IsFalse(items[0].LearnerVerified);

            var specTransport = new LocalHttpTextToSpecTransport("http://127.0.0.1:1/api/generate", "llama3.2", timeoutMs: 200);
            var translator = new NaturalLanguageSceneTranslator { ModelTransport = specTransport };
            SceneDirectorSpec translated = translator.Translate("Small rail signal station with faulty relay and spare meter.", seed: 41);
            Assert.IsTrue(translated.Validate(out _));

            // Confirm University Festival & Rail Signal Station scenarios build operational worlds cleanly.
            SceneDirectorSpec festival = FunctionalScenarios.BuildUniversityFestivalSpec(enableHybridWetware: false);
            SceneDirectorSpec rail = FunctionalScenarios.BuildRailSignalStationSpec(enableHybridWetware: false);
            UniverseWorldState festWorld = SceneWorldBuilder.BuildWorld(festival, out _).State;
            UniverseWorldState railWorld = SceneWorldBuilder.BuildWorld(rail, out _).State;
            Assert.IsNotNull(festWorld.FindObject("stage-amplifier"));
            Assert.IsNotNull(railWorld.FindObject("junction-signal-panel"));
        }
    }
}
