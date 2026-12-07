using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class HouseholdOutingTests
    {
        [Test]
        public void LostChildStaysDisabledUntilAWelfareSignOff()
        {
            Assert.IsFalse(new LostEpisode().Enabled);
        }

        [Test]
        public void OrdinaryMorningLeavesTownRemembersAndCanDreamIt()
        {
            WorldSimulation world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 11);
            Assert.IsTrue(world.EnableHouseholdLife());
            int steps = 0;
            bool sawStreet = false, sawStore = false, sawPlay = false;
            while (world.SimSeconds < 31f && steps++ < 800)
            {
                world.Tick();
                string place = world.Skeleton.Travel.Place;
                if (place == "street") sawStreet = true;
                if (place == "store") sawStore = true;
                if (place == "playground") sawPlay = true;
            }
            Assert.IsTrue(sawStreet);
            Assert.IsTrue(sawStore);
            Assert.IsTrue(sawPlay);
            Assert.AreEqual("home", world.Skeleton.Travel.Place);
            Assert.Greater(world.Skeleton.Outing.CompletedOutings, 0);
            Assert.IsTrue(world.Skeleton.Travel.SawStroller);
            Assert.IsTrue(world.Skeleton.Travel.ParentPresent);
            var son = world.Find("son");
            Assert.IsNotNull(son.State.Library.GetOrNull(HouseholdOutingDirector.MemoryId("store", 0)));
            Assert.IsNotNull(son.State.Library.GetOrNull(HouseholdOutingDirector.MemoryId("return", 0)));
            Assert.Greater(world.Skeleton.Outing.Log.Count, 0);
            world.RunTicks(8);
            Assert.IsFalse(string.IsNullOrEmpty(world.Skeleton.LastLine));
            world.ConsolidateNightLearning();
            Assert.IsNotNull(son.State.Library.GetOrNull("dream:outing:day1"));
            Assert.Greater(world.Skeleton.Outing.LearnedOutingValue, 0.3f);
        }

        [Test]
        public void GenuineCareHoldsDepartureUntilTheNeedClears()
        {
            WorldSimulation world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 12);
            Assert.IsTrue(world.EnableHouseholdLife());
            world.Find("son").State.Infant.Discomfort = 0.5f;
            world.Find("daughter").State.Infant.Discomfort = 0.5f;
            world.RunTicks(400);
            Assert.AreEqual("home", world.Skeleton.Travel.Place);
            Assert.AreEqual(HouseholdOutingPhase.Delayed, world.Skeleton.Outing.Phase);
            StringAssert.Contains("Caregiving", world.Skeleton.Outing.Reason);
            Assert.AreEqual(0, world.Skeleton.Outing.ConsecutiveCancels);
            world.Find("son").State.Infant.Discomfort = 0.05f;
            world.Find("daughter").State.Infant.Discomfort = 0.05f;
            int guard = 0;
            while (world.Skeleton.Travel.Place == "home" && guard++ < 400) world.Tick();
            Assert.AreNotEqual("home", world.Skeleton.Travel.Place);
        }

        [Test]
        public void StreetVisitRunsReciprocalLoopAndReportsControl()
        {
            WorldSimulation world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 21);
            Assert.IsTrue(world.EnableHouseholdLife());
            world.Skeleton.Outing.ReciprocalVisitEnabled = true;
            int guard = 0;
            while (world.Skeleton.Travel.Place != "street" && guard++ < 200) world.Tick();
            Assert.AreEqual("street", world.Skeleton.Travel.Place);
            var outing = world.Skeleton.Outing;
            var son = world.Find("son");
            var lived = son.State.Library.GetOrNull(HouseholdOutingDirector.MemoryId("street", 0));
            var ext = son.State.Library.GetOrNull("outing:street:external:day0");
            Assert.AreEqual(ExperienceOrigin.Lived, lived.Origin);
            Assert.IsNotNull(ext);
            Assert.AreEqual(ExperienceOrigin.ExternalCommunicated, ext.Origin);
            Assert.IsNotNull(son.State.Library.GetOrNull("outing:street:consequence:day0"));
            Assert.IsNotNull(son.State.Library.GetOrNull("hyp:outing:street:day0"));
            Assert.Greater(son.State.Callosum.TotalPacketsSent, 0);
            Assert.Greater(outing.TraceCallosum.Length, 0);
            Assert.Greater(outing.TraceControl.Length, 0);
            StringAssert.Contains("no dream", outing.TraceControl);
            Assert.Greater(outing.ExperimentalPlasticity, outing.ControlPlasticity);
            world.ConsolidateNightLearning();
            var dream = son.State.Library.GetOrNull("dream:outing:day1");
            Assert.IsNotNull(dream);
            StringAssert.Contains("canvas", dream.Statement);
            outing.RunUnfamiliarProbe(world);
            Assert.IsFalse(float.IsNaN(outing.ExperimentalProbeScore));
            Assert.IsFalse(float.IsNaN(outing.ControlProbeScore));
            StringAssert.Contains("unfamiliar", outing.TraceWake);
        }

        [Test]
        public void APoorLastTripDelaysTheNextDepartureWithoutBlockingIt()
        {
            WorldSimulation world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 13);
            Assert.IsTrue(world.EnableHouseholdLife());
            world.Skeleton.Outing.LearnedOutingValue = 0.05f;
            world.RunTicks(160);
            Assert.AreEqual("home", world.Skeleton.Travel.Place);
            int guard = 0;
            while (world.Skeleton.Travel.Place != "store" && guard++ < 500) world.Tick();
            Assert.AreEqual("store", world.Skeleton.Travel.Place);
        }

        [Test]
        public void ResearcherCanForceAndCancelWithoutBeingRequired()
        {
            WorldSimulation forced = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 14);
            forced.Skeleton.Outing.RequestForce();
            forced.Tick();
            Assert.AreEqual("street", forced.Skeleton.Travel.Place);
            Assert.AreEqual("household-outing", forced.Find("daughter").State.Library.GetOrNull(
                HouseholdOutingDirector.MemoryId("street", 0)).Source);

            WorldSimulation cancelled = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 15);
            int guard = 0;
            while (cancelled.Skeleton.Travel.Place != "store" && guard++ < 400) cancelled.Tick();
            Assert.AreEqual("store", cancelled.Skeleton.Travel.Place);
            cancelled.Skeleton.Outing.RequestCancel(cancelled.SimSeconds);
            cancelled.RunTicks(4);
            Assert.AreEqual("home", cancelled.Skeleton.Travel.Place);
            cancelled.RunTicks(40);
            Assert.AreEqual("home", cancelled.Skeleton.Travel.Place);
        }
    }
}
