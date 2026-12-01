using DreamMachine.Physiology;
using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class CaregiverNeedsTests
    {
        [Test]
        public void FourHundredDaysNeverLeaveAChildStarvingPastTheCap()
        {
            var body = new PhysiologyState(7);
            var care = new CaregiverNeeds();
            int ticksPerDay = (int)(WorldSimulation.DayLength / WorldSimulation.Dt);
            int awake = (int)(WorldSimulation.AwakeLength / WorldSimulation.Dt);
            int days = 400;
            for (int day = 0; day < days; day++)
            {
                for (int step = 0; step < ticksPerDay; step++)
                {
                    bool night = step >= awake;
                    bool eat = false;
                    bool rest = false;
                    care.Apply(0, body.Hunger, body.Energy, day * ticksPerDay + step, ref eat, ref rest);
                    body.Step(new PhysInput
                    {
                        Eating = eat,
                        Night = night || rest,
                        Exertion = night ? 0f : 0.35f
                    }, WorldSimulation.Dt, null);
                    Assert.LessOrEqual(care.HungerStreak(0), CaregiverNeeds.CapTicks);
                    Assert.LessOrEqual(care.EnergyStreak(0), CaregiverNeeds.CapTicks);
                }
            }
            Assert.Greater(care.Responses, 0);
            Assert.Less(body.Hunger, CaregiverNeeds.HungerCeiling);
            Assert.Greater(body.Energy, CaregiverNeeds.EnergyFloor);
        }

        [Test]
        public void HouseholdTickFeedsAStarvingChildInsideTheCap()
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 11);
            world.EnableHouseholdLife();
            SimChild son = world.Find("son");
            SimChild daughter = world.Find("daughter");
            son.Body.Hunger = 0.96f;
            son.Body.Energy = 0.04f;
            daughter.Body.Hunger = 0.96f;
            daughter.Body.Energy = 0.04f;
            int sonSlot = 0;
            int daughterSlot = 1;
            for (int i = 0; i < world.Children.Count; i++)
            {
                if (world.Children[i] == son) sonSlot = i;
                if (world.Children[i] == daughter) daughterSlot = i;
            }
            for (int i = 0; i < 8; i++) world.Tick();
            Assert.Greater(world.Care.Responses, 0);
            Assert.LessOrEqual(world.Care.HungerStreak(sonSlot), CaregiverNeeds.CapTicks);
            Assert.LessOrEqual(world.Care.EnergyStreak(sonSlot), CaregiverNeeds.CapTicks);
            Assert.LessOrEqual(world.Care.HungerStreak(daughterSlot), CaregiverNeeds.CapTicks);
            Assert.LessOrEqual(world.Care.EnergyStreak(daughterSlot), CaregiverNeeds.CapTicks);
            Assert.Less(son.Body.Hunger, 0.96f);
            Assert.Greater(son.Body.Energy, 0.04f);
        }
    }
}
