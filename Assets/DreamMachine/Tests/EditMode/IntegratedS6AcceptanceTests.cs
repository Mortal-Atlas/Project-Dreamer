using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using DreamMachine.Audio;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Universe;
using DreamMachine.Util;
using DreamMachine.Vision;
using DreamMachine.Wetware;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class IntegratedS6AcceptanceTests
    {
        [Test]
        public void S6_11_IntegratedContinuousExistence_ThreePairsLanguageMusicDreamsCultureWetwareAndSaveRestore()
        {
            PopulationConfig threePairs = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 1);
            WorldSimulation sim = WorldSimulation.Create(threePairs, QualityPreset.Phone, 41);
            Assert.AreEqual(6, sim.Population.People.Count);
            Assert.AreEqual(3, sim.Children.Count);

            SimChild arthur = sim.Find("son");
            SimChild alice = sim.Find("daughter");
            SimChild leo = sim.Find("squire_3_leo");
            Assert.IsNotNull(leo);

            // Attach adapted plastic connectome on Arthur, 128-cell SyntheticWetware on Alice, SiliconOnly baseline on Leo.
            ConnectomeGraph adaptedConnectome = ConnectomeAdapter.AdaptForHumanoidSquire(
                FlyWireConnectomeImporter.BuildMushroomBodyCentralComplexFixture(783));
            arthur.State.EnableConnectomeWetware(
                adaptedConnectome, WetwareBridgeMode.ReciprocalPlastic, WetwareBackendKind.ConnectomeAdaptedPlastic, enableDevelopmentalPlasticity: true);
            alice.State.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
            leo.State.EnableHybridWetware(WetwareBridgeMode.SiliconOnly, 128);

            // Attach extended polyphonic classical music with observer audio muted (must still reach Squires).
            IReadOnlyList<MusicalScore> poly = ClassicalRepertoire.BuildExtendedPolyphonicCatalog();
            sim.MusicEnvironment.ObserverMuted = true;
            sim.MusicEnvironment.ObserverVolume = 0f;
            sim.MusicEnvironment.Sources.Add(new MusicalSoundSource
            {
                SourceId = "hall-harpsichord",
                Position = new Vector3(1.5f, 0f, 1.0f),
                ActiveScore = poly[0],
                IsPlayableInstrument = true,
                BaseLoudness = 0.92f
            });

            // Provide grounded multimodal + spoken exposure for each Squire without teacher motor leakage.
            for (int c = 0; c < sim.Children.Count; c++)
            {
                SimChild child = sim.Children[c];
                child.State.Observations.Add(new VisualObservation
                {
                    ObjectId = "lantern", Category = "light", Color = "#FFBB55", Shape = "cube",
                    Day = 1, Trial = c + 1, PixelCount = 80, Source = "camera"
                });
                var cue = new SensoryFeatureCue(0.95f, 0.72f, 0.30f, 0.45f, 0.25f);
                for (int r = 0; r < 3; r++)
                {
                    child.State.Lexicon.ObserveGroundedUtterance(
                        20 + r, 0x1A77u, 0.85f, cue, hasJointAttention: true, debugHint: "lantern");
                }
            }

            // Emit full-length mentor utterance (> 1.85s unclipped) directly into Conversation.
            SpeechUtterance mentorSpeech = sim.Conversation.Emit(
                tick: 10,
                simSeconds: sim.SimSeconds,
                speakerSeat: FamilySeats.Mother,
                listenerSeat: FamilySeats.Son,
                kind: UtteranceKind.MentorToLearner,
                prosody: SpeechProsody.Warm,
                text: "Listen to the harpsichord phrases and compare the glowing bench lantern with the sound of the chime.",
                loudness: 0.75f);
            Assert.Greater(mentorSpeech.DurationSec, 1.85f);

            // Run across Day 1 awake (recording voluntary musical participation during Day 1) -> night consolidation -> Day 2 awake (1,200 ticks = 60 sim seconds).
            sim.RunTicks(300);
            Assert.AreEqual(0, sim.CultureArchive.Artifacts.Count);
            sim.RecordVoluntaryCulturalAction("son", "bach_wtc1_c", CulturalDomain.Music, "Arthur voluntarily played along");
            sim.RecordVoluntaryCulturalAction("daughter", "mozart_k545_1", CulturalDomain.Music, "Alice voluntarily accompanied", shared: true);
            sim.RunTicks(300);
            sim.ConsolidateNightLearning();
            sim.RunTicks(600);

            Assert.AreEqual(1200, sim.TickCount);
            Assert.AreEqual(1200L * 50L, sim.CoordinateMilliseconds);

            // All 3 Squires developed independent private states, vocal repertoires, atlases, and dream archives.
            foreach (SimChild child in sim.Children)
            {
                Assert.Greater(child.State.Library.Count, 0);
                Assert.Greater(child.State.Dreams.Episodes.Count, 0);
                Assert.Greater(child.State.LinguisticAtlas.Nodes.Count, 0);
                Assert.Greater(child.State.VocalDevelopment.Repertoire.Count, 0);
                Assert.IsTrue(sim.MusicPerception.ContainsKey(child.Spec.Id));
            }

            // Neural differentiation: Connectome (Arthur) and SyntheticLattice (Alice) spiked > 0; SiliconOnly (Leo) == 0.
            Assert.Greater(arthur.State.HybridWetware.TotalSpikes, 0L);
            Assert.Greater(alice.State.HybridWetware.TotalSpikes, 0L);
            Assert.AreEqual(0L, leo.State.HybridWetware.TotalSpikes);

            // Emergent culture recorded voluntary musical participation during Day 1.
            Assert.Greater(sim.CultureArchive.Artifacts.Count, 0);
            Assert.Greater(sim.CultureArchive.ComputeAnnualTopRankings(CulturalDomain.Music, year: 1).Count, 0);

            // Validated SHA-256 late render intake attaches onto Arthur's dream without altering live ticks/L3.
            DreamEpisodeRecord arthurEp = arthur.State.Dreams.Episodes[0];
            string spoolDir = Path.Combine(Path.GetTempPath(), "s6_acc_spool_" + Guid.NewGuid().ToString("N"));
            try
            {
                string epDir = Path.Combine(spoolDir, "ep1");
                Directory.CreateDirectory(epDir);
                string vidPath = Path.Combine(epDir, "dream.mp4");
                File.WriteAllBytes(vidPath, Encoding.UTF8.GetBytes("S6-ACCEPTANCE-VERIFIED-MP4"));
                string sha = DreamArchive.ComputeFileSha256Hex(vidPath);
                File.WriteAllText(Path.Combine(epDir, "completed.json"), MiniJson.Stringify(new Dictionary<string, object>
                {
                    { "ownerAgentId", "son" },
                    { "episodeId", arthurEp.EpisodeId },
                    { "inputSha256", arthurEp.InputChecksumSha256 },
                    { "outputSha256", sha },
                    { "mediaPath", "dream.mp4" },
                    { "mediaKind", "video" }
                }));

                int beforeL3 = arthur.State.Library.Count;
                sim.ScanDreamSpoolDirectory(spoolDir, out int attached, out int rejected);
                Assert.AreEqual(1, attached);
                Assert.AreEqual(0, rejected);
                Assert.AreEqual(1200, sim.TickCount);
                Assert.AreEqual(beforeL3, arthur.State.Library.Count);
            }
            finally
            {
                if (Directory.Exists(spoolDir))
                    Directory.Delete(spoolDir, recursive: true);
            }

            // Read-only observatory snapshots isolate live state.
            DreamArchive roDreams = arthur.State.Dreams.CaptureReadOnlySnapshot();
            roDreams.Episodes.Clear();
            Assert.AreEqual(1, arthur.State.Dreams.Episodes.Count);

            // Full save/restore preserves causal identity, connectome backend, dreams, and atlas.
            byte[] ckpt = sim.CaptureCheckpoint();
            WorldSimulation restored = WorldSimulation.RestoreCheckpoint(ckpt);
            SimChild restoredArthur = restored.Find("son");
            Assert.AreEqual(sim.TickCount, restored.TickCount);
            Assert.AreEqual(WetwareBackendKind.ConnectomeAdaptedPlastic, restoredArthur.State.HybridWetware.BackendKind);
            Assert.AreEqual(DreamRenderStatus.Completed, restoredArthur.State.Dreams.Episodes[0].RenderStatus);
            Assert.AreEqual(arthur.State.LinguisticAtlas.Nodes.Count, restoredArthur.State.LinguisticAtlas.Nodes.Count);
        }

        [Test]
        public void S6_8_And_S6_9_ExtendedLifetime_MultigenerationalReproductionAndBranchIsolation()
        {
            // Run extended University Festival scenario with cognitive steps producing real lived records.
            SceneDirectorSpec festival = FunctionalScenarios.BuildUniversityFestivalSpec(enableHybridWetware: true);
            FunctionalUniverseEngine engine = SceneWorldBuilder.BuildWorld(festival, out Dictionary<string, AgentPersistentState> cast);
            AgentPersistentState arthur = cast["son"];
            AgentPersistentState alice = cast["daughter"];

            var livedEp = new FoundationEpisode(
                "ep:fest-prep", 18.0, FoundationSource.Lived, "festival-prep",
                "Inspected amplifier stage cabling", "cabling=checked", Array.Empty<string>());
            var livedFoundation = new DevelopmentalFoundation(
                "son", 18.0, new[] { livedEp }, Array.Empty<FoundationCompetency>());
            PriorLifeRunReport priorReport = DevelopmentalHistoryRunner.RunAcceleratedHistory(arthur, livedFoundation, engine, stepsPerEpisode: 2);
            Assert.Greater(priorReport.SimulatedEpisodesExecuted, 0);

            for (int step = 0; step < 6; step++)
            {
                engine.AdvanceFixedStep(0.05);
                UniverseCognitiveRunner.StepSquireDecision(arthur, engine, "repair-stage-audio", "festival", 4);
                UniverseCognitiveRunner.StepSquireDecision(alice, engine, "explore-stage", "festival", 4);
            }

            // Elapsed chronological age (~18y) vs actual accumulated lived records remain tracked distinctly.
            Assert.Greater(arthur.Physiology.AgeDays, 6000f);
            Assert.Greater(arthur.Library.Count, 0);

            var legacy = new LegacyArchive();
            AgentPersistentState gen1Bounded = GenerationalReproductionEngine.CreateNaturalNewborn(
                "gen1_mira", "Mira", 1101, new[] { arthur, alice }, legacy, 50000L, permitBoundedInheritance: true);
            AgentPersistentState gen1ZeroControl = GenerationalReproductionEngine.CreateNaturalNewborn(
                "gen1_ctrl", "Mira-Control", 1102, new[] { arthur, alice }, legacy, 50100L, permitBoundedInheritance: false);

            Assert.AreEqual(1, gen1Bounded.Generation);
            Assert.AreEqual(0, gen1Bounded.Library.All().Count(r => r.Origin == ExperienceOrigin.Lived));
            Assert.AreEqual(0, gen1ZeroControl.Library.Count);
            Assert.LessOrEqual(gen1Bounded.Library.Count, ArtificialInheritanceGenome.MaxTinyFragments);
            Assert.AreNotEqual(gen1Bounded.BirthSeed, arthur.BirthSeed);

            // Canon counterfactual fork isolates branch divergence cleanly.
            var canon = new CanonEventManager();
            int arthurL3Before = arthur.Library.Count;
            AgentPersistentState forkedArthur = canon.ForkCounterfactualBranch(
                arthur, "main", "cf-guild-solo", "Stayed solo in workshop", 52000L);
            forkedArthur.Library.AppendExperience("cf:solo-discovery", "Built isolated acoustic baffle", "trial", 0.9f, 520, "trial", ExperienceOrigin.Lived);
            Assert.AreEqual(arthurL3Before, arthur.Library.Count);
            Assert.AreEqual(arthurL3Before + 1, forkedArthur.Library.Count);

            // Voluntary consolidation preserves contradictions & contributor attribution without forced consent.
            ConsolidationReport cons = MindConsolidationEngine.VoluntaryConsolidate(
                "merged_s6", "Merged-S6", 1201, new[] { arthur, alice }, voluntaryConsentConfirmed: true, legacy, 55000L);
            Assert.IsTrue(cons.VoluntaryConsentVerified);
            Assert.AreEqual(2, cons.ContributorIds.Count);
            Assert.IsTrue(legacy.Records.ContainsKey("merged_s6"));
        }
    }
}
