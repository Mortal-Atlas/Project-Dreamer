using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DreamMachine.Audio;
using DreamMachine.Development;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Universe;
using DreamMachine.Util;
using DreamMachine.Vision;
using DreamMachine.Wetware;
using NUnit.Framework;

namespace DreamMachine.Tests.EditMode
{
    public sealed class DeepCognitiveCallosumAndParallelTests
    {
        [Test]
        public void Callosum_EnforcesCausalLatencyHorizon_ProgressiveChunks_AndLearnsReconstruction()
        {
            var cfg = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
            var agent = AgentPersistentState.CreateNew(cfg.Find("son"));
            agent.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
            var bridge = agent.HybridWetware;
            var callosum = new ArtificialCorpusCallosum(
                birthSeed: 707,
                mode: CallosumControlMode.BandwidthConstrained,
                latencyMs: 80,
                bandwidthFloatsPerStep: 4);

            float[] vec = CallosumVector.FromMultimodal(
                0.8f, 0.2f, -0.3f, 0.6f,
                0.5f, 0.7f, 0.1f, -0.4f,
                0.3f, -0.2f, 0.9f, 0.4f,
                0.6f, 0.5f, -0.1f, 0.8f).Values;

            callosum.TransmitSiliconState(vec, currentSimMs: 100);
            Assert.AreEqual(1, callosum.InFlightCount);
            CallosumPacket pkt = callosum.InFlightPackets[0];

            // Causal horizon check: packet issued at 100ms with 80ms latency MUST NOT be readable at 100ms or 150ms.
            Assert.IsFalse(callosum.TryReadPacketAt(pkt, 100, out _));
            Assert.IsFalse(callosum.TryReadPacketAt(pkt, 150, out _));
            Assert.AreEqual(2, callosum.BlockedPrematureAccessCount);
            callosum.AdvanceDelivery(150);
            Assert.AreEqual(0f, callosum.LastSiliconCompleteness, 1e-6f);

            // At 180ms: causal horizon reached, progressive time-based credits deliver 4 dims per 50ms sim step.
            callosum.AdvanceDelivery(180);
            Assert.AreEqual(0.25f, callosum.LastSiliconCompleteness, 1e-5f);
            // Calling again at identical timestamp 180ms MUST accrue zero extra credit or delivery.
            callosum.AdvanceDelivery(180);
            Assert.AreEqual(0.25f, callosum.LastSiliconCompleteness, 1e-5f);
            callosum.AdvanceDelivery(230);
            Assert.AreEqual(0.50f, callosum.LastSiliconCompleteness, 1e-5f);
            callosum.AdvanceDelivery(280);
            Assert.AreEqual(0.75f, callosum.LastSiliconCompleteness, 1e-5f);
            callosum.AdvanceDelivery(330);
            Assert.AreEqual(1.00f, callosum.LastSiliconCompleteness, 1e-5f);
            Assert.AreEqual(0, callosum.InFlightCount);

            // Train reciprocal exchange and verify MSE measurably drops.
            for (int step = 0; step < 30; step++)
            {
                long simMs = 400L + step * 250L;
                callosum.StepBidirectional(bridge, simMs, vec, 0.05);
                callosum.AdvanceDelivery(simMs + 100L);
                callosum.AdvanceDelivery(simMs + 150L);
                callosum.AdvanceDelivery(simMs + 200L);
                callosum.TrainStep(vec, learningRate: 0.12f);
            }
            Assert.Less(callosum.CurrentReconstructionMse, callosum.InitialReconstructionMse);

            // AgentPersistentState JSON serialization preserves callosum cleanly.
            agent.EnableCallosum(CallosumControlMode.BandwidthConstrained, 80, 4);
            agent.Callosum.StepBidirectional(bridge, 500, vec, 0.05);
            string json = agent.ToJson();
            var restored = AgentPersistentState.FromJson(json, beginNewSession: false);
            Assert.IsNotNull(restored.Callosum);
            Assert.AreEqual(CallosumControlMode.BandwidthConstrained, restored.Callosum.Mode);
            Assert.AreEqual(80, restored.Callosum.LatencyMs);
            Assert.AreEqual(agent.Callosum.TotalPacketsSent, restored.Callosum.TotalPacketsSent);
        }

