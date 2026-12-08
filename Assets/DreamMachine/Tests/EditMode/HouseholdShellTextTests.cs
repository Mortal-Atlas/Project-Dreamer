using DreamMachine.Sim;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class HouseholdShellTextTests
    {
        [Test]
        public void ClockUsesHoursAndMinutes()
        {
            Assert.AreEqual("Day 1 · 00:00", HouseholdShellText.Clock(0, 0f, 52f));
            Assert.AreEqual("Day 1 · 12:00", HouseholdShellText.Clock(0, 26f, 52f));
        }

        [Test]
        public void WindowMoveAndResizeStayInsideLimits()
        {
            HouseholdShellText.Move(0f, 0f, -40f, 80f, -20f, 20f, -10f, 10f, out float x, out float y);
            Assert.AreEqual(-20f, x);
            Assert.AreEqual(10f, y);
            HouseholdShellText.Resize(100f, 100f, -90f, 900f, 220f, 180f, 640f, 800f, out float w, out float h);
            Assert.AreEqual(220f, w);
            Assert.AreEqual(800f, h);
        }

        [Test]
        public void HeadingNamesThePersonAndDoesNotInventAFrame()
        {
            string line = HouseholdShellText.Heading("Arthur", "Left Eye — Live", 0, 0, 12, "live", "No retained memory available");
            StringAssert.Contains("Arthur — Left Eye — Live", line);
            StringAssert.Contains("no frame", line);
            StringAssert.Contains("No retained memory available", line);
            StringAssert.Contains("does not start an experiment", HouseholdShellText.Workstation("Practice"));
            Assert.AreEqual("Awaiting sleep", HouseholdShellText.VisualStatus(false, true, "", true));
            Assert.AreEqual("Dream generation queued", HouseholdShellText.VisualStatus(false, false, "queued", true));
            Assert.AreEqual("Rendering in progress", HouseholdShellText.VisualStatus(false, false, "progress", true));
            Assert.AreEqual("External renderer disconnected", HouseholdShellText.VisualStatus(false, false, "", false));
            Assert.AreEqual("Rendering failed", HouseholdShellText.VisualStatus(false, false, "failed", true));
            Assert.AreEqual("No retained memory available", HouseholdShellText.VisualStatus(false, false, "", true));
        }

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
