using DreamMachine.Body;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class SelfCollisionTests
    {
        [Test]
        public void ElbowTargetIsClampedToTheGrowthRange()
        {
            var baby = new ProceduralMotor(4);
            var seen = new float[JointNames.Count];
            seen[JointNames.LeftElbow] = 4f;
            baby.Perceive(seen);
            BodyClearance.Limits((int)ProceduralBone.LeftForearm, 0f, out float min, out float max);
            Assert.LessOrEqual(baby.Target[(int)ProceduralBone.LeftForearm], max);
            Assert.GreaterOrEqual(baby.Target[(int)ProceduralBone.LeftForearm], min);
            Assert.Less(max, 4f);

            baby.AdvanceGrowth(HumanoidAnatomy.AdultAgeDays, true);
            seen[JointNames.LeftElbow] = -2f;
            baby.Perceive(seen);
            BodyClearance.Limits((int)ProceduralBone.LeftForearm, 1f, out float adultMin, out float adultMax);
            Assert.GreaterOrEqual(baby.Target[(int)ProceduralBone.LeftForearm], adultMin);
            Assert.Less(adultMin, min);
            Assert.Greater(adultMax, max);
        }

        [Test]
        public void ArmCommandedThroughTheTorsoStaysOutside()
        {
            var motor = new ProceduralMotor(4);
            motor.Target[(int)ProceduralBone.LeftUpperArm] = -0.2f;
            motor.Target[(int)ProceduralBone.LeftForearm] = 1.5f;
            motor.Target[(int)ProceduralBone.LeftThigh] = 2f;
            motor.Target[(int)ProceduralBone.LeftShin] = 1.5f;
            for (int i = 0; i < ProceduralRig.BoneCount; i++) motor.Angle[i] = motor.Target[i];
            float raw = motor.MeasureCurrentPenetration();
            motor.SnapToTargets();
            Assert.Greater(raw, BodyClearance.PenetrationSlop);
            Assert.LessOrEqual(motor.MaxPenetration, BodyClearance.PenetrationSlop);
            Assert.Less(motor.Angle[(int)ProceduralBone.LeftForearm], 1.5f);
        }

        [Test]
        /// <summary>The fall steps are joint targets only. The rig does not translate or simulate a physical fall.</summary>
        public void StagePosesAndAScriptedFallDoNotPenetrate()
        {
            var motor = new ProceduralMotor(9);
            Sweep(motor);
            motor.AdvanceGrowth(HumanoidAnatomy.AdultAgeDays, true);
            Sweep(motor);
        }

        static void Sweep(ProceduralMotor motor)
        {
            Pose(motor, 0.35f, 0.45f, 0.35f, 0.45f, 0.2f, 0.3f, 0.2f, 0.3f, 0f, 0.15f);
            Pose(motor, 0.55f, 0.4f, 0.15f, 0.2f, 0.3f, 0.2f, 0.1f, 0.15f, 0.05f, 0.45f);
            Pose(motor, 1.05f, 1.4f, 1.05f, 1.4f, 0.7f, 0.9f, 0.7f, 0.9f, 0f, 0.35f);
            Pose(motor, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f);
            Pose(motor, 0.4f, 0.15f, -0.25f, 0.5f, -0.3f, 0.2f, 0.25f, 0.15f, 0f, 0.08f);
            Pose(motor, 0.35f, 0.45f, 0.35f, 0.45f, 0.15f, 0.2f, 0.15f, 0.2f, 0f, 0.55f);
            Pose(motor, 0.8f, 1.15f, 0.8f, 1.15f, 0.35f, 0.4f, 0.35f, 0.4f, 0f, 0.95f);
            Pose(motor, 1.0f, 1.6f, 1.0f, 1.6f, 0.45f, 0.7f, 0.45f, 0.7f, 0f, 1.15f);
            Pose(motor, 0.4f, 0.5f, 0.4f, 0.5f, 0.1f, 0.2f, 0.1f, 0.2f, 0f, 0.4f);
            Pose(motor, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f);
        }

        static void Pose(ProceduralMotor motor, float lHip, float lKnee, float rHip, float rKnee,
            float lShoulder, float lElbow, float rShoulder, float rElbow, float head, float torso)
        {
            for (int i = 0; i < ProceduralRig.BoneCount; i++) motor.Target[i] = 0f;
            motor.Target[(int)ProceduralBone.LeftThigh] = lHip;
            motor.Target[(int)ProceduralBone.LeftShin] = lKnee;
            motor.Target[(int)ProceduralBone.RightThigh] = rHip;
            motor.Target[(int)ProceduralBone.RightShin] = rKnee;
            motor.Target[(int)ProceduralBone.LeftUpperArm] = lShoulder;
            motor.Target[(int)ProceduralBone.LeftForearm] = lElbow;
            motor.Target[(int)ProceduralBone.RightUpperArm] = rShoulder;
            motor.Target[(int)ProceduralBone.RightForearm] = rElbow;
            motor.Target[(int)ProceduralBone.Head] = head;
            motor.Target[(int)ProceduralBone.Spine] = torso;
            motor.SnapToTargets();
            Assert.LessOrEqual(motor.MaxPenetration, BodyClearance.PenetrationSlop);
        }
    }
}