        [Test]
        public void ParallelCognitiveExecutor_MatchesSingleThreadedReferenceBitForBit_AcrossModes()
        {
            WorldSimulation CreateConfiguredWorld(CognitiveExecutionMode mode)
            {
                var pop = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
                var sim = WorldSimulation.Create(pop, QualityPreset.Laptop, 2026);
                sim.EnableHouseholdLife();
                sim.ParallelExecutor.Mode = mode;
                sim.ParallelExecutor.MaxWorkers = 2;

                foreach (SimChild child in sim.Children)
                {
                    child.State.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
                    child.State.EnableCallosum(CallosumControlMode.BandwidthConstrained, latencyMs: 40, bandwidthFloatsPerStep: 4);
                }

                sim.Conversation.Emit(
                    tick: 2,
                    simSeconds: sim.SimSeconds,
                    speakerSeat: FamilySeats.Father,
                    listenerSeat: FamilySeats.Son,
                    kind: UtteranceKind.MentorToLearner,
                    prosody: SpeechProsody.Warm,
                    text: "Look carefully at the wooden puzzle beside the table.",
                    loudness: 0.72f);
                return sim;
            }

            WorldSimulation seq = CreateConfiguredWorld(CognitiveExecutionMode.SingleThreadedReference);
            WorldSimulation par = CreateConfiguredWorld(CognitiveExecutionMode.BoundedParallel);

            seq.RunTicks(100);
            par.RunTicks(100);

            Assert.AreEqual(seq.TickCount, par.TickCount);
            Assert.AreEqual(seq.StateHash(), par.StateHash(), "Parallel execution must remain bit-for-bit identical to SingleThreadedReference.");

            for (int i = 0; i < seq.Children.Count; i++)
            {
                SimChild s = seq.Children[i];
                SimChild p = par.Children[i];
                Assert.AreEqual(s.State.HybridWetware.TotalSpikes, p.State.HybridWetware.TotalSpikes);
                Assert.AreEqual(s.State.HybridWetware.ElapsedMilliseconds, p.State.HybridWetware.ElapsedMilliseconds);
                Assert.AreEqual(s.State.Callosum.CurrentReconstructionMse, p.State.Callosum.CurrentReconstructionMse, 1e-6f);
                CollectionAssert.AreEqual(
                    s.State.Callosum.ReadActiveWetwareToSiliconCopy(),
                    p.State.Callosum.ReadActiveWetwareToSiliconCopy());
            }

            CognitiveExecutionTelemetry telemetry = par.ParallelExecutor.LastTelemetry;
            Assert.AreEqual(CognitiveExecutionMode.BoundedParallel, telemetry.Mode);
            CollectionAssert.AreEqual(new[] { "daughter", "son" }, telemetry.CommitOrder);
            Assert.Greater(telemetry.ThroughputPerSec, 0.0);
        }

