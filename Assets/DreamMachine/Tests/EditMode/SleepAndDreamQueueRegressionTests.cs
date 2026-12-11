using System;
using System.IO;
using DreamMachine.Development;
using DreamMachine.Interfaces;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Vision;
using NUnit.Framework;

namespace DreamMachine.Tests.EditMode
{
    public sealed class SleepAndDreamQueueRegressionTests
    {
        static WorldSimulation CreateEnabledHomeSim()
        {
            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, 7);
            sim.EnableHouseholdLife();
            return sim;
        }

        [Test]
        public void NightfallDuringOuting_MentorsSeekRestInsteadOfSleepingWhileCarriedInfantsCanSleepInArms()
        {
            var sim = CreateEnabledHomeSim();
            var home = sim.Home;

            // Advance into nightfall while outing is active and mentors are carrying Squires in town.
            for (int t = 0; t < 760; t++)
            {
                home.SetEmbodiedOutingContext(
                    familyOutingActive: true,
                    mentor0Carrying: true,
                    mentor1Carrying: true,
                    child0BeingCarried: true,
                    child1BeingCarried: true,
                    mentor0AtBed: false,
                    mentor1AtBed: false,
                    child0InBed: false,
                    child1InBed: false);
                sim.Tick();
            }

            Assert.IsTrue(sim.IsNight);
            var m0 = home.ReadPerson(0);
            var m1 = home.ReadPerson(1);
            var c0 = home.ReadPerson(2);
            var c1 = home.ReadPerson(3);

            // Mentors carrying infants away from home NEVER enter Sleep upright; they seek rest / return home.
            Assert.AreNotEqual(HomeActivity.Sleep, m0.Activity);
            Assert.AreNotEqual(HomeActivity.Sleep, m1.Activity);
            Assert.AreEqual(SleepStage.SeekingRest, m0.SleepStage);
            Assert.AreEqual(SleepStage.SeekingRest, m1.SleepStage);

            // Carried infants can safely sleep in caregiver arms during return.
            Assert.IsTrue(c0.SleepingWhileCarried);
            Assert.IsTrue(c1.SleepingWhileCarried);
            Assert.AreEqual(SleepStage.Sleeping, c0.SleepStage);

            // Once safely home, unloaded, and physically at bed -> mentors prepare and lie down in Sleep posture.
            for (int t = 0; t < 80; t++)
            {
                home.SetEmbodiedOutingContext(
                    familyOutingActive: false,
                    mentor0Carrying: false,
                    mentor1Carrying: false,
                    child0BeingCarried: false,
                    child1BeingCarried: false,
                    mentor0AtBed: true,
                    mentor1AtBed: true,
                    child0InBed: true,
                    child1InBed: true);
                sim.Tick();
            }

            Assert.AreEqual(HomeActivity.Sleep, home.ReadPerson(0).Activity);
            Assert.AreEqual(SleepStage.Sleeping, home.ReadPerson(0).SleepStage);
            Assert.AreEqual(SleepStage.Sleeping, home.ReadPerson(1).SleepStage);

            // Advancing through dawn wakes household cleanly.
            for (int t = 0; t < 260; t++)
            {
                home.SetEmbodiedOutingContext(false, false, false, false, false, true, true, true, true);
                sim.Tick();
            }
            Assert.IsFalse(sim.IsNight);
            Assert.IsTrue(home.ReadPerson(0).SleepStage == SleepStage.Awake || home.ReadPerson(0).SleepStage == SleepStage.Waking);
        }

