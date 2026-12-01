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
    }
}
