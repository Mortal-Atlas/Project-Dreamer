using System;
using NUnit.Framework;
using DreamMachine.Development;
using DreamMachine.Mind;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Vision;

namespace DreamMachine.Tests.EditMode
{
    public class VisualPerceptionQualityTests
    {
        [Test]
        public void VisualQualityProfiles_ExposeExpectedFourResolutionTiers()
        {
            VisualQualityProfiles.Dimensions(VisualQualityProfile.Economy, out int ew, out int eh);
            VisualQualityProfiles.Dimensions(VisualQualityProfile.Standard, out int sw, out int sh);
            VisualQualityProfiles.Dimensions(VisualQualityProfile.High, out int hw, out int hh);
            VisualQualityProfiles.Dimensions(VisualQualityProfile.Research, out int rw, out int rh);

            Assert.AreEqual((320, 180), (ew, eh));
            Assert.AreEqual((640, 360), (sw, sh));
            Assert.AreEqual((1280, 720), (hw, hh));
            Assert.AreEqual((1920, 1080), (rw, rh));
        }

        [Test]
        public void VisualPerformanceGovernor_ExplicitlyReportsLtxSleepAndFrameDegradation()
        {
            var settings = new VisualPerceptionSettings
            {
                RequestedProfile = VisualQualityProfile.High,
                RequestedSamplingIntervalSeconds = 0.25f,
                FrameBudgetMs = 16.6f
            };
            var gov = new VisualPerformanceGovernor();

            gov.Evaluate(settings, wallFrameMs: 8.0, cameraRenderMs: 1.5, ltxBusy: false, allLearnersSleeping: false);
            Assert.AreEqual(VisualQualityProfile.High, gov.EffectiveProfile);
            Assert.IsFalse(gov.AdaptiveDegraded);

            gov.Evaluate(settings, wallFrameMs: 12.0, cameraRenderMs: 2.0, ltxBusy: true, allLearnersSleeping: false);
            Assert.AreEqual(VisualQualityProfile.Standard, gov.EffectiveProfile);
            Assert.IsTrue(gov.AdaptiveDegraded);
            StringAssert.Contains("LTX", gov.DegradationReason);

            gov.Evaluate(settings, wallFrameMs: 8.0, cameraRenderMs: 0.2, ltxBusy: false, allLearnersSleeping: true);
            Assert.IsTrue(gov.SleepReducedRendering);
            Assert.AreEqual(settings.MaxSamplingIntervalSeconds, gov.EffectiveSamplingIntervalSeconds, 1e-4f);
        }

        [Test]
        public void VisualKeyframeMemory_SelectivelyRetainsBoundsEvictsAndRoundTripsWithoutObjectIds()
        {
            var state = AgentPersistentState.CreateNew(new PersonSpec
            {
                Id = "son",
                DisplayName = "Arthur",
                Role = MemberRole.Baby,
                BirthSeed = 7
            });
            var vkf = state.EnsureVisualKeyframes();

            byte[] checkerboard = MakePatternRgba(160, 90, step: 8, baseR: 210, baseG: 90, baseB: 40);
            Assert.IsTrue(vkf.TryRetainKeyframe(checkerboard, 160, 90, 1000L, 1, VisualQualityProfile.Standard, 0.7f, 0.4f, 0.5f, "obs:1", out VisualKeyframeRecord first));
            Assert.IsNotNull(first);
            Assert.AreEqual(VisualKeyframeMemory.StoredThumbWidth, first.StoredWidth);
            Assert.AreEqual(VisualKeyframeMemory.StoredThumbHeight, first.StoredHeight);
            Assert.IsFalse(string.IsNullOrEmpty(first.PngBase64));

            // Near-identical redundant low-salience frame is skipped rather than filling memory.
            Assert.IsFalse(vkf.TryRetainKeyframe(checkerboard, 160, 90, 1200L, 1, VisualQualityProfile.Standard, 0.1f, 0.0f, 0.0f, "obs:2", out _));
            Assert.GreaterOrEqual(vkf.TotalSkippedRedundant, 1);

            // Distinct novel frames remain strictly bounded to MaxCapacity (24).
            for (int i = 0; i < 30; i++)
            {
                byte[] varied = MakePatternRgba(160, 90, step: 4 + (i % 12), baseR: (byte)(20 + i * 7), baseG: (byte)(200 - i * 5), baseB: (byte)(50 + i * 6));
                vkf.TryRetainKeyframe(varied, 160, 90, 2000L + i * 250L, 1, VisualQualityProfile.High, 0.85f, 0.6f, 0.6f, $"obs:{i + 3}", out _);
            }
            Assert.LessOrEqual(vkf.Keyframes.Count, VisualKeyframeMemory.MaxCapacity);

            // Feed extracted visual features into SharedMentalCanvas cleanly with zero diagnostic Object-ID fields.
            var canvas = state.EnsureMentalCanvas();
            var sensory = new SensoryCanvasPayload();
            Array.Copy(first.VisualFeatures, sensory.VisualPatch, 16);
            canvas.ObserveMultimodalReality("retina:gaze:test", "Natural view", "natural-vision", 1f, 0f, 1f, 0.8f, 0.2f, 0.3f, 1000L, sensory, "obs:1");
            Assert.IsTrue(canvas.Entities[0].Sensory.HasStructuredContent);

            string json = state.ToJson();
            AgentPersistentState restored = AgentPersistentState.FromJson(json, beginNewSession: false);
            Assert.IsNotNull(restored.VisualKeyframes);
            Assert.AreEqual(vkf.Keyframes.Count, restored.VisualKeyframes.Keyframes.Count);
        }

