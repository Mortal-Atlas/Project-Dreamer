using System;
using DreamMachine.Sim;

namespace DreamMachine.Body
{
    public enum AgeGait : byte
    {
        Crawl = 0,
        Cruise = 1,
        Walk = 2
    }

    /// <summary>One posed frame of age-based locomotion. The view only plays it.</summary>
    public struct LocomotionSample
    {
        public AgeGait Gait;
        public float Distance;
        public float OffsetX;
        public float OffsetZ;
        public float Yaw;
        public float Breath;
        public float HeadYaw;
        public float HeadPitch;
        public float LeftHip;
        public float LeftKnee;
        public float RightHip;
        public float RightKnee;
        public float LeftShoulder;
        public float RightShoulder;
        public float PelvisDrop;
        public bool Traveling;
    }

    public static class AgeLocomotion
    {
        public static AgeGait Select(float ageDays)
        {
            if (ageDays < WorldSimulation.AgeOf(LifeStage.Toddler)) return AgeGait.Crawl;
            if (ageDays < WorldSimulation.AgeOf(LifeStage.Child)) return AgeGait.Cruise;
            return AgeGait.Walk;
        }

        public static float Speed(AgeGait gait)
        {
            if (gait == AgeGait.Crawl) return 0.16f;
            if (gait == AgeGait.Cruise) return 0.28f;
            return 0.48f;
        }

        public static LocomotionSample Sample(AgeGait gait, float distance, float time, float phase,
            float lookX, float lookZ, bool traveling)
        {
            float swing = (float)Math.Sin(distance * (gait == AgeGait.Crawl ? 7f : 5f));
            var sample = new LocomotionSample
            {
                Gait = gait,
                Distance = distance,
                Breath = (float)Math.Sin(time * 1.7f) * 0.05f,
                Traveling = traveling,
                PelvisDrop = gait == AgeGait.Crawl ? 0.42f : gait == AgeGait.Cruise ? 0.06f : 0f
            };
            if (gait == AgeGait.Crawl)
            {
                sample.LeftHip = 1.2f + 0.38f * swing;
                sample.RightHip = 1.2f - 0.38f * swing;
                sample.LeftKnee = 1.45f + 0.2f * swing;
                sample.RightKnee = 1.45f - 0.2f * swing;
                sample.LeftShoulder = -0.9f - 0.45f * swing;
                sample.RightShoulder = -0.9f + 0.45f * swing;
            }
            else
            {
                float stride = gait == AgeGait.Cruise ? 0.16f : 0.28f;
                var left = GroundedGait.FitLeg(0.4f, 0.38f, 0.74f, stride * swing, 0f, true);
                var right = GroundedGait.FitLeg(0.4f, 0.38f, 0.74f, -stride * swing, 0f, true);
                sample.LeftHip = left.Hip;
                sample.LeftKnee = left.Knee;
                sample.RightHip = right.Hip;
                sample.RightKnee = right.Knee;
                sample.LeftShoulder = gait == AgeGait.Cruise ? 0.35f * swing : 0.55f * swing;
                sample.RightShoulder = -sample.LeftShoulder;
            }
            float radius = gait == AgeGait.Crawl ? 0.34f : gait == AgeGait.Cruise ? 0.5f : 0.72f;
            sample.OffsetX = traveling ? radius * (float)Math.Sin(phase) : 0f;
            sample.OffsetZ = traveling ? radius * ((float)Math.Cos(phase) - 1f) : 0f;
            float heading = traveling ? phase + (float)Math.PI * 0.5f : 0f;
            float wobble = gait == AgeGait.Cruise ? 0.22f * (float)Math.Sin(distance * 6f) : 0.04f * (float)Math.Sin(time * 0.7f);
            sample.Yaw = heading + wobble;
            float dx = lookX - sample.OffsetX;
            float dz = lookZ - sample.OffsetZ;
            sample.HeadYaw = (float)Math.Atan2(dx, dz);
            if (sample.HeadYaw > 0.9f) sample.HeadYaw = 0.9f;
            if (sample.HeadYaw < -0.9f) sample.HeadYaw = -0.9f;
            sample.HeadPitch = 0.08f * (float)Math.Sin(time * 0.6f);
            return sample;
        }
    }

    /// <summary>
    /// Per-person locomotor. Components are recorded here so a test can see them without Play mode.
    /// </summary>
    public sealed class FamilyWalker
    {
        public float Distance;
        public float Phase;
        public LocomotionSample Pose;
        public bool GaitDriver;
        public bool BreathDriver;
        public bool LookDriver;
        public bool SpringHair;
        public bool SpringCloth;
        public bool Driven;

        public void AddLocomotionComponents()
        {
            GaitDriver = true;
            BreathDriver = true;
            LookDriver = true;
            SpringHair = true;
            SpringCloth = true;
        }

        public void Step(float ageDays, float dt, float time, bool awake, float lookX, float lookZ)
        {
            if (!GaitDriver) AddLocomotionComponents();
            if (dt < 0f) dt = 0f;
            AgeGait gait = AgeLocomotion.Select(ageDays);
            float speed = awake ? AgeLocomotion.Speed(gait) : 0f;
            Distance += speed * dt;
            float radius = gait == AgeGait.Crawl ? 0.34f : gait == AgeGait.Cruise ? 0.5f : 0.72f;
            if (speed > 0f) Phase += speed / radius * dt;
            Pose = AgeLocomotion.Sample(gait, Distance, time, Phase, lookX, lookZ, speed > 0f);
            Driven = true;
        }
    }
}
