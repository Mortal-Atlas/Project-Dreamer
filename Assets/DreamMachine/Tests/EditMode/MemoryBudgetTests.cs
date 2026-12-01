using DreamMachine.Brain;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class MemoryBudgetTests
    {
        [Test]
        public void EightyYearsStayUnderTheCapAndKeepPinnedMemory()
        {
            var world = new MemoryWorld();
            Assert.AreEqual(50L * 1024L * 1024L, world.Budget.MindCapBytes);
            Assert.AreEqual(100L * 1024L * 1024L * 1024L, world.Budget.WorldCapBytes);
            const int stove = 1001;
            const int face = 1002;
            const int pinTick = 1;
            Assert.IsTrue(world.Minds[2].Pin(stove, pinTick, 1f));
            Assert.IsTrue(world.Minds[3].Pin(face, pinTick, 1f));
            long priors = world.Minds[2].LibraryOneBytes;
            Assert.IsTrue(world.Books.Add(11, 42));
            Assert.IsTrue(world.Minds[2].Annotate(11, 7));
            Assert.IsTrue(world.Minds[3].Annotate(11, 8));
            Assert.AreEqual(1, world.Books.Count);

            int days = 80 * MemoryWorld.DaysPerYear;
            for (int day = 0; day < days; day++)
            {
                world.LiveDay(day);
                for (int m = 0; m < MemoryWorld.FamilySize; m++)
                    Assert.LessOrEqual(world.Minds[m].BytesUsed, world.Budget.MindCapBytes);
                Assert.LessOrEqual(world.BytesUsed, world.Budget.WorldCapBytes);
            }

            Assert.AreEqual(priors, world.Minds[2].LibraryOneBytes);
            Assert.AreEqual(world.Minds[2].LibraryTwoBytes, world.Minds[0].LibraryTwoBytes);
            Assert.IsTrue(world.Minds[2].HasPin(stove, pinTick));
            Assert.IsTrue(world.Minds[3].HasPin(face, pinTick));
            Assert.AreEqual(1, world.Books.Count);
        }

        [Test]
        public void AFullHabitStoreParksTheWeakestAndStressBringsItBack()
        {
            var mind = new BoundedMind(1);
            for (int i = 1; i <= HabitCabinet.ActiveSlots; i++)
                Assert.IsTrue(mind.Habits.Learn(i, 1, 0.05f * i));
            Assert.IsTrue(mind.Habits.Learn(100, 1, 0.9f));
            Assert.IsFalse(mind.Habits.Contains(1));
            Assert.IsTrue(mind.Habits.DormantContains(1));
            Assert.IsFalse(mind.Habits.ReviveUnderStress(0.2f));
            Assert.IsTrue(mind.Habits.ReviveUnderStress(0.9f));
            Assert.IsTrue(mind.Habits.Contains(1));
            Assert.IsFalse(mind.Habits.DormantContains(1));
        }
    }
}
