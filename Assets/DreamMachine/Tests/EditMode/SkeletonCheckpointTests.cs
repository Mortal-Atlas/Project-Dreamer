using System;
using System.IO;
using System.Security.Cryptography;
using DreamMachine.Body;
using DreamMachine.Sim;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class SkeletonCheckpointTests
    {
        const float Tolerance = 0.00001f;

        [Test]
        public void SkeletonStateRoundTripsAcrossAgesAndPoses()
        {
            WorldSimulation world = Household();
            PoseFamily(world.Skeleton.Motors);
            AssertDistinct(world.Skeleton.Motors);
            byte[] saved = world.CaptureCheckpoint();
            Assert.AreEqual(9, VersionOf(saved));
            int skeletonBytes = 1 + HouseholdSkeleton.Seats * ProceduralMotor.SkeletonRecordBytes;
            int walkerBytes = 1 + HouseholdSkeleton.Seats * FamilyWalker.CheckpointRecordBytes;
            Assert.Less(skeletonBytes + walkerBytes, 1024);

            WorldSimulation loaded = WorldSimulation.RestoreCheckpoint(saved);
            AssertSame(world.Skeleton.Motors, loaded.Skeleton.Motors);
            CollectionAssert.AreEqual(saved, loaded.CaptureCheckpoint());
        }

        [Test]
        public void OlderCheckpointWithoutSkeletonUsesDefaults()
        {
            WorldSimulation world = Household();
            PoseFamily(world.Skeleton.Motors);
            byte[] saved = world.CaptureCheckpoint();
            int skeletonBytes = 1 + HouseholdSkeleton.Seats * ProceduralMotor.SkeletonRecordBytes;
            int walkerBytes = 1 + HouseholdSkeleton.Seats * FamilyWalker.CheckpointRecordBytes;
            WorldSimulation loaded = WorldSimulation.RestoreCheckpoint(WithoutSuffix(saved, skeletonBytes + walkerBytes, 7));
            AssertSame(Household().Skeleton.Motors, loaded.Skeleton.Motors);
            Assert.AreEqual(0f, loaded.Skeleton.Motors[FamilySeats.Son].Rig.DevelopmentDays, Tolerance);
            Assert.AreEqual(HumanoidAnatomy.AdultAgeDays, loaded.Skeleton.Motors[FamilySeats.Mother].Rig.DevelopmentDays, Tolerance);
            Assert.AreEqual(MotorStage.Lie, loaded.Skeleton.Motors[FamilySeats.Son].Stage);
            Assert.AreEqual(0f, loaded.Skeleton.Motors[FamilySeats.Son].Angle[(int)ProceduralBone.Spine], Tolerance);
            Assert.Greater(world.Skeleton.Motors[FamilySeats.Son].Rig.DevelopmentDays, 0f);
            WorldSimulation loadedV8 = WorldSimulation.RestoreCheckpoint(WithoutSuffix(saved, walkerBytes, 8));
            AssertSame(world.Skeleton.Motors, loadedV8.Skeleton.Motors);
            Assert.Throws<InvalidDataException>(() =>
                WorldSimulation.RestoreCheckpoint(WithoutSuffix(saved, skeletonBytes + walkerBytes - 1, 7)));
        }

        static WorldSimulation Household()
        {
            WorldSimulation world = WorldSimulation.Create(PopulationConfig.CreateDefault(), QualityPreset.Phone, 11);
            Assert.IsTrue(world.EnableHouseholdLife());
            return world;
        }

        static void PoseFamily(ProceduralMotor[] motors)
        {
            motors[FamilySeats.Son].AdvanceGrowth(2.4f, true);
            motors[FamilySeats.Daughter].AdvanceGrowth(0.9f, true);
            motors[FamilySeats.Father].Skills = new MotorSkills { Roll = 1f, Crawl = 1f, Stand = 0.8f, Walk = 0f };
            motors[FamilySeats.Mother].Skills = new MotorSkills { Roll = 1f, Crawl = 1f, Stand = 1f, Walk = 1f };
            motors[FamilySeats.Son].Skills = new MotorSkills { Roll = 0.9f, Crawl = 0.75f, Stand = 0.1f, Walk = 0f };
            motors[FamilySeats.Daughter].Skills = new MotorSkills { Roll = 0.3f, Crawl = 0f, Stand = 0f, Walk = 0f };
            Pose(motors[FamilySeats.Father], 0.4f, 0.15f, -0.25f, 0.5f, -0.3f, 0.2f, 0.25f, 0.15f, 0f, 0.08f);
            Pose(motors[FamilySeats.Mother], 0.35f, 0.45f, 0.35f, 0.45f, 0.2f, 0.3f, 0.2f, 0.3f, 0f, 0.15f);
            Pose(motors[FamilySeats.Son], 0.55f, 0.4f, 0.15f, 0.2f, 0.3f, 0.2f, 0.1f, 0.15f, 0.05f, 0.45f);
            Pose(motors[FamilySeats.Daughter], 0.35f, 0.45f, 0.35f, 0.45f, 0.15f, 0.2f, 0.15f, 0.2f, 0f, 0.55f);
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
        }

        static void AssertDistinct(ProceduralMotor[] motors)
        {
            ProceduralMotor father = motors[FamilySeats.Father];
            ProceduralMotor son = motors[FamilySeats.Son];
            ProceduralMotor daughter = motors[FamilySeats.Daughter];
            Assert.Greater(father.Rig.StandingHeight, son.Rig.StandingHeight);
            Assert.Greater(son.Rig.StandingHeight, daughter.Rig.StandingHeight);
            Assert.AreEqual(MotorStage.Stand, father.Stage);
            Assert.AreEqual(MotorStage.Walk, motors[FamilySeats.Mother].Stage);
            Assert.AreEqual(MotorStage.Crawl, son.Stage);
            Assert.AreEqual(MotorStage.Lie, daughter.Stage);
            Assert.Greater(Math.Abs(son.Angle[(int)ProceduralBone.Spine] - father.Angle[(int)ProceduralBone.Spine]), 0.01f);
        }

        static void AssertSame(ProceduralMotor[] expected, ProceduralMotor[] actual)
        {
            Assert.AreEqual(expected.Length, actual.Length);
            for (int s = 0; s < expected.Length; s++)
            {
                ProceduralMotor a = expected[s];
                ProceduralMotor b = actual[s];
                Assert.AreEqual(a.Rig.DevelopmentDays, b.Rig.DevelopmentDays, Tolerance, "age " + s);
                Assert.AreEqual(a.Rig.StandingHeight, b.Rig.StandingHeight, Tolerance, "height " + s);
                Assert.AreEqual(a.Rig.HipWidth, b.Rig.HipWidth, Tolerance, "hips " + s);
                Assert.AreEqual(a.Rig.ShoulderWidth, b.Rig.ShoulderWidth, Tolerance, "shoulders " + s);
                Assert.AreEqual(a.Rig.HalfSupport, b.Rig.HalfSupport, Tolerance, "support half " + s);
                Assert.AreEqual(a.Skills.Roll, b.Skills.Roll, Tolerance, "roll " + s);
                Assert.AreEqual(a.Skills.Crawl, b.Skills.Crawl, Tolerance, "crawl " + s);
                Assert.AreEqual(a.Skills.Stand, b.Skills.Stand, Tolerance, "stand " + s);
                Assert.AreEqual(a.Skills.Walk, b.Skills.Walk, Tolerance, "walk " + s);
                Assert.AreEqual(a.Stage, b.Stage, "stage " + s);
                Assert.AreEqual(a.ComX, b.ComX, Tolerance, "com " + s);
                Assert.AreEqual(a.SupportMin, b.SupportMin, Tolerance, "support min " + s);
                Assert.AreEqual(a.SupportMax, b.SupportMax, Tolerance, "support max " + s);
                Assert.AreEqual(a.Balanced, b.Balanced, "balance " + s);
                Assert.AreEqual(a.MaxPenetration, b.MaxPenetration, Tolerance, "penetration " + s);
                for (int i = 0; i < ProceduralRig.BoneCount; i++)
                {
                    Assert.AreEqual(a.Rig.Length[i], b.Rig.Length[i], Tolerance, "length " + s + " " + i);
                    Assert.AreEqual(a.Rig.Mass[i], b.Rig.Mass[i], Tolerance, "mass " + s + " " + i);
                    Assert.AreEqual(a.Rig.AttachZ[i], b.Rig.AttachZ[i], Tolerance, "attach " + s + " " + i);
                    Assert.AreEqual(a.Angle[i], b.Angle[i], Tolerance, "angle " + s + " " + i);
                    Assert.AreEqual(a.Target[i], b.Target[i], Tolerance, "target " + s + " " + i);
                    Assert.AreEqual(a.JointX[i], b.JointX[i], Tolerance, "joint " + s + " " + i);
                    Assert.AreEqual(a.JointY[i], b.JointY[i], Tolerance);
                    Assert.AreEqual(a.JointZ[i], b.JointZ[i], Tolerance);
                    Assert.AreEqual(a.EndX[i], b.EndX[i], Tolerance);
                    Assert.AreEqual(a.EndY[i], b.EndY[i], Tolerance);
                    Assert.AreEqual(a.EndZ[i], b.EndZ[i], Tolerance);
                    Assert.AreEqual(BodyClearance.Radius(a.Rig, i), BodyClearance.Radius(b.Rig, i), Tolerance, "radius " + s + " " + i);
                }
            }
        }

        static int VersionOf(byte[] checkpoint)
        {
            using var reader = new BinaryReader(new MemoryStream(checkpoint, writable: false));
            reader.ReadString();
            return reader.ReadInt32();
        }

        static byte[] WithoutSuffix(byte[] checkpoint, int suffix, int targetVersion)
        {
            using var reader = new BinaryReader(new MemoryStream(checkpoint, writable: false));
            string magic = reader.ReadString();
            reader.ReadInt32();
            int length = reader.ReadInt32();
            reader.ReadBytes(32);
            byte[] payload = reader.ReadBytes(length);
            int trimmed = payload.Length - suffix;
            var oldPayload = new byte[trimmed];
            Buffer.BlockCopy(payload, 0, oldPayload, 0, trimmed);
            using var digest = SHA256.Create();
            byte[] hash = digest.ComputeHash(oldPayload);
            using var envelope = new MemoryStream();
            using var writer = new BinaryWriter(envelope);
            writer.Write(magic);
            writer.Write(targetVersion);
            writer.Write(trimmed);
            writer.Write(hash);
            writer.Write(oldPayload);
            writer.Flush();
            return envelope.ToArray();
        }
    }
}