        [Test]
        public void SleepStages_RequirePhysicalBedArrivalAndHonorIndependentChronotypesAndCaregiverInterrupt()
        {
            var sim = CreateEnabledHomeSim();
            var home = sim.Home;

            // 1. Daytime fatigue triggers SeekingRest / PreparingToSleep without forcing Sleeping away from bed.
            home.SetSleepPressureForTest(0, 0.92f);
            home.SetSleepPressureForTest(1, 0.20f);
            home.SetEmbodiedOutingContext(false, false, false, false, false, mentor0AtBed: false, mentor1AtBed: false, child0InBed: false, child1InBed: false);
            for (int t = 0; t < 30; t++)
            {
                home.SetEmbodiedOutingContext(false, false, false, false, false, false, false, false, false);
                sim.Tick();
            }
            Assert.AreEqual(SleepStage.PreparingToSleep, home.ReadPerson(0).SleepStage, "Exhausted mentor walking to bed cannot be Sleeping yet");
            Assert.AreEqual(SleepStage.Awake, home.ReadPerson(1).SleepStage, "Unfatigued partner stays Awake independently");

            // 2. Arriving at physical bed completes PreparingToSleep -> Sleeping.
            for (int t = 0; t < 30; t++)
            {
                home.SetEmbodiedOutingContext(false, false, false, false, false, mentor0AtBed: true, mentor1AtBed: false, child0InBed: false, child1InBed: false);
                sim.Tick();
            }
            Assert.AreEqual(SleepStage.Sleeping, home.ReadPerson(0).SleepStage);

            // 3. Caregiver interrupt wakes sleeping mentor to tend infant cleanly.
            home.NotifyCaregiverInterrupt(0);
            Assert.AreEqual(SleepStage.Waking, home.ReadPerson(0).SleepStage);
        }

        [Test]
        public void DreamRenderQueue_IsStrictlyIdempotentOfflineDeferredPersistentAndObserverIndependent()
        {
            var state = AgentPersistentState.CreateNew(new PersonSpec { Id = "daughter", DisplayName = "Alice", BirthSeed = 11 });
            state.Library.AppendExperience("lived:day1", "saw the block near the ball", "block;ball", 0.7f, 4, "firsthand");
            var kf = state.EnsureVisualKeyframes();
            var img1 = new byte[160 * 90 * 4];
            var img2 = new byte[160 * 90 * 4];
            for (int i = 0; i < img1.Length; i += 4)
            {
                img1[i] = 200; img1[i + 1] = 40; img1[i + 2] = 40; img1[i + 3] = 255;
                img2[i] = 40; img2[i + 1] = 60; img2[i + 2] = 210; img2[i + 3] = 255;
            }
            kf.TryRetainKeyframe(img1, 160, 90, 1000L, 1, VisualQualityProfile.Standard, 0.85f, 0.6f, 0.5f, "lived:day1", out _);
            kf.TryRetainKeyframe(img2, 160, 90, 2000L, 1, VisualQualityProfile.Standard, 0.85f, 0.6f, 0.5f, "lived:day1", out _);

            // Generate 10 distinct cognitive dream episodes (cognitive dreaming remains preserved even with backend offline).
            for (int e = 0; e < 10; e++)
                state.EnsureDreams().RecordSleepDreamEpisode(state, 1, 100 + e, 120 + e, 0.6f, new[] { "block" }, new[] { "calm" }, false);
            Assert.AreEqual(10, state.Dreams.Episodes.Count);

            var queue = new DreamRenderQueue { BackendReachable = false };
            IndividualMindView mind = AgentInterfaceReader.Read(state, 5000L);

            // Simulate 50 rapid Research Hub / update ticks with backend offline:
            // - Must create exactly 10 unique jobs in Deferred state (0 dropped, 0 active HTTP retries spun).
            int httpCalls = 0;
            var countedTransport = new CountingTransport(() => httpCalls++);
            for (int cycle = 0; cycle < 50; cycle++)
            {
                queue.Collect(state, mind, Path.GetTempPath(), false);
                queue.AdvanceSync(countedTransport, "http://127.0.0.1:8197", Path.GetTempPath(), 1000L + cycle * 500L, state.Dreams);
            }
            Assert.AreEqual(10, queue.Jobs.Count);
            Assert.AreEqual(10, queue.DeferredCount);
            Assert.AreEqual(0, queue.ActiveDepth);
            Assert.AreEqual(0, httpCalls, "Must never spin HTTP requests when backend is offline");
            Assert.AreEqual(10 * 49, queue.DuplicateSubmissionsPrevented);

            // Persist & reload manifest across save/restore -> still 10 unique jobs, 0 duplicates after reload.
            string dir = Path.Combine(Path.GetTempPath(), "dreamer-q-manifest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string manifest = Path.Combine(dir, "render_queue_manifest.json");
                queue.SaveManifest(manifest);

                var restored = new DreamRenderQueue { BackendReachable = false };
                Assert.IsTrue(restored.LoadManifest(manifest));
                Assert.AreEqual(10, restored.Jobs.Count);
                restored.Collect(state, mind, dir, false);
                Assert.AreEqual(10, restored.Jobs.Count);

                // Bring backend online: promotes up to MaxDepth (4) Queued, keeps remaining 6 Deferred.
                restored.PromoteDeferredIfCapacity(true, 9999L);
                Assert.AreEqual(DreamRenderQueue.MaxDepth, restored.ActiveDepth);
                Assert.AreEqual(10 - DreamRenderQueue.MaxDepth, restored.DeferredCount);

                // Cancel one queued job -> automatically promotes next Deferred job cleanly.
                Assert.IsTrue(restored.CancelJob(restored.Jobs[0].EpisodeId, "test-cancel"));
                Assert.AreEqual(DreamRenderQueue.MaxDepth, restored.ActiveDepth);
                Assert.AreEqual(1, restored.CancelledCount);
                Assert.AreEqual(5 - 0, restored.DeferredCount); // 6 -> 5 deferred after 1 promoted

                // Observer readout must remain 100% read-only.
                int jobsBeforeRead = restored.Jobs.Count;
                int dupBeforeRead = restored.DuplicateSubmissionsPrevented;
                string hubText = ResearchHubReadout.Page("Dream", mind, SensoryScene.Compose(mind), null, "lightweight",
                    true, "online", "", null, restored.Jobs, null, null, null, "", restored);
                StringAssert.Contains("Render jobs unique=10", hubText);
                StringAssert.Contains("Cognitive dreams: generated=10", hubText);
                Assert.AreEqual(jobsBeforeRead, restored.Jobs.Count);
                Assert.AreEqual(dupBeforeRead, restored.DuplicateSubmissionsPrevented);
            }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
        }

