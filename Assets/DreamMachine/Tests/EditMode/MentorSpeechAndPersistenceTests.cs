using System;
using System.IO;
using NUnit.Framework;
using DreamMachine.Audio;
using DreamMachine.Sim;
using DreamMachine.Social;

namespace DreamMachine.Tests.EditMode
{
    public class MentorSpeechAndPersistenceTests
    {
        [Test]
        public void PiperRejectsAnOppositeVoiceOrMissingVoiceWithoutStartingAProcess()
        {
            string dir = Path.Combine(Path.GetTempPath(), "dreamer-identity-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string ryan = Path.Combine(dir, "en_US-ryan-medium.onnx");
                string missing = Path.Combine(dir, "en_US-ljspeech-medium.onnx");
                File.WriteAllText(ryan, "placeholder");
                File.WriteAllText(ryan + ".json", "{}");
                foreach (string female in new[] { ryan, missing })
                {
                    var backend = new PiperSpeechBackend(typeof(PiperSpeechBackend).Assembly.Location, ryan, female);
                    Assert.That(backend.IsAvailable, Is.True);
                    var result = backend.Synthesize(new SpeechRequest
                    {
                        SpeakerSeat = FamilySeats.Mother, Gender = SpeechGenderHint.Female, Text = "Hello."
                    }, dir);
                    Assert.That(result.Success, Is.False);
                    Assert.That(result.Error, Does.Contain("en_US-ljspeech-medium"));
                    Assert.That(result.CachedWavPath, Is.Empty);
                }
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void VocalIdentityRestoresIndividualAnatomyArticulationAndFatigue()
        {
            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, 37);
            Assert.That(sim.EnableHouseholdLife(), Is.True);
            sim.Conversation.Emit(0, 0f, FamilySeats.Father, FamilySeats.Mother,
                UtteranceKind.MentorToMentor, SpeechProsody.Warm, "I can put the kettle on.");
            sim.RunTicks(15);
            var merlin = sim.ReadVocalIdentity(FamilySeats.Father);
            var marie = sim.ReadVocalIdentity(FamilySeats.Mother);
            Assert.That(merlin.Tract.RestPitchHz, Is.LessThan(marie.Tract.RestPitchHz));
            Assert.That(merlin.Fatigue, Is.GreaterThan(0f));
            Assert.That(MentorVoiceAssignments.KokoroVoice(SpeechGenderHint.Male), Is.EqualTo("am_michael"));
            Assert.That(MentorVoiceAssignments.KokoroVoice(SpeechGenderHint.Female), Is.EqualTo("af_heart"));
            var restored = WorldSimulation.RestoreCheckpoint(sim.CaptureCheckpoint());
            for (int i = 0; i < FamilySeats.Count; i++)
            {
                var before = sim.ReadVocalIdentity(i);
                var after = restored.ReadVocalIdentity(i);
                Assert.That(after.Sex, Is.EqualTo(before.Sex));
                Assert.That(after.Tract.RestPitchHz, Is.EqualTo(before.Tract.RestPitchHz));
                Assert.That(after.Articulation.PitchHz, Is.EqualTo(before.Articulation.PitchHz));
                Assert.That(after.Fatigue, Is.EqualTo(before.Fatigue));
            }
        }

        [Test]
        public void OfflineMentorSpeech_SynthesizesDistinctAudibleMerlinAndMarieWavsWithCaching()
        {
            string cacheDir = Path.Combine(Path.GetTempPath(), "dreamer-speech-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var backend = new LocalOfflineTtsBackend();
                var merlinReq = new SpeechRequest
                {
                    SequenceId = 1,
                    SpeakerSeat = 0,
                    SpeakerName = "Merlin",
                    Gender = SpeechGenderHint.Male,
                    Text = "Look how steadily Arthur explores today.",
                    VoiceProfile = "merlin"
                };
                var marieReq = new SpeechRequest
                {
                    SequenceId = 2,
                    SpeakerSeat = 1,
                    SpeakerName = "Marie",
                    Gender = SpeechGenderHint.Female,
                    Text = "Look how steadily Arthur explores today.",
                    VoiceProfile = "marie"
                };

                SpeechResult merlinRes = backend.Synthesize(merlinReq, cacheDir);
                SpeechResult marieRes = backend.Synthesize(marieReq, cacheDir);

                Assert.IsTrue(merlinRes.Success, merlinRes.Error);
                Assert.IsTrue(marieRes.Success, marieRes.Error);
                Assert.GreaterOrEqual(merlinRes.SampleRate, 16000);
                Assert.GreaterOrEqual(marieRes.SampleRate, 16000);
                Assert.Greater(merlinRes.Rms, 0.015f, "Merlin WAV must have nonzero audible RMS");
                Assert.Greater(marieRes.Rms, 0.015f, "Marie WAV must have nonzero audible RMS");
                Assert.Greater(merlinRes.DurationSec, 0.4f);
                Assert.Greater(marieRes.DurationSec, 0.4f);
                Assert.AreNotEqual(merlinRes.CachedWavPath, marieRes.CachedWavPath);

                // Second call hits deterministic SHA-256 disk cache immediately.
                SpeechResult merlinCached = backend.Synthesize(merlinReq, cacheDir);
                Assert.IsTrue(merlinCached.Success);
                Assert.IsTrue(merlinCached.FromCache);
                Assert.AreEqual(merlinRes.PcmSamples.Length, merlinCached.PcmSamples.Length);
            }
            finally
            {
                try { if (Directory.Exists(cacheDir)) Directory.Delete(cacheDir, true); } catch { }
            }
        }

        [Test]
        public void WavPcmCodec_RejectsCorruptOrTruncatedWavGracefully()
        {
            Assert.IsFalse(WavPcmCodec.TryDecodeWavPcm16(new byte[12], out _, out _, out _, out _, out string err));
            Assert.IsFalse(string.IsNullOrEmpty(err));
            Assert.IsFalse(WavPcmCodec.TryDecodeWavPcm16(new byte[64], out _, out _, out _, out _, out err));
            Assert.IsFalse(string.IsNullOrEmpty(err));
        }

        [Test]
        public void SpeechBackends_ClassifyWindowsSapiHonestyAndOpenSourceAdapters()
        {
            var sapi = new LocalOfflineTtsBackend();
            Assert.AreEqual(SpeechBackendKind.TemporaryPlatformFallback, sapi.BackendKind);
            Assert.That(sapi.LicenseClassification, Does.Contain("not open source"));

            var espeakMissing = new EspeakNgSpeechBackend(Path.Combine(Path.GetTempPath(), "nonexistent-espeak-ng.exe"));
            Assert.AreEqual(SpeechBackendKind.OpenSourceLocalBinary, espeakMissing.BackendKind);
            Assert.That(espeakMissing.LicenseClassification, Does.Contain("GPL"));
            Assert.IsFalse(espeakMissing.IsAvailable);

            var piperMissing = new PiperSpeechBackend(Path.Combine(Path.GetTempPath(), "nonexistent-piper.exe"));
            Assert.AreEqual(SpeechBackendKind.OpenSourceLocalBinary, piperMissing.BackendKind);
            Assert.That(piperMissing.LicenseClassification, Does.Contain("MIT"));
            Assert.IsFalse(piperMissing.IsAvailable);

            IMentorSpeechBackend selected = MentorSpeechBackendSelector.SelectDefault();
            Assert.IsNotNull(selected);
            Assert.IsTrue(selected.IsAvailable);
        }

        [Test]
        public void MentorSpeechQueueState_BoundsQueuesWithTelemetryAndDiscardsStaleGeneration()
        {
            var telemetry = new MentorSpeechTelemetry();
            var queue = new MentorSpeechQueueState();

            for (int i = 1; i <= MentorSpeechQueueState.MaxQueuedRequests + 3; i++)
            {
                queue.EnqueueRequest(new SpeechRequest { SequenceId = i, SpeakerSeat = 0, Text = "Line " + i }, telemetry, out _);
            }
            Assert.AreEqual(MentorSpeechQueueState.MaxQueuedRequests, queue.PendingCount);
            Assert.AreEqual(3, telemetry.PendingEvicted);

            int gen1 = queue.SessionGeneration;
            for (int i = 1; i <= MentorSpeechQueueState.MaxReadyBuffers + 2; i++)
            {
                queue.CompleteWorkerResult(new SpeechResult
                {
                    Success = true,
                    SequenceId = i,
                    SessionGeneration = gen1,
                    SpeakerSeat = 1,
                    SampleRate = 22050,
                    PcmSamples = new float[10]
                }, telemetry);
            }
            Assert.AreEqual(MentorSpeechQueueState.MaxReadyBuffers, queue.ReadyCount);
            Assert.AreEqual(2, telemetry.ReadyDropped);

            int gen2 = queue.InvalidateGenerationAndClear();
            Assert.Greater(gen2, gen1);
            Assert.AreEqual(0, queue.PendingCount);
            Assert.AreEqual(0, queue.ReadyCount);

            // Stale worker completion from prior generation must be discarded cleanly.
            queue.CompleteWorkerResult(new SpeechResult
            {
                Success = true,
                SequenceId = 99,
                SessionGeneration = gen1,
                SpeakerSeat = 0,
                SampleRate = 22050,
                PcmSamples = new float[10]
            }, telemetry);
            Assert.AreEqual(1, telemetry.StaleDiscarded);
            Assert.IsFalse(queue.TryDequeueReady(out _, telemetry));
        }

        [Test]
        public void MultiObserverResidency_EnforcesHysteresisAndObserverIndependence()
        {
            var reg = new WorldLocationRegistry();
            var cfg = new ResidencyBandConfig();
            var actorsAtHome = new[] { new ResidencyPoint(0f, 0.8f) };
            var spectatorNearPark = new[] { new ResidencyPoint(0f, -58f) };

            var homeState = MultiObserverResidencyEvaluator.EvaluateSector(reg.Find("home"), actorsAtHome, spectatorNearPark, "store", cfg, false);
            var parkState = MultiObserverResidencyEvaluator.EvaluateSector(reg.Find("park"), actorsAtHome, spectatorNearPark, "store", cfg, false);
            var beachState = MultiObserverResidencyEvaluator.EvaluateSector(reg.Find("beach"), actorsAtHome, actorsAtHome, "store", cfg, false);
            var storeState = MultiObserverResidencyEvaluator.EvaluateSector(reg.Find("store"), actorsAtHome, actorsAtHome, "store", cfg, false);

            Assert.IsTrue(homeState.GraphicalVisual);
            Assert.IsTrue(homeState.PhysicalInteraction);
            Assert.IsTrue(homeState.AudioSensory);
            Assert.IsTrue(homeState.PersistentLogical);

            // Spectator at park lights up GraphicalVisual only; learners at home gain NO physical/audio access to park.
            Assert.IsTrue(parkState.GraphicalVisual);
            Assert.IsFalse(parkState.PhysicalInteraction);
            Assert.IsFalse(parkState.AudioSensory);
            Assert.IsTrue(parkState.PersistentLogical);

            // Distant beach (~72m from home) culls graphically while retaining persistent logical state.
            Assert.IsFalse(beachState.GraphicalVisual);
            Assert.IsTrue(beachState.PersistentLogical);

            // Predicted outing destination marks PredictedPrefetch active.
            Assert.IsTrue(storeState.PredictedPrefetch);

            // Hysteresis: 60m stays visible if previously visible (Exit=64), culls beyond 64, stays culled at 60 until <55.
            Assert.IsTrue(MultiObserverResidencyEvaluator.EvaluateGraphicalVisibility(60f * 60f, wasVisible: true, cfg.GraphicalEnterRadius, cfg.GraphicalExitRadius));
            Assert.IsFalse(MultiObserverResidencyEvaluator.EvaluateGraphicalVisibility(65f * 65f, wasVisible: true, cfg.GraphicalEnterRadius, cfg.GraphicalExitRadius));
            Assert.IsFalse(MultiObserverResidencyEvaluator.EvaluateGraphicalVisibility(60f * 60f, wasVisible: false, cfg.GraphicalEnterRadius, cfg.GraphicalExitRadius));
            Assert.IsTrue(MultiObserverResidencyEvaluator.EvaluateGraphicalVisibility(54f * 54f, wasVisible: false, cfg.GraphicalEnterRadius, cfg.GraphicalExitRadius));
        }

        [Test]
        public void WorldCheckpointCodec_WritesFullSha256AtomicallyRecoversBackupAndRejectsBadGeneration()
        {
            string dir = Path.Combine(Path.GetTempPath(), "dreamer-ckpt-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string primary = Path.Combine(dir, "outing_world_state.json");

                var gen1 = new WorldCheckpointPayload
                {
                    CheckpointGeneration = 1,
                    SimTick = 120,
                    SimDay = 0,
                    DestinationId = "town_center",
                    OutingPhase = 1,
                    KernelEmbodied = true,
                    SpeechSequence = 4,
                    SpeechGeneration = 1
                };
                gen1.Actors.Add(new WorldCheckpointActorRow { Seat = 0, X = 0.2f, Y = 0f, Z = -12f, Yaw = 180f });
                gen1.Residents.Add(new WorldCheckpointResidentRow { Id = "grocer_clara", LocationId = "store", X = 15.8f, Z = -25.1f, SocialEncounters = 2 });
                WorldCheckpointCodec.AtomicWriteWithBackup(primary, WorldCheckpointCodec.SerializeEnvelope(gen1));

                var gen2 = new WorldCheckpointPayload
                {
                    CheckpointGeneration = 2,
                    SimTick = 240,
                    SimDay = 1,
                    DestinationId = "store",
                    OutingPhase = 2,
                    KernelEmbodied = true,
                    SpeechSequence = 9,
                    SpeechGeneration = 2
                };
                gen2.Actors.Add(new WorldCheckpointActorRow { Seat = 0, X = 14.5f, Y = 0f, Z = -24f, Yaw = 90f });
                gen2.Residents.Add(new WorldCheckpointResidentRow { Id = "grocer_clara", LocationId = "store", X = 15.8f, Z = -25.1f, SocialEncounters = 5 });
                WorldCheckpointCodec.AtomicWriteWithBackup(primary, WorldCheckpointCodec.SerializeEnvelope(gen2));

                // Interrupted .tmp artifact left on disk must not invalidate committed primary.
                File.WriteAllText(primary + ".tmp", "{truncated-crash");
                string primaryJson = File.ReadAllText(primary);
                Assert.That(primaryJson, Does.Contain("\"checksum\":\"").And.Match(".*\"checksum\":\"[0-9a-f]{64}\".*"));

                Assert.IsTrue(WorldCheckpointCodec.TryLoadWithBackupFallback(primary, expectedMinGeneration: 2, out var loadedGen2, out bool usedBak1, out _));
                Assert.IsFalse(usedBak1);
                Assert.AreEqual(2, loadedGen2.CheckpointGeneration);
                Assert.AreEqual("store", loadedGen2.DestinationId);
                Assert.AreEqual(9, loadedGen2.SpeechSequence);

                // Corrupt primary -> must fail checksum validation and cleanly recover verified Gen 1 .bak.
                File.WriteAllText(primary, "{\"schemaVersion\":2,\"checkpointGeneration\":2,\"checksum\":\"deadbeef\",\"payload\":{}}");
                Assert.IsTrue(WorldCheckpointCodec.TryLoadWithBackupFallback(primary, expectedMinGeneration: 1, out var recoveredGen1, out bool usedBak2, out string recoverNote));
                Assert.IsTrue(usedBak2);
                Assert.That(recoverNote, Does.Contain(".bak"));
                Assert.AreEqual(1, recoveredGen1.CheckpointGeneration);
                Assert.AreEqual("town_center", recoveredGen1.DestinationId);

                // Mismatched generation requirement must reject cleanly with null payload.
                Assert.IsFalse(WorldCheckpointCodec.TryLoadWithBackupFallback(primary, expectedMinGeneration: 99, out var rejected, out _, out string genErr));
                Assert.IsNull(rejected);
                Assert.That(genErr, Does.Contain("generation").IgnoreCase.Or.Contain("Checksum").IgnoreCase);
            }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
        }

        [Test]
        public void AdaptiveSimulationScheduler_ResourceGovernorDefersGpuUnderPressureWithoutAlteringBiologicalTime()
        {
            var scheduler = new AdaptiveSimulationScheduler();
            scheduler.EvaluateResourceGovernor(managedBytes: 1180L * 1024L * 1024L, softManagedLimitBytes: 1200L * 1024L * 1024L, gpuTempCelsius: 84f);

            Assert.Greater(scheduler.ThermalPressure, 0.70);
            Assert.Greater(scheduler.MemoryPressure, 0.90);
            Assert.Less(scheduler.ThermalThrottleFactor, 1.0);
            Assert.IsFalse(scheduler.AllowAsyncGpuRenderNow);

            scheduler.TargetSpeedMultiplier = 100.0;
            SchedulerDecision decision = scheduler.ComputeTickBudget(deltaRealSeconds: 0.05, lastMeasuredWallMsPerTick: 0.5, activeQueueDepth: 20, queueCapacity: 32, authoritativeSimTimeMs: 5000);
            Assert.IsTrue(decision.BiologicalTimeUnaltered);
            Assert.AreEqual(0.05, AdaptiveSimulationScheduler.FixedTickSeconds, 1e-9);
        }

        [Test]
        public void CognitiveFidelity_ReferenceVsParallelAndObserverIndependenceMatchIdentically()
        {
            var pop = PopulationConfig.CreateDefault();
            var refSim = WorldSimulation.Create(pop, QualityPreset.Laptop, 7);
            var optSim = WorldSimulation.Create(pop, QualityPreset.Laptop, 7);

            refSim.Scheduler.ExecutionMode = CognitiveExecutionMode.SingleThreadedReference;
            optSim.Scheduler.ExecutionMode = CognitiveExecutionMode.BoundedParallel;
            optSim.Scheduler.MaxWorkers = 4;

            for (int t = 0; t < 400; t++)
            {
                refSim.Tick();
                optSim.Tick();
            }
            refSim.ConsolidateNightLearning();
            optSim.ConsolidateNightLearning();

            Assert.AreEqual(refSim.StateHash(), optSim.StateHash(), "Reference and bounded-parallel sims must remain hash-identical");
            for (int i = 0; i < refSim.Children.Count; i++)
            {
                var rChild = refSim.Children[i];
                var oChild = optSim.Children[i];
                Assert.AreEqual(rChild.State.HybridWetware?.TotalSpikes ?? 0, oChild.State.HybridWetware?.TotalSpikes ?? 0);
                Assert.AreEqual(rChild.State.Callosum?.TotalPacketsCompleted ?? 0, oChild.State.Callosum?.TotalPacketsCompleted ?? 0);
                Assert.AreEqual(rChild.State.Library.Count, oChild.State.Library.Count);
                Assert.AreEqual(rChild.State.Emotions.Curiosity, oChild.State.Emotions.Curiosity, 1e-6f);
                Assert.AreEqual(rChild.State.Physiology.Hunger, oChild.State.Physiology.Hunger, 1e-6f);
                Assert.AreEqual(rChild.State.Lexicon.VocabularyCount, oChild.State.Lexicon.VocabularyCount);
                Assert.AreEqual(rChild.State.Walker.BestDistance, oChild.State.Walker.BestDistance, 1e-6f);
                Assert.AreEqual(rChild.State.Dreams.Episodes.Count, oChild.State.Dreams.Episodes.Count);
            }

            // Observer independence: varying spectator camera coordinates must never change learner physical or audio residency.
            var reg = new WorldLocationRegistry();
            var cfg = new ResidencyBandConfig();
            var actors = new[] { new ResidencyPoint(0f, 0.8f), new ResidencyPoint(16f, -24f) };
            var specA = new[] { new ResidencyPoint(0f, 0f) };
            var specB = new[] { new ResidencyPoint(0f, -58f) };
            var specC = new[] { new ResidencyPoint(-16f, -40f) };

            for (int i = 0; i < reg.All.Count; i++)
            {
                var loc = reg.All[i];
                var sA = MultiObserverResidencyEvaluator.EvaluateSector(loc, actors, specA, "", cfg, false);
                var sB = MultiObserverResidencyEvaluator.EvaluateSector(loc, actors, specB, "", cfg, false);
                var sC = MultiObserverResidencyEvaluator.EvaluateSector(loc, actors, specC, "", cfg, false);
                Assert.AreEqual(sA.PhysicalInteraction, sB.PhysicalInteraction, loc.Id);
                Assert.AreEqual(sA.PhysicalInteraction, sC.PhysicalInteraction, loc.Id);
                Assert.AreEqual(sA.AudioSensory, sB.AudioSensory, loc.Id);
                Assert.AreEqual(sA.AudioSensory, sC.AudioSensory, loc.Id);
                Assert.AreEqual(sA.PersistentLogical, sB.PersistentLogical, loc.Id);
            }
        }
    }
}
