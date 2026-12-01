using DreamMachine.Brain;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class BrainTemplateSmokeTests
    {
        [Test]
        public void SaturatedRegionGrowsAndOnlySleepPrunes()
        {
            var circuit = new RegionCircuit(RegionTemplate.Mushroom(), new NoConnectomeFile());
            Assert.IsFalse(circuit.ExternalPresent);
            Assert.AreEqual(32, circuit.Active);
            Assert.AreEqual(16, circuit.Spare);
            Assert.IsTrue(RegionCircuit.MotifLink(CircuitMotif.MushroomBody, 32, 0, 0));
            Assert.IsTrue(RegionCircuit.MotifLink(CircuitMotif.CentralComplex, 8, 1, 0));
            Assert.AreEqual(3, RegionTemplate.Heading().HeadingBin(3.2f));

            Assert.AreEqual(0, circuit.Prune(false));
            Assert.Greater(circuit.Weight(0), 0f);
            int pruned = circuit.Prune(true);
            Assert.Greater(pruned, 0);
            Assert.AreEqual(0f, circuit.Weight(0));

            for (int i = 0; i < 20; i++) circuit.Reinforce(1f);
            Assert.Greater(circuit.Active, 32);
            Assert.Less(circuit.Spare, 16);
            Assert.AreEqual(48, circuit.Active + circuit.Spare);
        }

        [Test]
        public void HabitFreezesAndRecallAppendsWithoutChangingTheTrueCode()
        {
            var habit = new HabitLoop { SituationId = 2, ActionId = 5 };
            habit.Reinforce(0.25f);
            habit.Reinforce(0.25f);
            habit.Reinforce(0.25f);
            Assert.IsFalse(habit.Frozen);
            habit.Reinforce(0.25f);
            Assert.IsTrue(habit.Frozen);
            float frozen = habit.Strength;
            habit.Reinforce(0.25f);
            Assert.AreEqual(frozen, habit.Strength);
            habit.Surprise(0.2f);
            Assert.IsTrue(habit.Frozen);
            habit.Surprise(0.5f);
            Assert.IsFalse(habit.Frozen);

            var gate = new LivedMemoryGate(null);
            Assert.IsTrue(gate.TryEncode(4, 3, new LowBitEncoding()));
            Assert.AreEqual(4, gate.At(0).TrueCode);
            Assert.AreEqual(5, gate.At(0).StoredCode);
            Assert.IsTrue(gate.TryRecall(0, 9));
            Assert.AreEqual(2, gate.Count);
            Assert.AreEqual(3, gate.At(0).Tick);
            Assert.AreEqual(4, gate.At(0).TrueCode);
            Assert.AreEqual(9, gate.At(1).Tick);
            Assert.AreEqual(0, gate.At(1).SourceIndex);
            Assert.AreEqual(2, gate.Library.Count);
            Assert.IsNotNull(gate.Library.GetOrNull("gate:0"));
            Assert.IsNotNull(gate.Library.GetOrNull("gate:1"));
        }
    }
}