        [Test]
        public void AutonomousSupervisor_ClassifierAndEvidenceStore_PersistStructuredStateAndDetectStalls()
        {
            Assert.AreEqual(SupervisorHealthState.ResponsiveProgressing,
                SupervisorWatchdogClassifier.Classify(true, false, false, false, false, 1.0, 2.0, 0.5));
            Assert.AreEqual(SupervisorHealthState.ResponsiveStalled,
                SupervisorWatchdogClassifier.Classify(true, false, false, false, false, 1.0, 45.0, 0.5));
            Assert.AreEqual(SupervisorHealthState.PausedIntentionally,
                SupervisorWatchdogClassifier.Classify(true, false, false, false, true, 1.0, 120.0, 0.5));
            Assert.AreEqual(SupervisorHealthState.MonitoringDisconnected,
                SupervisorWatchdogClassifier.Classify(true, false, false, false, false, 25.0, 5.0, 0.5));
            Assert.AreEqual(SupervisorHealthState.Unresponsive,
                SupervisorWatchdogClassifier.Classify(false, false, false, false, false, 25.0, 45.0, 45.0));
            Assert.AreEqual(SupervisorHealthState.TimedOut,
                SupervisorWatchdogClassifier.Classify(true, false, true, true, false, 1.0, 2.0, 0.5));
            Assert.AreEqual(SupervisorHealthState.Failed,
                SupervisorWatchdogClassifier.Classify(true, false, true, false, false, 1.0, 2.0, 0.5));
            Assert.AreEqual(SupervisorHealthState.Completed,
                SupervisorWatchdogClassifier.Classify(false, true, false, false, false, 50.0, 50.0, 50.0));

            string dir = Path.Combine(Path.GetTempPath(), "dreamer-sup-store-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new SupervisorEvidenceStore(dir);
                var manifest = new SupervisorRunManifest { RunId = "test-run-1", EvidenceDir = dir, StartedUtc = "2026-12-10T00:00:00Z" };
                manifest.Scenarios.Add("A_MentorSpeech");
                store.WriteRunManifest(manifest);

                var hb = new SupervisorHeartbeat
                {
                    RunId = "test-run-1",
                    TimestampUtc = "2026-12-10T00:00:02Z",
                    StageId = "A_MentorSpeech",
                    SimTick = 120,
                    HealthState = SupervisorHealthState.ResponsiveProgressing
                };
                store.WriteHeartbeat(hb);

                var results = new System.Collections.Generic.List<SupervisorStageResult>
                {
                    new SupervisorStageResult { StageId = "A_MentorSpeech", Status = "Failed", Passed = false, FailureReason = "test-err" }
                };
                store.WriteStageResults("test-run-1", results);
                store.AppendTelemetryRow(new SupervisorTelemetryRow { TimestampUtc = "2026-12-10T00:00:02Z", StageId = "A_MentorSpeech", SimTick = 120, AchievedScale = 1.0f });
                store.AppendEvent("test-run-1", "StageFailed", "A_MentorSpeech", "test-err");
                store.WriteFailureReport("test-run-1", "A_MentorSpeech", "test-err", "inspect logs", hb);
                store.WriteFinalSummary("test-run-1", false, SupervisorHealthState.Failed, 2.0, 1.0, 100, 120, results, "test summary");

                Assert.IsTrue(File.Exists(store.ManifestPath));
                Assert.IsTrue(File.Exists(store.HeartbeatPath));
                Assert.IsTrue(File.Exists(store.StageResultsPath));
                Assert.IsTrue(File.Exists(store.TelemetryCsvPath));
                Assert.IsTrue(File.Exists(store.EventsJsonlPath));
                Assert.IsTrue(File.Exists(store.FailureReportPath));
                Assert.IsTrue(File.Exists(store.FinalSummaryPath));
                Assert.IsFalse(store.HasThermalOrResourceAbort(out _));

                File.WriteAllText(store.ThermalAbortFlagPath, "GPU > 85C");
                Assert.IsTrue(store.HasThermalOrResourceAbort(out string abortReason));
                StringAssert.Contains("85C", abortReason);
            }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
        }