        [Test]
        public void RuntimeConvergenceAudit_FixesVerifiedEndToEnd_AndCheckpoints()
        {
            var pop = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
            var sim = WorldSimulation.Create(pop, QualityPreset.Laptop, 303);
            sim.EnableHouseholdLife();
            SimChild son = sim.Find("son");
            SimChild daughter = sim.Find("daughter");

            son.State.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
            son.State.EnableCallosum(CallosumControlMode.BandwidthConstrained, 40, 4);

            // Attach music source and emit speech utterance with synthetic phoneme signature.
            IReadOnlyList<MusicalScore> scores = ClassicalRepertoire.BuildExtendedPolyphonicCatalog();
            sim.MusicEnvironment.Sources.Add(new MusicalSoundSource
            {
                SourceId = "radio",
                Position = new System.Numerics.Vector3(0.5f, 1.0f, 0.5f),
                ActiveScore = scores[0],
                BaseLoudness = 0.85f,
                Active = true
            });
            sim.Conversation.Emit(
                tick: 2,
                simSeconds: sim.SimSeconds,
                speakerSeat: FamilySeats.Mother,
                listenerSeat: FamilySeats.Son,
                kind: UtteranceKind.MentorToLearner,
                prosody: SpeechProsody.Warm,
                text: "Listening to piano together.",
                loudness: 0.74f);

            // Individualized sleep: only son goes to sleep; daughter stays awake!
            sim.SetIndividualSleeping("son", true);
            sim.RunTicks(40);

            // 1. No duplicate wetware stepping: with Callosum LatencyMs=40, tick 0 skips while subsequent 39 ticks advance 1x (<= 2000ms).
            Assert.LessOrEqual(son.State.HybridWetware.ElapsedMilliseconds, 2000L, "HybridWetware must not double-step.");
            Assert.Greater(son.State.HybridWetware.ElapsedMilliseconds, 1800L);

            // 2. Acoustic key contains NO PhonemeSignature bit leak ('utt:f0_*', never 'utt:sig_*').
            PersonalLinguisticAtlas dAtlas = daughter.State.EnsureLinguisticAtlas();
            Assert.IsTrue(dAtlas.Nodes.Values.Any(n => n.Id.StartsWith("utt:f0_", StringComparison.Ordinal)));
            Assert.IsFalse(dAtlas.Nodes.Values.Any(n => n.Id.StartsWith("utt:sig_", StringComparison.Ordinal)));

            // 3. Individualized sleep allowed daughter to hear music while son stayed asleep (0 music perception).
            Assert.IsTrue(sim.MusicPerception.ContainsKey("daughter"));
            Assert.Greater(sim.MusicPerception["daughter"].MotifRecognitionCount.Values.Sum(), 0);
            Assert.IsFalse(sim.MusicPerception.ContainsKey("son"));

            // 4. Passive hearing did NOT auto-publish to CultureArchive; explicit voluntary action DOES.
            Assert.AreEqual(0, sim.CultureArchive.Artifacts.Count);
            sim.RecordVoluntaryCulturalAction("daughter", "bach_wtc1_c", CulturalDomain.Music, "Voluntary humming along");
            Assert.AreEqual(1, sim.CultureArchive.Artifacts.Count);

            // 5. Backward-compatible S612 checkpoint preserves sleep flags & CultureArchive.
            byte[] checkpoint = sim.CaptureCheckpoint();
            WorldSimulation restored = WorldSimulation.RestoreCheckpoint(checkpoint);
            Assert.IsTrue(restored.IsIndividualSleeping("son"));
            Assert.IsFalse(restored.IsIndividualSleeping("daughter"));
            Assert.AreEqual(1, restored.CultureArchive.Artifacts.Count);
        }

        [Test]
        public void DreamMediaVerifier_ValidatesDecodablePng_RejectsCorruptCrc_AndProbesComfyUiHonestly()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "dream_png_test_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tempDir);
                string epDir = Path.Combine(tempDir, "ep_png");
                Directory.CreateDirectory(epDir);
                string pngPath = Path.Combine(epDir, "dream_frame.png");

