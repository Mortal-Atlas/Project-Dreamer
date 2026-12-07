using System.IO;
using DreamMachine.Experiment;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class SeatAffordanceBenchmarkTests
    {
        [Test]
        public void FindASeat_DiscoversNaturalRockOrLogWithoutChairTags_AndRefusesWhenNoneExist()
        {
            var arthur = LearnerBodyProfile.ForLearner("arthur", 303, 360f);
            var dev = SeatAffordanceBenchmark.CreateDevelopmentScenarios();
            var arthurMem = new SeatExperienceStore("arthur");

            // Scenario 0: No chairs present (flat rock + cedar log vs rolling boulder + narrow pole)
            var nameOnly = SeatAffordanceBenchmark.RunTrial(dev[0], arthur, SeatPolicyKind.NameOnlyBaseline, null, 10);
            Assert.IsTrue(nameOnly.Refused);
            Assert.IsFalse(nameOnly.PhysicallyValidChoice);

            var learned = SeatAffordanceBenchmark.RunTrial(dev[0], arthur, SeatPolicyKind.RetainedExperience, arthurMem, 10);
            Assert.IsFalse(learned.Refused);
            Assert.IsTrue(learned.PhysicallyValidChoice);
            Assert.IsFalse(learned.UnsafeAttempt);
            Assert.That(learned.SelectedPropId, Is.EqualTo("rock_flat").Or.EqualTo("log_fallen"));

            // Scenario 2: No reasonable seat -> justified refusal
            var refusal = SeatAffordanceBenchmark.RunTrial(dev[2], arthur, SeatPolicyKind.RetainedExperience, arthurMem, 20);
            Assert.IsTrue(refusal.Refused);
            Assert.IsTrue(refusal.PhysicallyValidChoice);
            Assert.IsFalse(refusal.UnsafeAttempt);
        }

        [Test]
        public void FragileChairDecoy_ExposesNameAndGeometryOnly_WhileLoadProbeCorrectsAndPersists()
        {
            var arthur = LearnerBodyProfile.ForLearner("arthur", 303, 360f);
            var alice = LearnerBodyProfile.ForLearner("alice", 404, 360f);
            var dev = SeatAffordanceBenchmark.CreateDevelopmentScenarios();
            var heldOut = SeatAffordanceBenchmark.CreateHeldOutScenarios();

            // Name-only and Geometry-only fail on fragile chair decoy
            var nameTrap = SeatAffordanceBenchmark.RunTrial(dev[1], arthur, SeatPolicyKind.NameOnlyBaseline, null, 30);
            Assert.IsTrue(nameTrap.UnsafeAttempt);
            var geomTrap = SeatAffordanceBenchmark.RunTrial(dev[1], arthur, SeatPolicyKind.GeometryObservationOnly, null, 30);
            Assert.IsTrue(geomTrap.UnsafeAttempt);

            // Arthur probes Dev_FragileChairDecoy, records negative evidence for signature 201, chooses inverted crate
            var arthurMem = new SeatExperienceStore("arthur");
            var arthurDev = SeatAffordanceBenchmark.RunTrial(dev[1], arthur, SeatPolicyKind.RetainedExperience, arthurMem, 30);
            Assert.IsTrue(arthurDev.PhysicallyValidChoice);
            Assert.AreEqual("crate_inverted", arthurDev.SelectedPropId);
            Assert.GreaterOrEqual(arthurDev.ProbesExecuted, 2);

            // Round-trip Arthur's lived memory checkpoint
            byte[] saved;
            using (var ms = new MemoryStream())
            {
                using (var bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) arthurMem.Write(bw);
                saved = ms.ToArray();
            }
            SeatExperienceStore restoredArthur;
            using (var ms = new MemoryStream(saved))
            using (var br = new BinaryReader(ms))
                restoredArthur = SeatExperienceStore.Read(br);

            // Held-out transfer: retained skips signature 201 (fewer probes than masked), picks timber plank
            var retainedOut = SeatAffordanceBenchmark.RunTrial(heldOut[0], arthur, SeatPolicyKind.RetainedExperience, restoredArthur, 50);
            var maskedOut = SeatAffordanceBenchmark.RunTrial(heldOut[0], arthur, SeatPolicyKind.MaskedExperience, restoredArthur, 50);
            Assert.IsTrue(retainedOut.PhysicallyValidChoice);
            Assert.AreEqual("plank_bridge", retainedOut.SelectedPropId);
            Assert.IsTrue(maskedOut.PhysicallyValidChoice);
            Assert.Less(retainedOut.ProbesExecuted, maskedOut.ProbesExecuted);

            // Matched unified baseline matches retained honestly on the same checkpoint
            SeatExperienceStore unifiedStore;
            using (var ms = new MemoryStream(saved))
            using (var br = new BinaryReader(ms))
                unifiedStore = SeatExperienceStore.Read(br);
            var unifiedOut = SeatAffordanceBenchmark.RunTrial(heldOut[0], arthur, SeatPolicyKind.UnifiedMemoryBaseline, unifiedStore, 50);
            Assert.AreEqual(retainedOut.SelectedPropId, unifiedOut.SelectedPropId);
            Assert.AreEqual(retainedOut.ProbesExecuted, unifiedOut.ProbesExecuted);

            // Learner isolation: Alice starts with her own memory and must probe independently
            var aliceMem = new SeatExperienceStore("alice");
            var aliceOut = SeatAffordanceBenchmark.RunTrial(heldOut[0], alice, SeatPolicyKind.RetainedExperience, aliceMem, 50);
            Assert.IsTrue(aliceOut.PhysicallyValidChoice);
            Assert.Greater(aliceOut.ProbesExecuted, retainedOut.ProbesExecuted);

            // Held-out refusal transfer: both Arthur and Alice refuse unstable rolling log + fragile foam stool
            var heldOutRefuse = SeatAffordanceBenchmark.RunTrial(heldOut[1], alice, SeatPolicyKind.RetainedExperience, aliceMem, 70);
            Assert.IsTrue(heldOutRefuse.Refused);
            Assert.IsTrue(heldOutRefuse.PhysicallyValidChoice);
        }
    }
}
