using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class FamilyTravelTests
    {
        [Test]
        public void TwoDaysVisitStoreAndPlaygroundAndComeHomeAttended()
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 5);
            int ticksPerDay = (int)(WorldSimulation.DayLength / WorldSimulation.Dt);
            string heardStore = "";
            string heardPlay = "";
            AmbienceHook.TransitionTo = (id, seconds) =>
            {
                if (id == "store") heardStore = id;
                if (id == "playground") heardPlay = id;
            };
            try
            {
                for (int i = 0; i < ticksPerDay * 2; i++)
                {
                    world.Tick();
                    FamilyTravel travel = world.Skeleton.Travel;
                    Assert.IsTrue(travel.ChildAttended);
                    Assert.IsTrue(travel.ParentPresent);
                    Assert.AreEqual(0, travel.UnattendedTicks);
                    if (travel.Stroller) Assert.IsFalse(travel.MentorPresent);
                }
            }
            finally
            {
                AmbienceHook.TransitionTo = null;
            }
            FamilyTravel done = world.Skeleton.Travel;
            Assert.IsTrue(done.SawStore);
            Assert.IsTrue(done.SawPlayground);
            Assert.IsTrue(done.SawHome);
            Assert.IsTrue(done.SawStroller);
            Assert.AreEqual("home", done.Place);
            Assert.AreEqual("home", world.Skeleton.Places.LoadedScene);
            Assert.AreEqual("store", heardStore);
            Assert.AreEqual("playground", heardPlay);
            Assert.Greater(done.Moves, 0);
        }
    }
}
