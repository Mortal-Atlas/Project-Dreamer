using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DreamMachine.Audio;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Universe;
using DreamMachine.Util;
using DreamMachine.Vision;
using DreamMachine.Wetware;
using NUnit.Framework;

namespace DreamMachine.Tests.EditMode
{
    public sealed class S614FunctionalMindCommissioningTests
    {
        [Test]
        public void SensoryCanvasPayload_EncodesMultimodalChannelsInto40DCallosum_AndPersists()
        {
            var cfg = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
            AgentPersistentState agent = AgentPersistentState.CreateNew(cfg.Find("son"));
            agent.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
            agent.EnableCallosum(CallosumControlMode.BandwidthConstrained, 50, 10, CallosumRepresentationProfile.Multimodal40D);
            SharedMentalCanvas canvas = agent.EnsureMentalCanvas();

            var sensory = new SensoryCanvasPayload();
            for (int i = 0; i < 16; i++) sensory.VisualPatch[i] = 0.25f + i * 0.03f;
            sensory.AuditorySpectrum[0] = 0.72f;
            sensory.SpatialOccupancy[0] = 0.45f;
            sensory.SemanticSignature[0] = 0.88f;
            sensory.TactileForces[0] = 0.35f;
            sensory.ProprioceptivePose[0] = 0.55f;

            canvas.ObserveMultimodalReality(
                "stage-amplifier", "Stage PA Amplifier", "audio-equipment",
                1.5f, 0.7f, 0.8f, 0.9f, 0.25f, 0.1f, 100L, sensory, "env:amp");

            float[] vec40 = canvas.EncodeToCallosumVector(40);
            Assert.AreEqual(40, vec40.Length);
            Assert.Greater(Math.Abs(vec40[0]), 0.1f, "Visual channel band must reflect SensoryCanvasPayload.");
            Assert.Greater(Math.Abs(vec40[8]), 0.1f, "Auditory channel band must reflect SensoryCanvasPayload.");
            Assert.Greater(Math.Abs(vec40[16]), 0.1f, "Spatial channel band must reflect SensoryCanvasPayload.");
            Assert.Greater(Math.Abs(vec40[24]), 0.1f, "Semantic channel band must reflect SensoryCanvasPayload.");
            Assert.Greater(Math.Abs(vec40[32]), 0.1f, "Sensorimotor tactile channel must reflect SensoryCanvasPayload.");

            // Strict causal horizon check: transmitting at 100ms with 50ms latency does not leak at 100ms.
            agent.Callosum.StepBidirectional(agent.HybridWetware, 100L, vec40, 0.05, "sensory:amp");
            Assert.AreEqual(0f, agent.Callosum.LastWetwareCompleteness, 1e-6f);

            string json = agent.ToJson();
            AgentPersistentState restored = AgentPersistentState.FromJson(json, beginNewSession: false);
            Assert.IsTrue(restored.MentalCanvas.Entities[0].Sensory.HasStructuredContent);
            Assert.AreEqual(0.72f, restored.MentalCanvas.Entities[0].Sensory.AuditorySpectrum[0], 1e-4f);
        }