                const int w = 16;
                const int h = 12;
                byte[] pixels = new byte[w * h * 4];
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int p = (y * w + x) * 4;
                        pixels[p + 0] = (byte)(x * 16);
                        pixels[p + 1] = (byte)(y * 20);
                        pixels[p + 2] = 180;
                        pixels[p + 3] = 255;
                    }
                }

                string sha = DreamMediaVerifier.WriteValidRgbaPng(pngPath, w, h, pixels);
                byte[] fileBytes = File.ReadAllBytes(pngPath);
                Assert.IsTrue(DreamMediaVerifier.TryDecodeAndValidatePng(fileBytes, out int decW, out int decH, out byte[] decPixels, out string err), err);
                Assert.AreEqual(w, decW);
                Assert.AreEqual(h, decH);
                CollectionAssert.AreEqual(pixels, decPixels);

                // Corrupt one byte inside IDAT and verify strict CRC check rejects it.
                byte[] corrupt = (byte[])fileBytes.Clone();
                corrupt[corrupt.Length - 20] ^= 0xFF;
                Assert.IsFalse(DreamMediaVerifier.TryDecodeAndValidatePng(corrupt, out _, out _, out _, out string badErr));
                Assert.IsTrue(badErr.Contains("CRC", StringComparison.OrdinalIgnoreCase));

                // Attach valid PNG through WorldSimulation dream spool intake.
                var pop = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);
                var sim = WorldSimulation.Create(pop, QualityPreset.Laptop, 404);
                SimChild son = sim.Find("son");
                son.State.Observations.Add(new VisualObservation { ObjectId = "blue_block", Category = "toy", Color = "blue", Shape = "cube", Day = 1, Trial = 1 });
                DreamEpisodeRecord ep = son.State.EnsureDreams().RecordSleepDreamEpisode(
                    son.State, 1, 100, 150, 0.7f, new[] { "explore_block" }, new[] { "f0_150" }, queueExternalRender: true);

                string manifestJson = "{\"episodeId\":\"" + ep.EpisodeId +
                    "\",\"ownerAgentId\":\"son\",\"inputSha256\":\"" + ep.InputChecksumSha256 +
                    "\",\"outputSha256\":\"" + sha +
                    "\",\"mediaPath\":\"dream_frame.png\",\"mediaKind\":\"image\",\"backendName\":\"ProceduralPng\",\"modelVersion\":\"v1\",\"seed\":\"404\"}";
                File.WriteAllText(Path.Combine(epDir, "completed.json"), manifestJson, Encoding.UTF8);

                sim.ScanDreamSpoolDirectory(tempDir, out int attached, out int rejected);
                Assert.AreEqual(1, attached);
                Assert.AreEqual(0, rejected);
                Assert.AreEqual(2, son.State.Dreams.Episodes[0].Media.Count);
                Assert.IsTrue(son.State.Dreams.Episodes[0].Media.Any(m => m.ContentSha256 == sha && m.MediaKind == "image"));

                // ComfyUI probe returns honest offline status without blocking or crashing.
                ComfyUiProbeResult probe = DreamMediaVerifier.ProbeLocalComfyUiStatus("http://127.0.0.1:8188", timeoutMs: 120);
                Assert.IsFalse(string.IsNullOrEmpty(probe.DiagnosticMessage));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
            }
        }

        [Test]
        public void UnfamiliarObjectSixConditionExperiment_ProducesHonestScientificTelemetry()
        {
            var modes = new[]
            {
                CallosumControlMode.SiliconOnly,
                CallosumControlMode.ScalarBridge,
                CallosumControlMode.Frozen,
                CallosumControlMode.Disconnected,
                CallosumControlMode.Instantaneous,
                CallosumControlMode.BandwidthConstrained
            };

            float[] unfamiliarTarget = CallosumVector.FromMultimodal(
                0.92f, 0.15f, -0.45f, 0.70f,
                0.40f, 0.85f, 0.25f, -0.30f,
                0.55f, -0.10f, 0.65f, 0.35f,
                0.75f, 0.60f, -0.25f, 0.90f).Values;

            double fullPlasticMse = 0;
            double scalarMse = 0;
            var pop = PopulationConfig.CreateExpandedSociety(extraMentorSquirePairs: 0);

            foreach (CallosumControlMode mode in modes)
            {
                var agent = AgentPersistentState.CreateNew(pop.Find("son"));
                WetwareBridgeMode wetMode = mode == CallosumControlMode.Frozen
                    ? WetwareBridgeMode.FrozenWetware
                    : WetwareBridgeMode.ReciprocalPlastic;
                ReciprocalWetwareBridge bridge = agent.EnableHybridWetware(wetMode, 128);
                var callosum = new ArtificialCorpusCallosum(
                    birthSeed: 909, mode: mode,
                    latencyMs: mode == CallosumControlMode.Instantaneous ? 0 : 40,
                    bandwidthFloatsPerStep: 4);

                for (int step = 0; step < 36; step++)
                {
                    long ms = (step + 1) * 50L;
                    callosum.StepBidirectional(bridge, ms, unfamiliarTarget, 0.05);
                    callosum.TrainStep(unfamiliarTarget, 0.12f);
                }

                float[] view = callosum.ReadActiveWetwareToSiliconCopy();
                int activeDims = 0;
                for (int d = 0; d < callosum.Dim; d++)
                {
                    if (Math.Abs(view[d]) > 1e-5f) activeDims++;
                }

                TestContext.Out.WriteLine(
                    $"Mode={mode} | Sent={callosum.TotalPacketsSent} | Completed={callosum.TotalPacketsCompleted} | ActiveDims={activeDims} | ReconMSE={callosum.CurrentReconstructionMse:F4} | Spikes={bridge.TotalSpikes}");

                if (mode == CallosumControlMode.SiliconOnly || mode == CallosumControlMode.Disconnected)
                    Assert.AreEqual(0, activeDims);
                else if (mode == CallosumControlMode.ScalarBridge)
                {
                    Assert.LessOrEqual(activeDims, 1);
                    scalarMse = callosum.CurrentReconstructionMse;
                }
                else if (mode == CallosumControlMode.BandwidthConstrained)
                {
                    Assert.Greater(activeDims, 1);
                    fullPlasticMse = callosum.CurrentReconstructionMse;
                }
            }

            Assert.Less(fullPlasticMse, scalarMse, "Bandwidth-constrained full 16D callosum should reconstruct richer state cleanly compared to collapsed 1D ScalarBridge.");
        }
    }
}
