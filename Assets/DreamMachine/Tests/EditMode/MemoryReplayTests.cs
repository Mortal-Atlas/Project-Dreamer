using DreamMachine.Brain;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class MemoryReplayTests
    {
        [Test]
        public void ReplayFindsAPinAndDoesNotChangeTheMind()
        {
            var mind = new BoundedMind(2);
            const int person = 2;
            const int holiday = 4;
            const int what = 1001;
            const int tick = 50;
            Assert.IsTrue(mind.Pin(person, what, tick, 0.9f, 3, holiday));
            for (int i = 0; i < BoundedMind.TrueSlots + 1; i++)
                mind.Record(person, 20 + i, 1000 + i, 0.2f, 0, i);
            long before = mind.BytesUsed;
            int hash = MemoryReplayIndex.ContentHash(mind);
            var index = new MemoryReplayIndex();
            var filter = ReplayFilter.Any();
            filter.Person = person;
            filter.Holiday = holiday;
            filter.PinnedOnly = true;
            Assert.IsTrue(index.Find(mind, filter, out ReplayHit hit));
            Assert.AreEqual(what, hit.What);
            Assert.AreEqual(person, hit.Who);
            Assert.IsTrue(hit.Pinned);
            Assert.IsFalse(hit.Hazy);
            int laterWhat = 20 + BoundedMind.TrueSlots;
            int laterTick = 1000 + BoundedMind.TrueSlots;
            Assert.IsTrue(index.TryRequest(mind, laterWhat, laterTick, out ReplayRequest request));
            Assert.IsTrue(request.Found);
            Assert.Greater(request.CheckpointTick, 0);
            Assert.LessOrEqual(request.CheckpointTick, laterTick);
            Assert.AreEqual(laterTick, request.ToTick);
            Assert.AreEqual(laterWhat, request.RememberedWhat);
            Assert.IsTrue(index.Bookmark(2, tick));
            Assert.AreEqual(before, mind.BytesUsed);
            Assert.AreEqual(hash, MemoryReplayIndex.ContentHash(mind));
        }
    }
}
