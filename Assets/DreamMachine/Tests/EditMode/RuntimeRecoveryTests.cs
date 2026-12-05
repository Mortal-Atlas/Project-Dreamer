using System.IO;
using DreamMachine.Body;
using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class RuntimeRecoveryTests
    {
        [Test]
        public void NewLifeStartsAtDayOneTickZeroWithNewbornLearnersAndEmptyMemories()
        {
            WorldSimulation sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, 7, restore: null);
            Assert.IsTrue(sim.EnableHouseholdLife());
            Assert.AreEqual(0, sim.DayIndex);
            Assert.AreEqual(0, sim.TickCount);
            Assert.AreEqual(0f, sim.SimSeconds);
            Assert.IsFalse(sim.IsNight);

            SimChild arthur = sim.Find("son");
            SimChild alice = sim.Find("daughter");
            Assert.IsNotNull(arthur);
            Assert.IsNotNull(alice);
            Assert.AreEqual(0f, arthur.Body.AgeDays);
            Assert.AreEqual(0f, alice.Body.AgeDays);
            Assert.AreEqual(0, arthur.State.Library.Count);
            Assert.AreEqual(0, alice.State.Library.Count);
            Assert.AreEqual(MotorStage.Lie, sim.Skeleton.Walkers[FamilySeats.Son].Stage);
            Assert.AreEqual(MotorStage.Lie, sim.Skeleton.Walkers[FamilySeats.Daughter].Stage);
            Assert.Less(BodyGrowth.HeightFraction(arthur.Body.AgeDays), 0.32f);
        }

        [Test]
        public void ExternalPhysicalFeedbackGovernsLearningConsolidationAndCheckpointRoundTrip()
        {
            WorldSimulation sim = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Laptop, 7, restore: null);
            Assert.IsTrue(sim.EnableHouseholdLife());

            var arthurWalker = sim.Skeleton.Walkers[FamilySeats.Son];
            var aliceWalker = sim.Skeleton.Walkers[FamilySeats.Daughter];
            arthurWalker.UseExternalPhysicalFeedback = true;
            aliceWalker.UseExternalPhysicalFeedback = true;

            // Without physical feedback, ticking awake should NOT grant fake timer milestones.
            sim.RunTicks(80);
            Assert.AreEqual(MotorStage.Lie, arthurWalker.Stage);
            Assert.AreEqual(0, arthurWalker.PhysicalAttempts);

            // Feed real measured physical attempts showing decreasing error after observing Merlin.
            float[] merlinPose = new float[JointNames.Count];
            merlinPose[JointNames.LeftShoulder] = 0.25f;
            merlinPose[JointNames.RightShoulder] = -0.20f;

            float[] errors = { 0.72f, 0.54f, 0.36f, 0.22f, 0.14f };
            for (int i = 0; i < errors.Length; i++)
            {
                sim.RunTicks(10);
                sim.RecordPhysicalLearningOutcome("son", "roll-posture", "Ball", errors[i], 0.35f,
                    stable: true, observedMentor: true, succeeded: errors[i] < 0.55f, observedExternalPose: merlinPose);
                sim.RecordPhysicalLearningOutcome("daughter", "reach-posture", "Wooden blocks", errors[i] + 0.04f, 0.40f,
                    stable: true, observedMentor: true, succeeded: errors[i] < 0.55f, observedExternalPose: merlinPose);
            }

            SimChild arthur = sim.Find("son");
            SimChild alice = sim.Find("daughter");

            // Verify measurable improvement and all three libraries populated (append-only).
            Assert.AreEqual(errors.Length, arthurWalker.PhysicalAttempts);
            Assert.Greater(arthurWalker.PhysicalSuccesses, 0);
            Assert.Less(arthurWalker.LastAttemptError, arthurWalker.InitialAttemptError);
            Assert.GreaterOrEqual((int)arthurWalker.Stage, (int)MotorStage.Roll);
            Assert.Greater(arthur.State.Library.Count, 0);
            Assert.Greater(arthur.State.Library.AppendixCount, arthur.State.Library.Count);
            Assert.IsNotNull(arthur.State.Library.GetOrNull("hyp:roll-posture"));
            Assert.IsNotNull(arthur.State.Library.GetOrNull("skill:roll-posture"));
            Assert.IsNotNull(alice.State.Library.GetOrNull("skill:reach-posture"));

            // Verify overnight consolidation tightens noise and appends consolidation memory.
            float noiseBeforeNight = arthurWalker.ExplorationNoise;
            int appendicesBeforeNight = arthur.State.Library.AppendixCount;
            sim.ConsolidateNightLearning();
            Assert.AreEqual(1, arthurWalker.ConsolidatedDays);
            Assert.Less(arthurWalker.ExplorationNoise, noiseBeforeNight);
            Assert.Greater(arthur.State.Library.AppendixCount, appendicesBeforeNight);
            Assert.IsNotNull(arthur.State.Library.GetOrNull("sleep:consolidation"));

            // Verify checkpoint round-trip preserves Day, Tick, Library III, and Walker stage.
            string tempPath = Path.Combine(Path.GetTempPath(), "dreamer_recovery_test_" + System.Guid.NewGuid().ToString("N") + ".checkpoint");
            try
            {
                sim.SaveCheckpoint(tempPath);
                WorldSimulation restored = WorldSimulation.LoadCheckpoint(tempPath);
                Assert.IsNotNull(restored);
                Assert.AreEqual(sim.TickCount, restored.TickCount);
                Assert.AreEqual(arthurWalker.Stage, restored.Skeleton.Walkers[FamilySeats.Son].Stage);
                Assert.AreEqual(arthur.State.Library.Count, restored.Find("son").State.Library.Count);
                Assert.AreEqual(arthur.State.Library.AppendixCount, restored.Find("son").State.Library.AppendixCount);
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }
        }
    }
}
