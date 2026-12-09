using NUnit.Framework;
using DreamMachine.Social;

namespace DreamMachine.Tests.EditMode
{
    public class WorldTravelNavigationTests
    {
        [Test]
        public void DoorwayRouting_GuidesIndoorCharacterThroughOpenSouthDoorwayWithoutHittingWall()
        {
            // Starting far west inside the living room, heading to Grocery Store (16, -24).
            HouseholdNavigationMath.PlanDoorwayWaypoint(-2.8f, 1.2f, 16f, -24f, allowSouthDoor: true, out float wpX, out float wpZ);
            Assert.AreEqual(HouseholdNavigationMath.DoorCenterX, wpX, 1e-3f);
            Assert.Greater(wpZ, HouseholdNavigationMath.DoorWallZ);

            // Once aligned in front of the doorway, routes straight through past the outdoor threshold.
            HouseholdNavigationMath.PlanDoorwayWaypoint(HouseholdNavigationMath.DoorCenterX, -1.55f, 16f, -24f, allowSouthDoor: true, out wpX, out wpZ);
            Assert.AreEqual(HouseholdNavigationMath.DoorCenterX, wpX, 1e-3f);
            Assert.Less(wpZ, HouseholdNavigationMath.OutdoorThresholdZ);

            // Once outdoors, proceeds directly toward the destination.
            HouseholdNavigationMath.PlanDoorwayWaypoint(HouseholdNavigationMath.DoorCenterX, -4.0f, 16f, -24f, allowSouthDoor: true, out wpX, out wpZ);
            Assert.AreEqual(16f, wpX, 1e-3f);
            Assert.AreEqual(-24f, wpZ, 1e-3f);
        }

        [Test]
        public void OutdoorMovement_NeverSnapsCharacterBackIndoorsWhenLeavingHouseholdBounds()
        {
            // Previously, stepping outside z < -2.65 and moving horizontally to x = 14.5 or x = -14.5
            // snapped characters back to z = -2.05 and x in [-3.75, 3.75]. Verify that is completely fixed.
            HouseholdNavigationMath.ClampMovementPreservingOutdoorFreedom(
                prevX: 0.2f, prevZ: -5.0f,
                candX: 16.0f, candZ: -24.0f,
                allowSouthDoor: true,
                southTravelLimit: HouseholdNavigationMath.WorldMinZ,
                out float resX, out float resZ);

            Assert.AreEqual(16.0f, resX, 1e-3f);
            Assert.AreEqual(-24.0f, resZ, 1e-3f);

            // Also verify west side (Playground at -16, -24) works cleanly.
            HouseholdNavigationMath.ClampMovementPreservingOutdoorFreedom(
                prevX: -2.0f, prevZ: -8.0f,
                candX: -16.0f, candZ: -24.0f,
                allowSouthDoor: false,
                southTravelLimit: HouseholdNavigationMath.WorldMinZ,
                out resX, out resZ);

            Assert.AreEqual(-16.0f, resX, 1e-3f);
            Assert.AreEqual(-24.0f, resZ, 1e-3f);
        }

        [Test]
        public void WorldLocationRegistry_TracksRealAccessibilityAndHonestVisitedState()
        {
            var reg = new WorldLocationRegistry();
            var home = reg.Find("home");
            var store = reg.Find("store");
            var playground = reg.Find("playground");
            var library = reg.Find("library");
            var school = reg.Find("school");
            var beach = reg.Find("beach");

            Assert.IsNotNull(home);
            Assert.IsTrue(home.VisitedInGameplay);
            Assert.IsNotNull(store);
            Assert.IsFalse(store.VisitedInGameplay);
            Assert.IsTrue(store.HasFunctionalEnvironment);
            Assert.IsNotNull(playground);
            Assert.IsNotNull(library);
            Assert.IsNotNull(school);
            Assert.IsNotNull(beach);
            Assert.AreEqual(LocationAvailability.Unfinished, beach.Status);
            Assert.IsFalse(beach.HasFunctionalEnvironment);

            reg.MarkVisited("store");
            Assert.IsTrue(store.VisitedInGameplay);
            Assert.AreEqual(LocationAvailability.Loaded, store.Status);
        }

        [Test]
        public void TownActivityDirector_ExecutesGroceryPlaygroundLibrarySchoolAndReturnHomeWithLibraryIIIMemories()
        {
            var sim = DreamMachine.Sim.WorldSimulation.Create(PopulationConfig.CreateDefault(), DreamMachine.Sim.QualityPreset.Laptop, 7);
            var child = sim.Children[0];
            float initialWalkDist = child.State.Walker.BestDistance;
            var dir = new TownActivityDirector();

            Assert.IsTrue(dir.TryPerformDestinationActivity(sim, "store", "Merlin", child, minTickInterval: 0));
            Assert.AreEqual(3, dir.Inventory.GroceriesCarried);
            Assert.IsTrue(dir.TryPerformDestinationActivity(sim, "playground", "Merlin", child, minTickInterval: 0));
            Assert.IsTrue(dir.TryPerformDestinationActivity(sim, "library", "Merlin", child, minTickInterval: 0));
            Assert.IsTrue(dir.TryPerformDestinationActivity(sim, "school", "Merlin", child, minTickInterval: 0));
            Assert.IsTrue(dir.TryPerformDestinationActivity(sim, "town_center", "Merlin", child, minTickInterval: 0));

            int beforePantry = dir.Inventory.HomePantryStock;
            Assert.IsTrue(dir.TryPerformDestinationActivity(sim, "home", "Merlin", child, minTickInterval: 0));
            Assert.AreEqual(0, dir.Inventory.GroceriesCarried);
            Assert.AreEqual(beforePantry + 3, dir.Inventory.HomePantryStock);
            Assert.AreEqual(1, dir.Inventory.TotalGroceryTripsCompleted);

            // Verify memories entered Library III with proper provenance and zero unearned motor competence.
            Assert.GreaterOrEqual(child.State.Library.Count, 6);
            Assert.AreEqual(initialWalkDist, child.State.Walker.BestDistance, 1e-6f);
        }
    }
}
