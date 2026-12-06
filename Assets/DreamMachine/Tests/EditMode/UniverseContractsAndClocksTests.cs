using System;
using System.Collections.Generic;
using System.IO;
using DreamMachine.Universe;
using DreamMachine.Util;
using DreamMachine.Wetware;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class UniverseContractsAndClocksTests
    {
        [Test]
        public void SyntheticWetwareCrossesInt32MillisecondBoundaryWithoutOverflowAndReadsLegacyV1Checkpoints()
        {
            var net = new SyntheticWetware(64, seed: 41, plastic: true);
            for (int i = 0; i < 30; i++) net.Step(0.8f, 0.7f, 0.6f, 0.5f);

            // Rewrite clock cleanly as a valid V2 payload near Int32.MaxValue (approx 24.86 simulated days)
            // without altering neuron/weight invariants, then step across the 32-bit boundary.
            byte[] baselineBytes;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                net.WriteCheckpoint(w);
                baselineBytes = ms.ToArray();
            }

            long nearOverflowMs = (long)int.MaxValue - 5L;
            byte[] modifiedV2 = RewriteSyntheticWetwareClock(baselineBytes, targetVersion: 2, elapsedMs: nearOverflowMs, sourceVersion: 2);
            SyntheticWetware nearOverflow;
            using (var ms = new MemoryStream(modifiedV2, writable: false))
            using (var r = new BinaryReader(ms))
            {
                nearOverflow = SyntheticWetware.ReadCheckpoint(r);
            }
            Assert.AreEqual(nearOverflowMs, nearOverflow.ElapsedMilliseconds);

            for (int step = 0; step < 20; step++)
                nearOverflow.Step(0.8f, 0.7f, 0.6f, 0.5f);

            Assert.AreEqual((long)int.MaxValue + 15L, nearOverflow.ElapsedMilliseconds);
            Assert.DoesNotThrow(() => nearOverflow.ApplyOutcome(0.4f));

            // Round-trip the post-overflow > Int32.MaxValue V2 binary checkpoint cleanly.
            byte[] postOverflowBytes;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                nearOverflow.WriteCheckpoint(w);
                postOverflowBytes = ms.ToArray();
            }
            using (var ms = new MemoryStream(postOverflowBytes, writable: false))
            using (var r = new BinaryReader(ms))
            {
                SyntheticWetware restored = SyntheticWetware.ReadCheckpoint(r);
                Assert.AreEqual((long)int.MaxValue + 15L, restored.ElapsedMilliseconds);
            }

            // Verify legacy V1 (32-bit Int32) binary checkpoint migration succeeds cleanly.
            byte[] legacyV1 = RewriteSyntheticWetwareClock(baselineBytes, targetVersion: 1, elapsedMs: 30L, sourceVersion: 2);
            using (var ms = new MemoryStream(legacyV1, writable: false))
            using (var r = new BinaryReader(ms))
            {
                SyntheticWetware restoredLegacy = SyntheticWetware.ReadCheckpoint(r);
                Assert.AreEqual(30L, restoredLegacy.ElapsedMilliseconds);
            }
        }

        [Test]
        public void UniverseClockSupportsMultiDecadeLifetimePartialCreditsAndBranchForkIsolation()
        {
            var clockA = new UniverseClock("main-timeline");
            var clockB = new UniverseClock("main-timeline");

            // Partial time credit equivalence: 2 * 0.025s == 0.05s fixed step.
            Assert.AreEqual(0, clockA.Advance(0.025, 0.01));
            Assert.AreEqual(1, clockA.Advance(0.025, 0.01));
            Assert.AreEqual(1, clockB.Advance(0.05, 0.02));
            Assert.AreEqual(clockB.TickIndex, clockA.TickIndex);
            Assert.AreEqual(clockB.CoordinateMilliseconds, clockA.CoordinateMilliseconds);

            // Advance 20 simulated years (far beyond signed 32-bit milliseconds ~24.86 days).
            long ticksInTwentyYears = 20L * UniverseClock.DaysPerYear * UniverseClock.SecondsPerDay * 20L;
            clockA.AdvanceSteps(ticksInTwentyYears, wallDeltaSeconds: 1.5);
            Assert.Greater(clockA.CoordinateMilliseconds, (long)int.MaxValue * 200L);
            Assert.AreEqual(20.0, clockA.CoordinateYears, 0.01);

            // Counterfactual branch fork isolates parent from child.
            UniverseClock fork = clockA.Fork("what-if-amplifier");
            long parentTickBefore = clockA.TickIndex;
            fork.AdvanceSteps(500);
            Assert.AreEqual(parentTickBefore, clockA.TickIndex);
            Assert.AreEqual(parentTickBefore + 500, fork.TickIndex);
            Assert.AreEqual("main-timeline", fork.ParentBranchId);
            Assert.AreEqual(parentTickBefore, fork.ForkedAtTick);

            UniverseClock restoredFork = UniverseClock.FromData(fork.ToData());
            Assert.AreEqual(fork.CoordinateMilliseconds, restoredFork.CoordinateMilliseconds);
            Assert.AreEqual("what-if-amplifier", restoredFork.BranchId);
            Assert.AreEqual("main-timeline", restoredFork.ParentBranchId);
        }

        [Test]
        public void FunctionalObjectHidesInternalFaultsFromLearnersAndWorldStateRoundTrips()
        {
            var world = new UniverseWorldState { WorldId = "festival-test" };
            world.Locations.Add(new UniverseLocation
            {
                Id = "stage-pavilion",
                Name = "University Festival Pavilion",
                Domain = "festival",
                Ambient = new AmbientConditions { TemperatureC = 17.5f, Illumination = 0.72f, AmbientNoiseDb = 58f, Weather = "breezy" }
            });

            var amp = new FunctionalObject
            {
                Id = "stage-amp-01",
                Name = "Stage PA Amplifier",
                Category = "audio-equipment",
                LocationId = "stage-pavilion",
                OwnerEntityId = "festival-crew",
                MassKg = 14.5f
            };
            amp.Components.Add(new ComponentState
            {
                ComponentId = "preamp",
                Kind = "analog-preamp",
                Operational = false,
                InternalFaultCode = "blown-coupling-capacitor",
                ObservableIndicators = { ["powerLed"] = "green", ["outputAudio"] = "hum-no-signal" }
            });
            amp.Links.Add(new ComponentLink { FromComponentId = "psu", ToComponentId = "preamp", SignalKind = "power-24v", Conducting = true });
            world.Objects.Add(amp);

            // Verify learners cannot see hidden InternalFaultCode via ObservableSummary or ReadObservableIndicators.
            Dictionary<string, string> surface = amp.ObservableSummary();
            foreach (var pair in surface)
            {
                Assert.IsFalse(pair.Key.Contains("Fault", StringComparison.OrdinalIgnoreCase));
                Assert.IsFalse(pair.Value.Contains("blown-coupling-capacitor", StringComparison.OrdinalIgnoreCase));
            }
            Dictionary<string, string> compObs = amp.FindComponent("preamp").ReadObservableIndicators();
            Assert.AreEqual("hum-no-signal", compObs["outputAudio"]);

            world.Relationships.Add(new SocialRelationship { EntityA = "son", EntityB = "daughter", Role = "festival-peers", Trust = 0.65f, Familiarity = 0.40f });
            world.Institutions.Add(new SocialInstitution { Id = "music-club", Name = "Campus Music Guild", Kind = "club", LocationId = "stage-pavilion", MemberIds = { "daughter" } });
            var dom = new IndividualTimeDomains { EntityId = "son", BirthCoordinateMs = 0L };
            dom.AdvanceLocal(1000L * 60L);
            world.TimeDomains.Add(dom);
            world.Schedules.Add(new SubsystemScheduleContract { SubsystemId = "universe-clock", StepResolutionSeconds = 0.05, AllowAdaptiveMultirate = false });
            world.AppendEvent("stage-pavilion", "director", "stage-amp-01", "equipment-deployed", WorldEventProvenance.ScheduledEvent, "Amplifier placed on stage.");

            string json = MiniJson.Stringify(world.ToData());
            UniverseWorldState restored = UniverseWorldState.FromData(MiniJson.AsObject(MiniJson.Parse(json)));

            Assert.AreEqual("festival-test", restored.WorldId);
            Assert.AreEqual(1, restored.Locations.Count);
            Assert.AreEqual(1, restored.Objects.Count);
            Assert.AreEqual("blown-coupling-capacitor", restored.FindObject("stage-amp-01").FindComponent("preamp").InternalFaultCode);
            Assert.AreEqual("hum-no-signal", restored.FindObject("stage-amp-01").ObservableSummary()["preamp.outputAudio"]);
            Assert.AreEqual(1, restored.EventLedger.Count);
            Assert.AreEqual(1L, restored.EventLedger[0].EventId);
        }

        static byte[] RewriteSyntheticWetwareClock(byte[] bytes, int targetVersion, long elapsedMs, int sourceVersion)
        {
            using var src = new MemoryStream(bytes, writable: false);
            using var r = new BinaryReader(src);
            using var dst = new MemoryStream();
            using var w = new BinaryWriter(dst);

            int ver = r.ReadInt32();
            Assert.AreEqual(sourceVersion, ver);
            int neurons = r.ReadInt32();
            int seed = r.ReadInt32();
            bool plastic = r.ReadBoolean();
            long origElapsed = sourceVersion >= 2 ? r.ReadInt64() : r.ReadInt32();
            int prevCount = r.ReadInt32();

            w.Write(targetVersion);
            w.Write(neurons);
            w.Write(seed);
            w.Write(plastic);
            if (targetVersion >= 2) w.Write(elapsedMs);
            else w.Write((int)elapsedMs);
            w.Write(prevCount);

            for (int i = 0; i < prevCount; i++) w.Write(r.ReadInt32());
            for (int n = 0; n < neurons; n++)
            {
                w.Write(r.ReadSingle());
                w.Write(r.ReadSingle());
                w.Write(r.ReadSingle());
                w.Write(r.ReadByte());
            }
            int connections = neurons * 8;
            for (int e = 0; e < connections; e++)
            {
                w.Write(r.ReadSingle());
                w.Write(r.ReadSingle());
                long origArrival = sourceVersion >= 2 ? r.ReadInt64() : r.ReadInt32();
                long scaledArrival = origElapsed == elapsedMs ? origArrival : Math.Max(0L, elapsedMs - (origElapsed - origArrival));
                if (targetVersion >= 2) w.Write(scaledArrival);
                else w.Write((int)scaledArrival);
            }
            return dst.ToArray();
        }
    }
}