        [Test]
        public void ExperienceBuffer_FunctionalProcessing_AssociativeRecall_AndNonDroppingBackpressure()
        {
            var cfg = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
            AgentPersistentState agent = AgentPersistentState.CreateNew(cfg.Find("son"));
            agent.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
            agent.EnableCallosum(CallosumControlMode.Instantaneous, 0, 16);
            agent.Library.AppendExperience(
                "mem:amp_fix", "Reseating preamp jack fixes line hum", "workshop-evidence",
                0.85f, 5, "unit-test", ExperienceOrigin.Lived, "amplifier hum");

            ExperienceBuffer buffer = agent.EnsureExperienceQueue();

            // Exceed MaxPendingItems (48) -> verify overflow items move cleanly into _deferredOverflow without losing urgent work.
            for (int i = 0; i < 60; i++)
            {
                bool urgent = i == 55;
                buffer.Enqueue(
                    100L + i * 10L,
                    urgent ? ExperienceItemKind.DreamTask : ExperienceItemKind.SensoryObservation,
                    CanvasSourceKind.ObservedReality,
                    urgent ? "Urgent consolidation dream cue" : $"Ambient dust frame {i}",
                    $"obs:{i}",
                    urgent ? 0.95f : 0.15f,
                    0.2f,
                    urgent ? 0.9f : 0.1f,
                    urgent ? 0.8f : 0.1f,
                    urgent ? 0.8f : 0.05f,
                    0f,
                    "ambient");
            }
            Assert.IsTrue(buffer.BackpressureActive);
            Assert.AreEqual(48, buffer.PendingQueue.Count);
            Assert.AreEqual(12, buffer.DeferredOverflowCount);
            Assert.IsTrue(buffer.PendingQueue.Any(x => x.Kind == ExperienceItemKind.DreamTask));

            // Save & restore preserves both pending and deferred queues cleanly.
            AgentPersistentState restored = AgentPersistentState.FromJson(agent.ToJson(), beginNewSession: false);
            Assert.AreEqual(12, restored.ExperienceQueue.DeferredOverflowCount);

            // Enqueue high-priority RelevantMemory & UnresolvedQuestion -> process functionally -> assert canvas & MindCloud updates!
            restored.ExperienceQueue.Enqueue(
                900L, ExperienceItemKind.RelevantMemory, CanvasSourceKind.RememberedLived,
                "Check amplifier hum history", "mem:amp_fix", 0.99f, 0.8f, 0.95f, 0.85f, 0.5f, 0f, "amplifier");
            restored.ExperienceQueue.Enqueue(
                910L, ExperienceItemKind.UnresolvedQuestion, CanvasSourceKind.CounterfactualPossibility,
                "Why does preamp clip remain off?", "q:clip", 0.98f, 0.8f, 0.9f, 0.92f, 0.4f, 0.6f, "amplifier");

            ExperienceProcessingOutcome out1 = restored.ExperienceQueue.ProcessNextFunctional(restored, 950L, 1.0f, tick: 12);
            ExperienceProcessingOutcome out2 = restored.ExperienceQueue.ProcessNextFunctional(restored, 960L, 1.0f, tick: 13);
            ExperienceProcessingOutcome out3 = restored.ExperienceQueue.ProcessNextFunctional(restored, 970L, 1.0f, tick: 14);
            Assert.IsTrue(out1.Processed && out2.Processed && out3.Processed);
            Assert.IsTrue(out1.UpdatedCanvas || out2.UpdatedCanvas);
            Assert.IsTrue(out1.UpdatedMindCloud || out2.UpdatedMindCloud);
            Assert.Greater(restored.EnsureMindCloud().RetrievedItems.Count + restored.EnsureMindCloud().Questions.Count, 0);
            Assert.AreEqual(3, restored.ExperienceQueue.TotalCompleted);
            Assert.Less(restored.ExperienceQueue.DeferredOverflowCount, 12, "Completing items must promote deferred overflow without dropping them.");
        }

        [Test]
        public void WorldSimulation_IndividualSleep_ConstructsMultimodalDreamSequence()
        {
            var pop = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
            var sim = WorldSimulation.Create(pop, QualityPreset.Phone, 614);
            sim.EnableHouseholdLife();
            SimChild son = sim.Find("son");
            son.State.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
            son.State.EnableCallosum(CallosumControlMode.BandwidthConstrained, 40, 4);
            son.State.EnsureMentalCanvas();
            son.State.EnsureExperienceQueue();

            sim.RunTicks(30);
            sim.SetIndividualSleeping("son", true);
            Assert.IsTrue(sim.ConsolidateIndividualNight("son"));

            Assert.IsTrue(sim.LastDreamSequences.TryGetValue("son", out MultimodalDreamSequence seq));
            Assert.IsNotNull(seq);
            Assert.GreaterOrEqual(seq.Frames.Count, 2);
            Assert.IsTrue(seq.Frames.Any(f => !string.IsNullOrEmpty(f.AudioCue) && !string.IsNullOrEmpty(f.ProprioceptiveRehearsal)));
            Assert.Greater(son.State.EnsureDreams().Episodes.Count, 0);
        }

