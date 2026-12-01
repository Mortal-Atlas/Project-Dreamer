using DreamMachine.Body;
using DreamMachine.Sim;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class ProceduralMovementTests
    {
        [Test]
        public void GrowthStaysOnTheSharedCurveAndAdvancesOnlyInSleep()
        {
            var rig = new ProceduralRig(12);
            HumanoidDimensions born = rig.Anatomy.AtAge(0f);
            Assert.AreEqual(0f, rig.DevelopmentDays);
            Assert.That(rig.StandingHeight, Is.InRange(0.4f, 0.6f));
            Assert.That(rig.HeadFraction, Is.InRange(0.23f, 0.26f));
            Assert.AreEqual(born.Head, rig.Length[(int)ProceduralBone.Head], 1e-5f);
            Assert.AreEqual(born.Thigh, rig.Length[(int)ProceduralBone.LeftThigh], 1e-5f);
            Assert.AreEqual(born.Shin + born.AnkleHeight, rig.Length[(int)ProceduralBone.LeftShin], 1e-5f);
            Assert.AreEqual(rig.Length[(int)ProceduralBone.LeftThigh], rig.Length[(int)ProceduralBone.RightThigh]);
            Assert.AreEqual(born.Height,
                rig.Length[(int)ProceduralBone.LeftThigh]
                + rig.Length[(int)ProceduralBone.LeftShin]
                + rig.Length[(int)ProceduralBone.Spine]
                + rig.Length[(int)ProceduralBone.Neck]
                + rig.Length[(int)ProceduralBone.Head], 0.0001f);
            for (int i = 0; i < ProceduralRig.BoneCount; i++)
            {
                int parent = ProceduralRig.Parent[i];
                if (parent >= 0) Assert.Less(parent, i);
            }

            float thigh = rig.Length[(int)ProceduralBone.LeftThigh];
            float head = rig.Length[(int)ProceduralBone.Head];
            rig.Advance(HumanoidAnatomy.AdultAgeDays, sleeping: false);
            Assert.AreEqual(0f, rig.DevelopmentDays);
            Assert.AreEqual(thigh, rig.Length[(int)ProceduralBone.LeftThigh]);

            rig.Advance(3f, sleeping: true);
            Assert.AreEqual(3f, rig.DevelopmentDays);
            Assert.Greater(rig.Length[(int)ProceduralBone.LeftThigh], thigh);
            Assert.Less(rig.HeadFraction, rig.Anatomy.AtAge(0f).Head / rig.Anatomy.AtAge(0f).Height);

            rig.Advance(HumanoidAnatomy.AdultAgeDays, sleeping: true);
            HumanoidDimensions adult = rig.Anatomy.AtAge(HumanoidAnatomy.AdultAgeDays);
            Assert.AreEqual(HumanoidAnatomy.AdultAgeDays, rig.DevelopmentDays);
            Assert.AreEqual(adult.Head, rig.Length[(int)ProceduralBone.Head], 1e-5f);
            Assert.That(rig.HeadFraction, Is.InRange(0.12f, 0.14f));
            Assert.Greater(rig.StandingHeight, 1.4f);
            Assert.Greater(rig.Length[(int)ProceduralBone.LeftThigh] / thigh, rig.Length[(int)ProceduralBone.Head] / head);
            Assert.AreNotEqual(thigh, new ProceduralRig(40).Length[(int)ProceduralBone.LeftThigh]);
            rig.Advance(1f, sleeping: true);
            Assert.AreEqual(HumanoidAnatomy.AdultAgeDays, rig.DevelopmentDays);
        }

        [Test]
        public void StagesOpenInOrderFromTheChildsOwnPractice()
        {
            Assert.AreEqual(MotorStage.Lie, MotorStages.Unlocked(new MotorSkills { Walk = 1f }));
            Assert.AreEqual(MotorStage.Crawl, MotorStages.Unlocked(new MotorSkills
            {
                Roll = 1f,
                Crawl = 1f,
                Walk = 1f
            }));
            Assert.AreEqual(MotorStage.Walk, MotorStages.Unlocked(new MotorSkills
            {
                Roll = 1f,
                Crawl = 1f,
                Stand = 1f,
                Walk = 1f
            }));

            var motor = new ProceduralMotor(7);
            var seen = new float[JointNames.Count];
            seen[JointNames.LeftHip] = 0.5f;
            motor.Perceive(seen);
            Assert.AreEqual(0f, motor.Skills.Roll);
            Assert.AreEqual(MotorStage.Lie, motor.Stage);
            motor.Practice(MotorStage.Walk, 0f);
            motor.Practice(MotorStage.Roll, 0.25f);
            Assert.AreEqual(0f, motor.Skills.Walk);
            Assert.AreEqual(0f, motor.Skills.Roll);

            motor.Practice(MotorStage.Roll, 0f);
            motor.Practice(MotorStage.Roll, 0f);
            Assert.AreEqual(MotorStage.Lie, motor.Stage);
            motor.Practice(MotorStage.Roll, 0f);
            Assert.AreEqual(0.75f, motor.Skills.Roll);
            Assert.AreEqual(MotorStage.Roll, motor.Stage);
            motor.Practice(MotorStage.Roll, 0f);
            Assert.AreEqual(0.75f, motor.Skills.Roll);
            motor.Practice(MotorStage.Crawl, 0f);
            motor.Practice(MotorStage.Crawl, 0f);
            motor.Practice(MotorStage.Crawl, 0f);
            Assert.AreEqual(MotorStage.Crawl, motor.Stage);
            Assert.AreEqual(0f, motor.Skills.Stand);
        }

        [Test]
        public void PerceivedPoseTracksWithoutSkillAndCanLeaveTheFeet()
        {
            var motor = new ProceduralMotor(7);
            Assert.IsFalse(motor.AcceptTeacher(new UnavailablePoseTeacher()));
            Assert.IsFalse(motor.AcceptTeacher(null));
            var seen = new float[JointNames.Count];
            seen[JointNames.LeftHip] = 0.4f;
            motor.Perceive(seen);
            Assert.AreEqual(0.04f, motor.MeanAbsTargetError(), 1e-5f);
            for (int i = 0; i < 40; i++) motor.Tick(WorldSimulation.Dt);
            Assert.AreEqual(0f, motor.Rig.DevelopmentDays);
            Assert.That(motor.Angle[(int)ProceduralBone.LeftThigh], Is.GreaterThan(0.3f));
            Assert.That(motor.Angle[(int)ProceduralBone.LeftThigh], Is.LessThan(0.4f));
            Assert.AreEqual(0f, motor.Skills.Roll);

            var angles = new float[ProceduralRig.BoneCount];
            var effort = new float[ProceduralRig.BoneCount];
            effort[0] = 1f;
            motor.CopyLimbState(angles, effort);
            Assert.AreEqual(motor.Angle[0], angles[0]);
            Assert.AreEqual(0f, effort[0]);
            Assert.AreEqual(ProceduralBone.Spine, new FixedGrabAnchor(GrabSites.Torso).Site.Bone);
            Assert.AreEqual(ProceduralBone.Head, GrabSites.HeadSupport.Bone);

            motor.Skills.Roll = 1f;
            motor.Skills.Crawl = 1f;
            motor.Skills.Stand = 1f;
            motor.Skills.Walk = 1f;
            motor.SnapToTargets();
            Assert.IsTrue(motor.Balanced);
            seen[JointNames.Torso] = 1.3f;
            seen[JointNames.LeftShoulder] = -1.3f;
            seen[JointNames.RightShoulder] = -1.3f;
            motor.Perceive(seen);
            motor.SnapToTargets();
            Assert.Greater(motor.ComX, motor.SupportMax);
            Assert.IsFalse(motor.Balanced);
        }
    }
}
