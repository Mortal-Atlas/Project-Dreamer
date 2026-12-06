using DreamMachine.Body;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class EmbodimentLearningTests
    {
        [Test]
        public void NonAdjacentPairsAreTheOnlyOverlapCandidates()
        {
            Assert.Greater(BodyClearance.PairCount, 0);
            for (int i = 0; i < BodyClearance.PairCount; i++)
                Assert.IsFalse(BodyClearance.Adjacent(BodyClearance.PairA[i], BodyClearance.PairB[i]));
            Assert.IsTrue(BodyClearance.Adjacent((int)ProceduralBone.Spine, (int)ProceduralBone.Pelvis));
            Assert.IsFalse(BodyClearance.Adjacent((int)ProceduralBone.Head, (int)ProceduralBone.LeftThigh));

            var motor = new ProceduralMotor(4);
            Assert.AreEqual(0, BodyClearance.CountOverlaps(motor));
            motor.Target[(int)ProceduralBone.LeftUpperArm] = -0.2f;
            motor.Target[(int)ProceduralBone.LeftForearm] = 1.5f;
            motor.Target[(int)ProceduralBone.LeftThigh] = 2f;
            motor.Target[(int)ProceduralBone.LeftShin] = 1.5f;
            for (int i = 0; i < ProceduralRig.BoneCount; i++) motor.Angle[i] = motor.Target[i];
            motor.Refresh();
            Assert.Greater(BodyClearance.CountOverlaps(motor), 0);
            motor.SnapToTargets();
            Assert.AreEqual(0, BodyClearance.CountOverlaps(motor));
        }

        [Test]
        public void NewbornStartsUntrainedAndPracticeOpensAMilestone()
        {
            var baby = new FamilyWalker();
            baby.AddLocomotionComponents();
            baby.Step(1f, 0.05f, 0.2f, true, 1f, 0f);
            Assert.AreEqual(MotorStage.Lie, baby.Stage);
            Assert.AreEqual(baby.ShownStage, baby.Pose.Stage);
            Assert.IsFalse(baby.Pose.Scripted);
            Assert.IsFalse(baby.Pose.Traveling);
            Assert.Less(baby.Pose.HeightScale, 0.32f);
            Assert.Greater(baby.Pose.Hesitation, 0.2f);
            float before = baby.RollSkill;
            baby.PracticeContact(1f);
            baby.PracticeContact(1f);
            baby.PracticeContact(1f);
            Assert.Greater(baby.RollSkill, before);
            Assert.AreEqual(MotorStage.Roll, baby.Stage);
            Assert.GreaterOrEqual(baby.RollAge, 0f);
            baby.Step(1f, 0.05f, 0.4f, true, 1f, 0f);
            Assert.AreEqual(baby.ShownStage, baby.Pose.Stage);

            var later = new FamilyWalker();
            later.AddLocomotionComponents();
            later.ResumeLivedAge(300f);
            later.Step(300f, 0.05f, 1f, true, 0f, 1f);
            Assert.AreEqual(later.ShownStage, later.Pose.Stage);
            Assert.Greater(later.Pose.HeightScale, baby.Pose.HeightScale);
            Assert.Less(later.Pose.HeightScale, 0.7f);
            Assert.AreNotEqual(MotorStage.Walk, later.Pose.Stage);
            Assert.Less(BodyGrowth.MassScale(baby.Pose.HeightScale), BodyGrowth.MassScale(later.Pose.HeightScale));
        }
    }
}