        [Test]
        public void DevelopmentalArtifactRegistry_PersistsToJson_AndRejectsDegenerateForagedWalkPolicy()
        {
            var pop = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
            AgentPersistentState veteran = AgentPersistentState.CreateNew(pop.Find("son"));
            veteran.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
            veteran.EnableCallosum(CallosumControlMode.BandwidthConstrained, 40, 8);
            veteran.Walker.Practice(24, 0.7f, new SeededRandom(9001), null, 0f, 1f);

            var synth = new VoiceSynth(22050);
            var vp = new VoiceParams { TonguePosition = 0.5f, TongueDiameter = 0.5f, LipOpening = 0.65f, Jaw = 0.5f, PitchHz = 140f, Tenseness = 0.6f, Glottal = 1f, Loudness = 0.75f, TractLength = 0.17f, BodySize = 1f };
            AcousticSignature sig = AcousticSignature.ExtractFromPinkTrombone(synth, vp, new float[640], 640);
            veteran.EnsureVocalDevelopment().PracticeTargetAcoustic("word:test", sig, 1f, iterations: 2, sampleCount: 640);
            veteran.EnsureLinguisticAtlas().ObserveWordOrUnit("word:test", "test", LinguisticUnitKind.Word, "lab", "check", "cue", true, 0.4f, ExperienceOrigin.Lived, 10);

            var registry = new DevelopmentalArtifactRegistry();
            registry.ExtractFromValidatedIndividual(veteran, "vet614", "1.0.0", minWalkDistance: 0.25f);

            string tempPath = Path.Combine(Path.GetTempPath(), "s614_art_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                registry.SaveToFile(tempPath);
                DevelopmentalArtifactRegistry loaded = DevelopmentalArtifactRegistry.LoadFromFile(tempPath);
                Assert.AreEqual(registry.Artifacts.Count, loaded.Artifacts.Count);

                AgentPersistentState matureRecipient = AgentPersistentState.CreateNew(pop.Find("daughter"));
                matureRecipient.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
                matureRecipient.EnableCallosum(CallosumControlMode.BandwidthConstrained, 40, 8);

                foreach (var art in loaded.Artifacts.Values)
                    Assert.IsTrue(art.TryApplyToIndividual(matureRecipient, 0, out string err), err);

                OperationalVerificationResult okRes = DevelopmentalArtifactRegistry.VerifyPostTransferCompetence(matureRecipient);
                Assert.IsTrue(okRes.Passed, okRes.DiagnosticSummary);
                Assert.IsTrue(okRes.LocomotionVerified);
                Assert.IsTrue(okRes.VocalVerified);
                Assert.Greater(okRes.MeasuredWalkEvalDistance, 0.25f);

                // Security/honesty control: degenerate zeroed genome with forged BestDistance=5.0 MUST fail kinematic verification!
                AgentPersistentState forged = AgentPersistentState.CreateNew(pop.Find("son"));
                Array.Clear(forged.Walker.Genome, 0, forged.Walker.Genome.Length);
                forged.Walker.BestDistance = 5.0f;
                forged.EnsureLinguisticAtlas().ObserveWordOrUnit("w", "w", LinguisticUnitKind.Word, "c", "m", "q", true, 0f, ExperienceOrigin.Lived, 1);

                OperationalVerificationResult forgedRes = DevelopmentalArtifactRegistry.VerifyPostTransferCompetence(forged);
                Assert.IsFalse(forgedRes.LocomotionVerified, "Degenerate genome with forged BestDistance must never pass physical competence verification.");
                Assert.IsFalse(forgedRes.Passed);
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
        }

        [Test]
        public void Mature18yArthurFestivalCommissioning_ExecutesUnscriptedPerceptionDecisionDreamWake_VsNewbornControl()
        {
            // 1. Prepare validated persistent developmental artifacts + prior foundation.
            var pop = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
            AgentPersistentState veteran = AgentPersistentState.CreateNew(pop.Find("son"));
            veteran.Day = 365;
            veteran.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
            veteran.EnableCallosum(CallosumControlMode.BandwidthConstrained, 40, 8, CallosumRepresentationProfile.Multimodal40D);
            veteran.Walker.Practice(24, 0.7f, new SeededRandom(4141), null, 0f, 1f);
            veteran.EnsureLinguisticAtlas().ObserveWordOrUnit("term:capacitor", "capacitor", LinguisticUnitKind.Word, "electronics", "amp", "part", true, 0.4f, ExperienceOrigin.Lived, 20);

            var registry = new DevelopmentalArtifactRegistry();
            registry.ExtractFromValidatedIndividual(veteran, "arthur_v1", "1.0.0", minWalkDistance: 0.25f);

            var foundation = new DevelopmentalFoundation(
                characterId: "arthur_prior",
                ageYears: 18.0,
                episodes: new[]
                {
                    new FoundationEpisode("ep_walk", 1.2, FoundationSource.Lived, "sim_prev", "Balanced and walked independently in home corridor", "walk_stable", Array.Empty<string>()),
                    new FoundationEpisode("ep_amp", 15.0, FoundationSource.Lived, "sim_prev", "Troubleshot amplifier hum and loose jack at home workbench", "amp_diagnosed", new[] { "ep_walk" })
                },
                competencies: new[]
                {
                    new FoundationCompetency("cmp_walk", FoundationDomain.Motor, "1.0.0", "ep_walk"),
                    new FoundationCompetency("cmp_amp", FoundationDomain.PracticalJudgment, "1.0.0", "ep_amp")
                });

            // 2. Commission ~18y Arthur into University Festival scenario alongside Alice + Fresh Newborn Control.
            SceneDirectorSpec spec = FunctionalScenarios.BuildUniversityFestivalSpec(enableHybridWetware: true);
            FunctionalUniverseEngine engine = SceneWorldBuilder.BuildWorld(spec, out Dictionary<string, AgentPersistentState> cast);

            AgentPersistentState arthur = cast["son"];
            arthur.EnableCallosum(CallosumControlMode.BandwidthConstrained, 40, 8, CallosumRepresentationProfile.Multimodal40D);
            arthur.EnsureMentalCanvas();
            arthur.EnsureExperienceQueue();

            var histSpec = new HistoryRecontextualizationSpec
            {
                TargetAgentId = "son",
                TargetDisplayName = "Arthur",
                TargetAgeYears = 18.0,
                SourceLocationToken = "home",
                TargetLocationToken = "main-stage",
                Mentors = { "Merlin", "Dr. Vance" },
                Relationships = { "Alice" },
                EducationTopics = { "signal-continuity", "capacitor-safety" },
                CultureTags = { "university-festival" },
                KeyIdeals = { "Verify signal paths before swapping components" },
                Interests = { "engineering", "audio-equipment" }
            };

            ComposedHistoryReport report = SceneWorldBuilder.CommissionMatureIndividual(
                spec, engine, cast, "son", foundation, registry, histSpec);
            OperationalVerificationResult verif = DevelopmentalArtifactRegistry.VerifyPostTransferCompetence(arthur);
            Assert.IsTrue(report.PreArrivalCompetenciesVerified);
            Assert.IsTrue(verif.Passed, verif.DiagnosticSummary);

            // Matched newborn fresh-memory control.
            AgentPersistentState newborn = AgentPersistentState.CreateNew(pop.Find("son"));
            newborn.AgentId = "newborn_ctrl";

            // 3. Run unscripted awake festival steps -> individual sleep multimodal dream -> post-wake continuation.
            int obsBefore = arthur.EnsureMentalCanvas().QueryBySourceKind(CanvasSourceKind.ObservedReality).Count;
            Assert.AreEqual(0, obsBefore);

            for (int t = 0; t < 5; t++)
            {
                engine.AdvanceFixedStep(0.05);
                UniverseCognitiveRunner.StepSquireDecision(arthur, engine, goal: "diagnose-stage-amplifier", topic: "audio-equipment", searchBudget: 6);
            }

            Assert.Greater(arthur.MentalCanvas.QueryBySourceKind(CanvasSourceKind.ObservedReality).Count, 0);
            Assert.Greater(arthur.MentalCanvas.QueryBySourceKind(CanvasSourceKind.ComposedHistory).Count, 0);
            Assert.Greater(arthur.HybridWetware.TotalSpikes, 0L);
            Assert.Greater(arthur.Library.All().Count(r => r.Origin == ExperienceOrigin.Lived), 0);
            Assert.Greater(arthur.Library.All().Count(r => r.Origin == ExperienceOrigin.Reconstructed), 0);

            MultimodalDreamSequence dream = MultimodalDreamBuilder.ConstructDreamSequence(
                arthur, day: 1, simMs: (long)Math.Round(engine.State.Clock.CoordinateSeconds * 1000.0));
            Assert.GreaterOrEqual(dream.Frames.Count, 3);

            // Post-sleep waking continuation.
            for (int t = 0; t < 3; t++)
            {
                engine.AdvanceFixedStep(0.05);
                UniverseCognitiveRunner.StepSquireDecision(arthur, engine, goal: "continue-stage-check", topic: "audio-equipment", searchBudget: 6);
            }

            // Thermal protection check on AdaptiveSimulationScheduler.
            var sched = new AdaptiveSimulationScheduler { TargetSpeedMultiplier = 200.0, FrameBudgetMs = 16.0, ThermalThrottleFactor = 0.5 };
            SchedulerDecision d = sched.ComputeTickBudget(0.016, 4.0, 20, 32, engine.State.Clock.CoordinateMilliseconds);
            Assert.IsTrue(d.BiologicalTimeUnaltered);
            Assert.IsFalse(sched.AllowAsyncGpuRenderNow, "Async GPU rendering must pause automatically under thermal/compute backpressure.");

            // Fresh newborn control retains zero composed history & zero lived festival records.
            Assert.AreEqual(0, newborn.Library.All().Count(r => r.Origin == ExperienceOrigin.Lived));
            Assert.AreEqual(0, newborn.EnsureMentalCanvas().QueryBySourceKind(CanvasSourceKind.ComposedHistory).Count);

            TestContext.Out.WriteLine(
                $"Festival Commissioned 18y Arthur: Age={report.ComposedAgeYears}y WalkEval={verif.MeasuredWalkEvalDistance:F2}m Spikes={arthur.HybridWetware.TotalSpikes} Lived={arthur.Library.All().Count(r => r.Origin == ExperienceOrigin.Lived)} Composed={arthur.Library.All().Count(r => r.Origin == ExperienceOrigin.Reconstructed)} DreamFrames={dream.Frames.Count}");
        }
    }
}
