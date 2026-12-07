using System.Text;
using DreamMachine.Development;
using DreamMachine.Interfaces;
using DreamMachine.Mind;
using DreamMachine.Sim;
using DreamMachine.Social;
using DreamMachine.Vision;
using DreamMachine.Wetware;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class DreamViewAndPlayRateTests
    {
        [Test]
        public void FeatureMapUsesVisualFeaturesAndRefusesATextOnlyPrompt()
        {
            var state = AgentPersistentState.CreateNew(new PersonSpec { Id = "son", DisplayName = "Arthur", BirthSeed = 3 });
            var payload = new SensoryCanvasPayload();
            payload.VisualPatch[0] = 1f;
            state.EnsureMentalCanvas().ObserveMultimodalReality(
                "lamp", "lamp", "object", 1f, 0.5f, 2f, 0.8f, 0.1f, 0.2f, 10L, payload, "exp:lamp");
            IndividualMindView filled = AgentInterfaceReader.Read(state, 10L);
            ContentImage picture = DreamContentImage.From(filled);
            Assert.IsTrue(picture.HasVisualFeatures);
            Assert.IsTrue(DreamContentImage.AllowsExternalConditioning(picture));
            Assert.AreEqual("lamp", picture.PatchIds[0]);
            Assert.Greater(picture.Rgba[0], 200);

            var bare = AgentPersistentState.CreateNew(new PersonSpec { Id = "daughter", DisplayName = "Alice", BirthSeed = 4 });
            bare.EnsureMentalCanvas().ObserveReality("door", "door", "place", 0f, 0f, 1f, 0.5f, 0.2f, 0f, 50L);
            ContentImage noPicture = DreamContentImage.From(AgentInterfaceReader.Read(bare, 50L));
            Assert.IsFalse(noPicture.HasVisualFeatures);
            Assert.IsFalse(DreamContentImage.AllowsExternalConditioning(noPicture));
            StringAssert.Contains("visual-features", string.Join(",", noPicture.Missing));
            StringAssert.DoesNotContain("door", noPicture.Note);
            StringAssert.Contains("unavailable", DreamRenderPresets.ExternalJobNote("high", false));
        }

        [Test]
        public void FiveTimesRequestDoesNotReportZeroTicksWhileTheWindowAdvances()
        {
            var window = new PlayRateWindow();
            PlayRateReport report = null;
            for (int i = 0; i < 30; i++)
            {
                report = window.Observe(new PlayRateSample
                {
                    WallSeconds = 1f / 60f,
                    WorldTicks = i % 3 == 2 ? 1 : 0,
                    PhysicsSteps = 1,
                    RequestedScale = 5f,
                    NativeClock = true,
                    FrameBudgetHit = true,
                    NeuralPacketsCompleted = i
                });
            }
            Assert.Greater(report.WorldTicksPerSecond, 10f);
            Assert.Less(report.WorldTicksPerSecond, 30f);
            Assert.Greater(report.AchievedScale, 0.5f);
            Assert.Less(report.AchievedScale, 1.6f);
            StringAssert.Contains("physics-bound", report.ThrottleReason);
            report = window.Observe(new PlayRateSample
            {
                WallSeconds = 1f / 60f,
                WorldTicks = 0,
                PhysicsSteps = 1,
                RequestedScale = 5f,
                NativeClock = true,
                FrameBudgetHit = true,
                NeuralPacketsCompleted = 30
            });
            Assert.Greater(report.WorldTicksPerSecond, 5f);
            StringAssert.Contains("stale frame sample", report.ThrottleReason);
        }

        [Test]
        public void FormatTransferNamesANearZeroDeltaAsNull()
        {
            Assert.AreEqual("transfer not measured", ResearchHubReadout.FormatTransfer(float.NaN, 0.4f));
            StringAssert.Contains("null transfer", ResearchHubReadout.FormatTransfer(0.41f, 0.40f));
            StringAssert.Contains("delta 0.20", ResearchHubReadout.FormatTransfer(0.60f, 0.40f));
        }

        [Test]
        public void HouseholdChainIsVisibleAndReportsTheFourProbeResults()
        {
            var origin = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 27);
            Assert.IsTrue(origin.EnableHouseholdLife());
            origin.Find("son").State.EnableHybridWetware(WetwareBridgeMode.ReciprocalPlastic, 128);
            origin.Find("son").State.EnableCallosum();
            origin.Skeleton.Outing.ReciprocalVisitEnabled = true;
            while (origin.SimSeconds < 5.2f) origin.Tick();
            byte[] fork = origin.CaptureCheckpoint();
            string[] names = { "plastic+dream", "plastic+no-dream", "frozen+dream", "frozen+no-dream" };
            var log = new StringBuilder();
            for (int i = 0; i < 4; i++)
            {
                bool plastic = i < 2;
                bool dream = (i % 2) == 0;
                WorldSimulation world = WorldSimulation.RestoreCheckpoint(fork);
                var outing = world.Skeleton.Outing;
                outing.ReciprocalVisitEnabled = true;
                outing.PlasticityEnabled = plastic;
                outing.DreamConsolidationEnabled = dream;
                var son = world.Find("son");
                if (!plastic) son.State.Callosum.Mode = CallosumControlMode.Frozen;
                int guard = 0;
                while (world.Skeleton.Travel.Place != "street" && guard++ < 80) world.Tick();
                Assert.AreEqual("street", world.Skeleton.Travel.Place, names[i]);
                world.RunTicks(4);
                world.ConsolidateNightLearning();
                outing.RunUnfamiliarProbe(world);
                IndividualMindView mind = AgentInterfaceReader.Read(son.State, world.CoordinateMilliseconds);
                ContentImage image = DreamContentImage.From(mind);
                string page = ResearchHubReadout.Page("Chain", mind, image, null, "standard", false, "unavailable", "", outing);
                StringAssert.Contains("perceive:", page, names[i]);
                StringAssert.Contains("hunger=", page, names[i]);
                StringAssert.Contains("remember:", page, names[i]);
                StringAssert.Contains("sleep/reconstruct:", page, names[i]);
                StringAssert.Contains("wake/apply:", page, names[i]);
                StringAssert.Contains(ResearchHubReadout.FormatTransfer(outing.ExperimentalProbeScore, outing.ControlProbeScore), page, names[i]);
                if (!plastic)
                {
                    Assert.AreEqual(0, outing.ExperimentalPlasticity, names[i]);
                    Assert.AreEqual(0f, outing.ExperimentalDecoderDelta, 1e-5f, names[i]);
                }
                bool dreamed = son.State.Library.GetOrNull("dream:outing:day1") != null;
                Assert.AreEqual(dream, dreamed, names[i]);
                log.Append(names[i]).Append(' ').Append(ResearchHubReadout.FormatTransfer(outing.ExperimentalProbeScore, outing.ControlProbeScore));
                log.Append(" plasticity=").Append(outing.ExperimentalPlasticity);
                log.Append(" dreamed=").Append(dreamed).Append('\n');
            }
            TestContext.WriteLine(log.ToString());
        }
    }
}