        [Test]
        public void DreamRenderQueue_RestoredJobWithoutConditioningPixels_DefersSafelyInsteadOfThrowingOnUpload()
        {
            string dir = Path.Combine(Path.GetTempPath(), "dreamer-q-nocond-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var source = new DreamRenderQueue { BackendReachable = false };
                source.Jobs.Add(new DreamRenderJob
                {
                    JobId = "job:son:dream:legacy-1",
                    EpisodeId = "son:dream:legacy-1",
                    OwnerId = "son",
                    InputSha = "abc",
                    State = DreamRenderJobState.Queued,
                    Phase = "queued",
                    Stage = "upload",
                    ConditionWidth = 0,
                    ConditionHeight = 0,
                    ConditioningRgba = Array.Empty<byte>()
                });
                string manifest = Path.Combine(dir, "render_queue_manifest.json");
                source.SaveManifest(manifest);

                int calls = 0;
                var restored = new DreamRenderQueue { BackendReachable = true };
                Assert.IsTrue(restored.LoadManifest(manifest));
                Assert.AreEqual(1, restored.Jobs.Count);
                restored.Jobs[0].Stage = "upload";

                Assert.DoesNotThrow(() => restored.AdvanceSync(new CountingTransport(() => calls++), "http://127.0.0.1:8197", dir, 1000L, null));
                Assert.AreEqual(0, calls);
                Assert.AreEqual(DreamRenderJobState.Deferred, restored.Jobs[0].State);
                StringAssert.Contains("awaiting conditioning", restored.Jobs[0].Error);
            }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
        }

        sealed class CountingTransport : IComfyTransport
        {
            readonly Action _onCall;
            public CountingTransport(Action onCall) { _onCall = onCall; }
            public ComfyHttpResponse Send(string baseUrl, ComfyHttpCall call)
            {
                _onCall?.Invoke();
                return new ComfyHttpResponse { Status = 0, Error = "offline" };
            }
        }
    }
}
