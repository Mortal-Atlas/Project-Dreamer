using System.Diagnostics;
using System.IO;
using DreamMachine.Wetware;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class SyntheticWetwareTests
    {
        [Test]
        public void SensoryDriveChangesRatesAndProducesSpikes()
        {
            var silent = new SyntheticWetware(128, 73);
            var stimulated = new SyntheticWetware(128, 73);
            int spikes = 0;
            for (int i = 0; i < 500; i++)
            {
                silent.Step(0f, 0f, 0f, 0f);
                stimulated.Step(0f, 1f, 0f, 0f);
                spikes += stimulated.SpikesLastStep;
            }
            Assert.That(silent.PopulationRate(1), Is.Zero);
            Assert.That(spikes, Is.GreaterThan(0));
            Assert.That(stimulated.PopulationRate(1), Is.GreaterThan(stimulated.PopulationRate(3)));
        }

        [Test]
        public void RewardModulationChangesLaterNetworkStateAndFrozenControlIgnoresIt()
        {
            var positive = new SyntheticWetware(128, 73);
            var negative = new SyntheticWetware(128, 73);
            var frozen = new SyntheticWetware(128, 73, false);
            Drive(positive, 100);
            Drive(negative, 100);
            Drive(frozen, 100);
            byte[] start = Capture(frozen);
            for (int i = 0; i < 10; i++)
            {
                positive.ApplyOutcome(1f);
                negative.ApplyOutcome(-1f);
                frozen.ApplyOutcome(1f);
            }
            Assert.That(Capture(frozen), Is.EqualTo(start));

            bool ratesDiverged = false;
            for (int i = 0; i < 200; i++)
            {
                Drive(positive, 1);
                Drive(negative, 1);
                ratesDiverged |= positive.PopulationRate(1) != negative.PopulationRate(1);
            }
            Assert.That(ratesDiverged, Is.True);
        }

        [Test]
        public void SaveLoadPreservesPendingSpikesAndSubsequentModulation()
        {
            var original = new SyntheticWetware(128, 73);
            for (int i = 0; i < 100 && original.SpikesLastStep == 0; i++)
                Drive(original, 1);
            Assert.That(original.SpikesLastStep, Is.GreaterThan(0));
            using var stream = new MemoryStream(Capture(original));
            using var reader = new BinaryReader(stream);
            var restored = SyntheticWetware.ReadCheckpoint(reader);
            Assert.That(restored.SpikesLastStep, Is.EqualTo(original.SpikesLastStep));

            Drive(original, 100);
            Drive(restored, 100);
            original.ApplyOutcome(0.8f);
            restored.ApplyOutcome(0.8f);
            Drive(original, 100);
            Drive(restored, 100);
            Assert.That(Capture(restored), Is.EqualTo(Capture(original)));
        }

        [Test]
        public void RejectsTruncatedCheckpoint()
        {
            byte[] data = Capture(new SyntheticWetware(32, 73));
            using var stream = new MemoryStream(data, 0, data.Length - 1);
            using var reader = new BinaryReader(stream);
            Assert.Throws<EndOfStreamException>(() => SyntheticWetware.ReadCheckpoint(reader));
        }

        [TestCase(128)]
        [TestCase(10_000)]
        [TestCase(100_000)]
        [Explicit("Single-network loaded CPU commissioning measurement")]
        public void LoadedNetworkThroughput(int neurons)
        {
            var network = new SyntheticWetware(neurons, 73);
            Drive(network, 200);
            var timer = Stopwatch.StartNew();
            long spikes = 0;
            for (int i = 0; i < 1000; i++)
            {
                Drive(network, 1);
                spikes += network.SpikesLastStep;
            }
            timer.Stop();
            TestContext.Out.WriteLine(
                $"cells={neurons} edges={network.Connections} steps=1000 wall_s={timer.Elapsed.TotalSeconds:F4} " +
                $"spikes={spikes} checkpoint_bytes={Capture(network).Length}");
            Assert.That(network.ElapsedMilliseconds, Is.EqualTo(1200));
            Assert.That(spikes, Is.GreaterThan(0));
        }

        static void Drive(SyntheticWetware network, int milliseconds)
        {
            for (int i = 0; i < milliseconds; i++)
                network.Step(0.62f, 0.93f, 0.78f, 0.55f);
        }

        static byte[] Capture(SyntheticWetware network)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            network.WriteCheckpoint(writer);
            return stream.ToArray();
        }
    }
}
