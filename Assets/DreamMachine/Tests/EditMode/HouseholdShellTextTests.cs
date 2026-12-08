using DreamMachine.Sim;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class HouseholdShellTextTests
    {
        [Test]
        public void OverviewDoesNotInventHygieneOrMood()
        {
            string text = HouseholdShellText.Overview("Arthur", "Squire", "Eat", 12f, 0.4f, 0.8f, 0.2f);
            StringAssert.Contains("Arthur", text);
            StringAssert.Contains("Hunger: 0.40", text);
            StringAssert.Contains("Hygiene: Not yet implemented", text);
            StringAssert.Contains("Mood: No data yet", text);
            StringAssert.Contains("Intention: No data yet", text);
        }

        [Test]
        public void MapMarksTheCityAsNotBuilt()
        {
            string text = HouseholdShellText.Map("street");
            StringAssert.Contains("Now: street", text);
            StringAssert.Contains("BattleSummoner city — Not built yet", text);
            StringAssert.Contains("home — implemented", text);
        }

        [Test]
        public void EmptyMemoriesAndDreamsStayEmpty()
        {
            StringAssert.Contains("No data yet", HouseholdShellText.Memories(null, 0));
            StringAssert.Contains("No retained memory available", HouseholdShellText.Memories(null, 0));
            StringAssert.Contains("Awaiting sleep", HouseholdShellText.Dreams(0, 0, "unavailable", true));
            StringAssert.Contains("External renderer disconnected", HouseholdShellText.Dreams(0, 0, "unavailable", false));
        }
    }
}
