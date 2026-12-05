using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class LocationSetTests
    {
        [Test]
        public void EveryDoorTargetsASpawnThatExists()
        {
            Assert.AreEqual(9, LocationSets.Ids.Length);
            foreach (string id in LocationSets.Ids)
                Assert.IsTrue(LocationSets.IsId(id));
            Assert.IsFalse(LocationSets.HasBuiltScene("home"));
            Assert.IsTrue(LocationSets.HasBuiltScene("street"));
            foreach (LocationSets.Door door in LocationSets.Doors)
            {
                Assert.IsTrue(LocationSets.IsId(door.From), door.From);
                Assert.IsTrue(LocationSets.TrySpawn(door.Target, door.Spawn), door.From + " -> " + door.Spawn);
            }
        }

        [Test]
        public void GoToRoundTripKeepsAgentsAndUnloadsTheOldSet()
        {
            var loader = new LocationLoader();
            loader.LoadedScene = "street";
            var party = new[]
            {
                new CarriedAgent { Id = "son", Token = 7 },
                new CarriedAgent { Id = "mother", Token = 3 }
            };
            loader.Party = party;
            string heard = null;
            float heardBlend = -1f;
            AmbienceHook.TransitionTo = (id, seconds) => { heard = id; heardBlend = seconds; };
            try
            {
                Assert.IsTrue(loader.HandOff("store", "store-door", 0.35f));
                Assert.AreEqual("street", loader.LoadedScene);
                Assert.AreEqual("store", loader.PreloadedScene);
                Assert.IsTrue(loader.PreloadReady);
                Assert.AreEqual(2, loader.ResidentCount);
                Assert.AreEqual("store", heard);
                Assert.AreEqual(0.35f, heardBlend);
                Assert.AreSame(party, loader.Party);
                Assert.IsTrue(loader.FinishHandOff());
                Assert.AreEqual("store", loader.LoadedScene);
                Assert.IsTrue(loader.PreviousUnloaded);
                Assert.IsFalse(loader.PreloadReady);
                Assert.AreEqual(1, loader.ResidentCount);
                Assert.AreEqual(7, loader.Party[0].Token);
                Assert.AreEqual("son", loader.Party[0].Id);

                Assert.IsTrue(loader.GoTo("street", "street-from-store", 0.35f));
                Assert.AreEqual("street", loader.LoadedScene);
                Assert.AreEqual(1, loader.ResidentCount);
                Assert.AreEqual("street", heard);
                Assert.AreEqual(7, loader.Party[0].Token);
                Assert.AreEqual(3, loader.Party[1].Token);
                Assert.AreSame(party, loader.Party);

                Assert.IsFalse(loader.GoTo("store", "missing-spawn", 0.2f));
                Assert.AreEqual("street", loader.LoadedScene);
                Assert.IsTrue(loader.GoTo("home", "home-door", 0.2f));
                Assert.AreEqual("home", loader.LoadedScene);
                Assert.AreEqual(7, loader.Party[0].Token);
            }
            finally
            {
                AmbienceHook.TransitionTo = null;
            }
        }
    }
}
