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

        [Test]
        public void OrdinaryOutingAndHouseholdStateContinueAcrossCheckpoint()
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 16);
            Assert.IsTrue(world.EnableHouseholdLife());
            SimChild son = world.Find("son");
            son.State.Library.AppendExperience("travel-fixture", "Remembered at home", "before departure",
                0.35f, world.TickCount, "test-fixture");
            int steps = 0;
            while (world.Skeleton.Travel.Place != "playground" && steps++ < 540) world.Tick();
            Assert.AreEqual("playground", world.Skeleton.Travel.Place);
            Assert.AreEqual(LocationId.Woods, world.Skeleton.Places.Loaded);
            Assert.IsTrue(world.Skeleton.Travel.ParentPresent);
            Assert.IsTrue(world.Skeleton.Travel.SawStore);

            WorldSimulation loaded = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            Assert.AreEqual("playground", loaded.Skeleton.Travel.Place);
            Assert.AreEqual("playground-gate", loaded.Skeleton.Places.HandOffSpawn);
            Assert.AreEqual(LocationId.Woods, loaded.Skeleton.Place);
            Assert.AreEqual(world.Skeleton.Travel.Moves, loaded.Skeleton.Travel.Moves);
            Assert.IsTrue(loaded.Skeleton.Travel.ChildAttended);
            SimChild loadedSon = loaded.Find("son");
            Assert.AreEqual(son.Spec.BirthSeed, loadedSon.Spec.BirthSeed);
            Assert.AreEqual(son.Body.AgeDays, loadedSon.Body.AgeDays);
            Assert.AreEqual(son.Body.Hunger, loadedSon.Body.Hunger);
            Assert.AreEqual(world.Home.ReadItem(4).Value, loaded.Home.ReadItem(4).Value);
            Assert.IsNotNull(loadedSon.State.Library.GetOrNull("travel-fixture"));

            world.RunTicks(200);
            loaded.RunTicks(200);
            Assert.AreEqual("home", loaded.Skeleton.Travel.Place);
            Assert.AreEqual(world.Skeleton.Travel.Moves, loaded.Skeleton.Travel.Moves);
            Assert.AreEqual(world.TickCount, loaded.TickCount);
        }

        [Test]
        public void RecurringVisitorScheduleSurvivesReloadWithoutGrantingAnEncounter()
        {
            var world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 17);
            Assert.IsTrue(world.EnableHouseholdLife());
            world.Find("son").Body.AgeDays = TownContract.AttachmentAgeDays;
            world.Find("daughter").Body.AgeDays = TownContract.AttachmentAgeDays;

            world.RunTicks(60);
            VisitState first = world.Skeleton.Visit;
            Assert.IsTrue(first.Present);
            Assert.Greater(first.VisitorNameId, 0);
            Assert.IsFalse(VisitorRoster.MayTalkToChild(first));
            Assert.AreEqual(LocationId.Home, world.Skeleton.Place);

            WorldSimulation loaded = WorldSimulation.RestoreCheckpoint(world.CaptureCheckpoint());
            Assert.AreEqual(first.ArriveTick, loaded.Skeleton.Visit.ArriveTick);
            Assert.AreEqual(first.VisitorNameId, loaded.Skeleton.Visit.VisitorNameId);
            Assert.IsFalse(loaded.Skeleton.Visit.ParentGreeted);

            loaded.RunTicks(60);
            Assert.IsFalse(loaded.Skeleton.Visit.Present);
            Assert.IsFalse(loaded.Skeleton.Visit.SaidGoodbye);
            Assert.Greater(loaded.Skeleton.Visit.LeaveTick, first.ArriveTick);
            while (loaded.SimSeconds < WorldSimulation.DayLength * 6 + 3f) loaded.Tick();
            Assert.IsFalse(loaded.Skeleton.Visit.Present);
            Assert.AreEqual(first.ArriveTick, loaded.Skeleton.Visit.ArriveTick);
            while (loaded.SimSeconds < WorldSimulation.DayLength * 7 + 3f) loaded.Tick();
            Assert.IsTrue(loaded.Skeleton.Visit.Present);
            Assert.AreEqual(first.VisitorNameId, loaded.Skeleton.Visit.VisitorNameId);
            Assert.Greater(loaded.Skeleton.Visit.ArriveTick, first.ArriveTick);
            Assert.IsFalse(VisitorRoster.MayTalkToChild(loaded.Skeleton.Visit));
        }
    }
}
