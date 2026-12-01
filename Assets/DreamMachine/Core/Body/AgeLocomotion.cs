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
        public float HipHeight;
        public bool Traveling;
        public bool LeftStance;
        public bool RightStance;
        public float LeftPlantX;
        public float LeftPlantZ;
        public float RightPlantX;
        public float RightPlantZ;
    }

    public static class AgeLocomotion
    {
        public const float MaxTurnRadians = 2.1f;

        public static AgeGait Select(float ageDays)
        {
            if (ageDays < WorldSimulation.AgeOf(LifeStage.Toddler)) return AgeGait.Crawl;
            if (ageDays < WorldSimulation.AgeOf(LifeStage.Child)) return AgeGait.Cruise;
            return AgeGait.Walk;
        }

        public static float Stride(AgeGait gait)
        {
            if (gait == AgeGait.Crawl) return 0.16f;
            if (gait == AgeGait.Cruise) return 0.20f;
            return 0.30f;
        }

        public static float Cadence(AgeGait gait)
        {
            if (gait == AgeGait.Crawl) return 1f;
            if (gait == AgeGait.Cruise) return 1.4f;
            return 1.6f;
        }

        public static float Speed(AgeGait gait) => Stride(gait) * Cadence(gait);

        public static float TurnToward(float heading, float desired, float maxStep)
        {
            if (maxStep < 0f) maxStep = 0f;
            float delta = desired - heading;
            delta = (float)Math.IEEERemainder(delta, Math.PI * 2.0);
            if (delta > maxStep) delta = maxStep;
            if (delta < -maxStep) delta = -maxStep;
            return heading + delta;
        }

        public static void SolveLeg(float thigh, float shin, float forward, float down, out float hip, out float knee)
        {
            var leg = GroundedGait.FitLeg(thigh, shin, down, forward);
            hip = leg.Hip;
            knee = leg.Knee;
        }

        public static float HipHeightForFoot(float thigh, float shin, float horizontal, float groundY)
        {
            float reach = (thigh + shin) * 0.94f;
            if (horizontal < 0f) horizontal = 0f;
            if (horizontal > reach) horizontal = reach;
            float drop = (float)Math.Sqrt(reach * reach - horizontal * horizontal);
            return groundY + drop * 0.72f + thigh * 0.15f;
        }
    }

    /// <summary>
    /// Per-person locomotor. Stance feet stay planted. Speed is stride times cadence.
    /// </summary>
    public sealed class FamilyWalker
    {
        public float Distance;
        public float Phase;
        public float Heading;
        public float RootX;
        public float RootZ;
        public LocomotionSample Pose;
        public bool GaitDriver;
        public bool BreathDriver;
        public bool LookDriver;
        public bool SpringHair;
        public bool SpringCloth;
        public bool Driven;
        bool _leftHeld;
        bool _rightHeld;
        float _leftX, _leftZ, _rightX, _rightZ;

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
            float stride = AgeLocomotion.Stride(gait);
            float speed = awake ? AgeLocomotion.Speed(gait) : 0f;
            float desired = Heading;
            float away = RootX * RootX + RootZ * RootZ;
            if (speed > 0f && away > 0.81f)
                desired = (float)Math.Atan2(-RootX, -RootZ);
            else if (speed > 0f)
            {
                float ahead = Phase + (float)Math.PI * 0.5f;
                desired = gait == AgeGait.Cruise ? ahead + 0.22f * (float)Math.Sin(Distance * 6f) : ahead;
            }
            Heading = AgeLocomotion.TurnToward(Heading, desired, AgeLocomotion.MaxTurnRadians * dt);
            if (speed > 0f)
            {
                Distance += speed * dt;
                RootX += (float)Math.Sin(Heading) * speed * dt;
                RootZ += (float)Math.Cos(Heading) * speed * dt;
                Phase += speed / (gait == AgeGait.Crawl ? 0.34f : gait == AgeGait.Cruise ? 0.5f : 0.72f) * dt;
            }
            bool crawl = gait == AgeGait.Crawl;
            float thigh = crawl ? 0.22f : 0.4f;
            float shin = crawl ? 0.2f : 0.38f;
            float leftPhase = Repeat(Distance / stride);
            float rightPhase = Repeat(Distance / stride + 0.5f);
            bool leftStance = leftPhase < 0.5f;
            bool rightStance = rightPhase < 0.5f;
            Hold(leftStance, ref _leftHeld, ref _leftX, ref _leftZ, -0.09f);
            Hold(rightStance, ref _rightHeld, ref _rightX, ref _rightZ, 0.09f);
            float ground = 0f;
            float hip = crawl ? 0.22f : 0.78f;
            if (leftStance) hip = Lower(hip, AgeLocomotion.HipHeightForFoot(thigh, shin, Horiz(_leftX, _leftZ), ground));
            if (rightStance) hip = Lower(hip, AgeLocomotion.HipHeightForFoot(thigh, shin, Horiz(_rightX, _rightZ), ground));
            float localLeft = ForwardOf(_leftX, _leftZ);
            float localRight = ForwardOf(_rightX, _rightZ);
            AgeLocomotion.SolveLeg(thigh, shin, localLeft, hip - ground, out float leftHip, out float leftKnee);
            AgeLocomotion.SolveLeg(thigh, shin, localRight, hip - ground, out float rightHip, out float rightKnee);
            float swing = (float)Math.Sin(leftPhase * Math.PI * 2.0);
            Pose = new LocomotionSample
            {
                Gait = gait,
                Distance = Distance,
                OffsetX = RootX,
                OffsetZ = RootZ,
                Yaw = Heading + (gait == AgeGait.Cruise ? 0.22f * (float)Math.Sin(Distance * 6f) : 0.04f * (float)Math.Sin(time * 0.7f)),
                Breath = (float)Math.Sin(time * 1.7f) * 0.05f,
                LeftHip = crawl ? 1.2f + 0.38f * (leftPhase < 0.5f ? leftPhase : 1f - leftPhase) : leftHip,
                LeftKnee = crawl ? 1.45f : leftKnee,
                RightHip = crawl ? 1.05f + 0.38f * rightPhase : rightHip,
                RightKnee = crawl ? 1.45f : rightKnee,
                LeftShoulder = crawl ? -0.9f - 0.4f * swing : 0.45f * swing,
                RightShoulder = crawl ? -0.9f + 0.4f * swing : -0.45f * swing,
                PelvisDrop = crawl ? 0.42f : gait == AgeGait.Cruise ? 0.06f : 0f,
                HipHeight = hip,
                Traveling = speed > 0f,
                LeftStance = leftStance,
                RightStance = rightStance,
                LeftPlantX = _leftX,
                LeftPlantZ = _leftZ,
                RightPlantX = _rightX,
                RightPlantZ = _rightZ,
                HeadPitch = 0.08f * (float)Math.Sin(time * 0.6f)
            };
            float dx = lookX - RootX;
            float dz = lookZ - RootZ;
            float look = (float)Math.Atan2(dx, dz) - Heading;
            look = (float)Math.IEEERemainder(look, Math.PI * 2.0);
            if (look > 0.9f) look = 0.9f;
            if (look < -0.9f) look = -0.9f;
            Pose.HeadYaw = look;
            Driven = true;
        }

        void Hold(bool stance, ref bool held, ref float plantX, ref float plantZ, float side)
        {
            if (!stance)
            {
                held = false;
                float forward = 0.12f;
                plantX = RootX + (float)Math.Sin(Heading) * forward + (float)Math.Cos(Heading) * side;
                plantZ = RootZ + (float)Math.Cos(Heading) * forward - (float)Math.Sin(Heading) * side;
                return;
            }
            if (!held)
            {
                plantX = RootX + (float)Math.Cos(Heading) * side;
                plantZ = RootZ - (float)Math.Sin(Heading) * side;
                held = true;
            }
        }

        float Horiz(float plantX, float plantZ)
        {
            float dx = plantX - RootX;
            float dz = plantZ - RootZ;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        float ForwardOf(float plantX, float plantZ)
        {
            float dx = plantX - RootX;
            float dz = plantZ - RootZ;
            return dx * (float)Math.Sin(Heading) + dz * (float)Math.Cos(Heading);
        }

        static float Lower(float a, float b) => a < b ? a : b;

        static float Repeat(float value)
        {
            value = value - (float)Math.Floor(value);
            if (value < 0f) value += 1f;
            return value;
        }
    }
}
