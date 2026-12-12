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
        public void NativeFloorPlayTemporarilyDefersAnOptionalDeparture()
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 11);
            Assert.IsTrue(world.EnableHouseholdLife());
            var outing = world.Skeleton.Outing;
            var travel = world.Skeleton.Travel;
            var learner = world.Find("son").State.Infant;
            learner.CarePhase = CaregivingPhase.TeachingMovement;
            outing.NativeFloorPlayPending = true;
            outing.BeforeTravel(world);
            Assert.IsTrue(travel.HoldDepartureFromHome);
            StringAssert.Contains("floor-play", outing.Reason);
            travel.HeldSeconds = HouseholdOutingDirector.MaxFloorPlayDelaySeconds;
            outing.BeforeTravel(world);
            Assert.IsFalse(travel.HoldDepartureFromHome);
            learner.CarePhase = CaregivingPhase.Feeding;
            outing.BeforeTravel(world);
            Assert.IsTrue(travel.HoldDepartureFromHome);
            learner.CarePhase = CaregivingPhase.Idle;
            travel.HeldSeconds = 0f;
            outing.RequestForce();
            outing.BeforeTravel(world);
            Assert.IsTrue(travel.ForceDepart);
            Assert.IsFalse(travel.HoldDepartureFromHome);
        }

        [Test]
        public void GenuineCareHoldsDepartureUntilTheNeedClears()
        {
            WorldSimulation world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 12);
            Assert.IsTrue(world.EnableHouseholdLife());
            world.Find("son").State.Infant.Discomfort = 0.5f;
            world.Find("daughter").State.Infant.Discomfort = 0.5f;
            world.RunTicks(160);
            Assert.AreEqual("home", world.Skeleton.Travel.Place);
            Assert.AreEqual(HouseholdOutingPhase.Delayed, world.Skeleton.Outing.Phase);
            StringAssert.Contains("Caregiving", world.Skeleton.Outing.Reason);
            Assert.AreEqual(0, world.Skeleton.Outing.ConsecutiveCancels);
            world.Find("son").State.Infant.Discomfort = 0.05f;
            world.Find("daughter").State.Infant.Discomfort = 0.05f;
            world.Find("son").State.Infant.CryIntensity = 0f;
            world.Find("daughter").State.Infant.CryIntensity = 0f;
            world.Find("son").State.Infant.PrimaryNeed = InfantNeedKind.None;
            world.Find("daughter").State.Infant.PrimaryNeed = InfantNeedKind.None;
            world.Find("son").Body.Hunger = 0.2f;
            world.Find("daughter").Body.Hunger = 0.2f;
            world.Find("son").Body.Energy = 0.8f;
            world.Find("daughter").Body.Energy = 0.8f;
            for (int j = 0; j < world.Find("son").Body.Fatigue.Length; j++)
            {
                world.Find("son").Body.Fatigue[j] = 0f;
                world.Find("daughter").Body.Fatigue[j] = 0f;
            }
            world.Find("son").Body.MeanFatigue = 0f;
            world.Find("daughter").Body.MeanFatigue = 0f;
            world.Find("son").Body.Melatonin = 0.1f;
            world.Find("daughter").Body.Melatonin = 0.1f;
            int guard = 0;
            while (world.Skeleton.Travel.Place == "home" && guard++ < 40)
            {
                for (int j = 0; j < world.Find("son").Body.Fatigue.Length; j++)
                {
                    world.Find("son").Body.Fatigue[j] = 0f;
                    world.Find("daughter").Body.Fatigue[j] = 0f;
                }
                world.Find("son").Body.Hunger = 0.2f;
                world.Find("daughter").Body.Hunger = 0.2f;
                world.Tick();
            }
            Assert.AreNotEqual("home", world.Skeleton.Travel.Place, world.Skeleton.Outing.Reason);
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

        [Test]
        public void OneChildsHungerBlocksDepartureAndForce()
        {
            WorldSimulation world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 19);
            Assert.IsTrue(world.EnableHouseholdLife());
            world.Find("daughter").Body.Hunger = 0.9f;
            world.Find("son").Body.Hunger = 0.1f;
            world.Skeleton.Outing.RequestForce();
            for (int i = 0; i < 40; i++)
            {
                world.Find("daughter").Body.Hunger = 0.9f;
                world.Tick();
            }
            Assert.AreEqual("home", world.Skeleton.Travel.Place);
            StringAssert.Contains("Daughter", world.Skeleton.Outing.Reason);
        }

        [Test]
        public void MentorHelpFollowsTheWeakerDemonstratedAccuracy()
        {
            WorldSimulation world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 23);
            Assert.IsTrue(world.EnableHouseholdLife());
            world.Skeleton.Outing.ReciprocalVisitEnabled = true;
            world.Find("son").State.BeliefsTried = 10;
            world.Find("son").State.BeliefsCorrect = 9;
            world.Find("daughter").State.BeliefsTried = 10;
            world.Find("daughter").State.BeliefsCorrect = 2;
            int guard = 0;
            while (world.Skeleton.Travel.Place != "street" && guard++ < 200) world.Tick();
            Assert.AreEqual(1f, world.Skeleton.Outing.MentorAssist, 0.01f);
            Assert.AreNotEqual("Your turn.", world.Skeleton.LastLine);
            var skilled = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 24);
            Assert.IsTrue(skilled.EnableHouseholdLife());
            skilled.Skeleton.Outing.ReciprocalVisitEnabled = true;
            skilled.Find("son").State.BeliefsTried = 10;
            skilled.Find("son").State.BeliefsCorrect = 9;
            skilled.Find("daughter").State.BeliefsTried = 10;
            skilled.Find("daughter").State.BeliefsCorrect = 9;
            guard = 0;
            while (skilled.Skeleton.Travel.Place != "street" && guard++ < 200) skilled.Tick();
            Assert.Less(skilled.Skeleton.Outing.MentorAssist, 0.45f);
            Assert.AreEqual("Your turn.", skilled.Skeleton.LastLine);
        }

        [Test]
        public void FourConditionsForkFromOneCheckpoint()
        {
            var origin = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 27);
            Assert.IsTrue(origin.EnableHouseholdLife());
            var seedSon = origin.Find("son");
            seedSon.State.EnableHybridWetware(Wetware.WetwareBridgeMode.ReciprocalPlastic, 128);
            seedSon.State.EnableCallosum();
            origin.Skeleton.Outing.ReciprocalVisitEnabled = true;
            while (origin.SimSeconds < 5.2f) origin.Tick();
            Assert.AreEqual("home", origin.Skeleton.Travel.Place);
            byte[] fork = origin.CaptureCheckpoint();
            string[] names = { "plastic+dream", "plastic+no-dream", "frozen+dream", "frozen+no-dream" };
            for (int i = 0; i < 4; i++)
            {
                bool plastic = i < 2;
                bool dream = (i % 2) == 0;
                var world = WorldSimulation.RestoreCheckpoint(fork);
                var outing = world.Skeleton.Outing;
                outing.ReciprocalVisitEnabled = true;
                outing.PlasticityEnabled = plastic;
                outing.DreamConsolidationEnabled = dream;
                var son = world.Find("son");
                if (!plastic) son.State.Callosum.Mode = Wetware.CallosumControlMode.Frozen;
                float decoderBefore = son.State.Callosum.DecoderAbsSum();
                int plasticBefore = son.State.HybridWetware.TotalPlasticityUpdates;
                int guard = 0;
                while (world.Skeleton.Travel.Place != "street" && guard++ < 80) world.Tick();
                Assert.AreEqual("street", world.Skeleton.Travel.Place, names[i]);
                Assert.LessOrEqual(world.CoordinateMilliseconds, (long)world.TickCount * 50L);
                var consequence = son.State.Library.GetOrNull("outing:street:consequence:day0");
                Assert.IsNotNull(consequence, names[i]);
                StringAssert.Contains("parentPresent=", consequence.Statement);
                long elapsedAtStreet = son.State.HybridWetware.ElapsedMilliseconds;
                world.RunTicks(4);
                Assert.Greater(son.State.HybridWetware.ElapsedMilliseconds, elapsedAtStreet, names[i]);
                Assert.LessOrEqual(world.CoordinateMilliseconds, (long)world.TickCount * 50L);
                world.ConsolidateNightLearning();
                outing.RunUnfamiliarProbe(world);
                float decoderDelta = son.State.Callosum.DecoderAbsSum() - decoderBefore;
                int plasticDelta = son.State.HybridWetware.TotalPlasticityUpdates - plasticBefore;
                bool dreamed = son.State.Library.GetOrNull("dream:outing:day1") != null;
                TestContext.WriteLine(names[i]
                    + " decoderDelta=" + decoderDelta.ToString("0.000")
                    + " plasticity=" + plasticDelta
                    + " dreamed=" + dreamed
                    + " probe=" + outing.ExperimentalProbeScore.ToString("0.00")
                    + " controlProbe=" + outing.ControlProbeScore.ToString("0.00")
                    + " consequence=" + consequence.Statement);
                if (!plastic)
                {
                    Assert.AreEqual(0f, decoderDelta, 1e-5f, names[i]);
                    Assert.AreEqual(0, plasticDelta, names[i]);
                }
                else Assert.Greater(plasticDelta, 0, names[i]);
                Assert.AreEqual(dream, dreamed, names[i]);
                Assert.IsFalse(float.IsNaN(outing.ExperimentalProbeScore), names[i]);
            }
        }
    }
}
