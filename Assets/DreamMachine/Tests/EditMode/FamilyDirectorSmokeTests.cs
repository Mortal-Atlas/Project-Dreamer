using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class FamilyDirectorSmokeTests
    {
        [Test]
        public void AnArgumentIsRepairedAndWarmthStaysHigh()
        {
            var home = PopulationConfig.CreateDefault();
            Assert.AreEqual(FamilySeats.Keys[FamilySeats.Father], home.People[0].Id);
            Assert.AreEqual(FamilySeats.Keys[FamilySeats.Daughter], home.People[3].Id);

            var director = new FamilyDirector();
            Assert.IsFalse(director.Schedule(1, DirectorEventKind.Argument, FamilySeats.Father, FamilySeats.Mother));
            for (int i = 0; i < FamilyDirector.WelcomeTicks; i++) director.Advance();
            Assert.IsTrue(director.Schedule(director.Tick + 1, DirectorEventKind.Argument, FamilySeats.Father, FamilySeats.Mother));
            director.Advance();
            int edge = director.Bonds.Index(FamilySeats.Father, FamilySeats.Mother);
            Assert.Greater(director.Bonds.Edges[edge].Conflict, 0f);
            Assert.GreaterOrEqual(director.Bonds.Edges[edge].Warmth, 0.65f);
            Assert.AreEqual(NpcScript.Arguing, director.ParentScript);
            Assert.AreEqual(DirectorEventKind.Repair, director.Queue.At(0).Kind);

            for (int i = 0; i < FamilyDirector.RepairDelay; i++) director.Advance();
            Assert.AreEqual(0f, director.Bonds.Edges[edge].Conflict);
            Assert.GreaterOrEqual(director.Bonds.Edges[edge].Warmth, 0.65f);
            Assert.AreEqual(NpcScript.Repairing, director.ParentScript);
            Assert.AreEqual(0, director.Queue.Count);
        }

        [Test]
        public void WelcomeDistressAndRestStayOpenAndEmpathyIsLogged()
        {
            var director = new FamilyDirector();
            Assert.AreEqual(FamilySeats.Mother, director.AttachmentParent);
            Assert.IsFalse(director.Schedule(1, DirectorEventKind.HardTask, FamilySeats.Father, FamilySeats.Son));
            director.Watch(DistressSign.Crying);
            Assert.IsTrue(director.Comforting);
            Assert.IsTrue(director.TasksBlocked);
            Assert.IsFalse(director.Schedule(2, DirectorEventKind.HardTask, FamilySeats.Mother, FamilySeats.Son));
            Assert.IsTrue(director.ChooseRest(FamilySeats.Son));
            Assert.IsTrue(director.RestOpen);

            director.NoteChild(FamilySeats.Son, DirectorEventKind.Distress, ChildAct.Approach, ChildAct.Approach);
            Assert.AreEqual(1, director.EmpathyMatches);
            Assert.AreEqual(ChildAct.Approach, director.TruthAt(0));

            int tick = director.Tick;
            director.Pause();
            director.Advance();
            Assert.AreEqual(tick, director.Tick);

            director.MarkDeath(FamilySeats.Father);
            Assert.IsTrue(director.GriefComfort);
            Assert.AreEqual(FamilySeats.Father, director.LineageWho);
            Assert.AreEqual(NpcScript.Comforting, director.ParentScript);
            Assert.AreEqual(DirectorEventKind.Grief, director.Queue.At(0).Kind);
        }
    }
}