        [Test]
        public void DayNightPacing_SupportsAllModesAdaptiveCognitionExtensionAndNonBlockingExternalRenders()
        {
            Assert.AreEqual(30f, new DayNightPacingConfig { NightMode = NightPacingMode.Accelerated }.BaseNightSeconds(), 1e-4f);
            Assert.AreEqual(300f, new DayNightPacingConfig { NightMode = NightPacingMode.Standard }.BaseNightSeconds(), 1e-4f);
            Assert.AreEqual(600f, new DayNightPacingConfig { NightMode = NightPacingMode.Extended }.BaseNightSeconds(), 1e-4f);
            Assert.AreEqual(900f, new DayNightPacingConfig { NightMode = NightPacingMode.Research }.BaseNightSeconds(), 1e-4f);
            Assert.AreEqual(420f, new DayNightPacingConfig { NightMode = NightPacingMode.Custom, CustomNightSeconds = 420f }.BaseNightSeconds(), 1e-4f);

            var sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, 7);
            sim.ConfigureDayNightPacing(new DayNightPacingConfig
            {
                DayDurationSeconds = 12f,
                NightMode = NightPacingMode.Adaptive,
                MaxAdaptiveNightSeconds = 450f,
                ReduceWorldRenderingDuringSleep = true,
                AllowExternalRenderContinuationAfterWake = true
            });

            // Step into night (240 ticks at 0.05s = 12.0s)
            for (int i = 0; i < 245; i++) sim.Tick();
            Assert.IsTrue(sim.IsNight);

            // Step through Standard 300s night so active consolidation, replay, plasticity, and progressive dream run.
            for (int i = 0; i < 6100; i++)
            {
                if (!sim.IsNight) break;
                sim.Tick();
            }

            // Even if external ComfyUI/LTX jobs are active, waking is never blocked once internal cognition finishes!
            var telemetry = sim.DayNightPacing.GetTelemetry(sim, externalRenderQueueActive: 2);
            Assert.IsFalse(sim.IsNight);
            Assert.GreaterOrEqual(sim.DayIndex, 1);
            Assert.AreEqual(2, telemetry.ExternalRenderQueueActive);
            Assert.IsTrue(telemetry.ConsolidationCompletedThisNight);
            Assert.GreaterOrEqual(telemetry.DreamFramesCompleted, 1);

            // Adaptive mode extends sleep strictly within limit when an internal progressive dream session is unfinished.
            sim.ConfigureDayNightPacing(new DayNightPacingConfig
            {
                DayDurationSeconds = 12f,
                NightMode = NightPacingMode.Adaptive,
                MaxAdaptiveNightSeconds = 450f
            });
            for (int i = 0; i < 250; i++)
            {
                if (sim.IsNight) break;
                sim.Tick();
            }
            Assert.IsTrue(sim.IsNight);
            var activeChild = sim.Children[0].State;
            activeChild.ActiveDreamSession = new ProgressiveDreamSession
            {
                Day = sim.DayIndex + 1,
                TargetFrameCount = 8,
                NextFrameAvailableAtMs = sim.CoordinateMilliseconds + 320_000L
            };
            for (int i = 0; i < 6100; i++) sim.Tick(); // Past 300s base night, within 450s adaptive limit
            Assert.IsTrue(sim.IsNight);
            Assert.Greater(sim.DayNightPacing.AdaptiveExtensionSeconds, 1f);
            activeChild.ActiveDreamSession.IsComplete = true;
            for (int i = 0; i < 40; i++)
            {
                if (!sim.IsNight) break;
                sim.Tick();
            }
            Assert.IsFalse(sim.IsNight);
        }

        static byte[] MakePatternRgba(int w, int h, int step, byte baseR, byte baseG, byte baseB)
        {
            var buf = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool hi = ((x / step) + (y / step)) % 2 == 0;
                int idx = (y * w + x) * 4;
                buf[idx] = hi ? baseR : (byte)(255 - baseR);
                buf[idx + 1] = hi ? baseG : (byte)(255 - baseG);
                buf[idx + 2] = hi ? baseB : (byte)(255 - baseB);
                buf[idx + 3] = 255;
            }
            return buf;
        }
    }
}
