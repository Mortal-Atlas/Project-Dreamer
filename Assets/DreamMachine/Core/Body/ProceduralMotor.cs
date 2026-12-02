using System;
using System.IO;

namespace DreamMachine.Body
{
    public enum MotorStage : byte
    {
        Lie = 0,
        Roll = 1,
        Crawl = 2,
        Stand = 3,
        Walk = 4
    }

    public struct MotorSkills
    {
        public float Roll;
        public float Crawl;
        public float Stand;
        public float Walk;
    }

    /// <summary>Lie is always available. Each later stage opens only after the one before it.</summary>
    public static class MotorStages
    {
        public const float OpenAt = 0.6f;
        public const float PracticeStep = 0.25f;

        public static MotorStage Unlocked(MotorSkills skills)
        {
            if (skills.Roll < OpenAt) return MotorStage.Lie;
            if (skills.Crawl < OpenAt) return MotorStage.Roll;
            if (skills.Stand < OpenAt) return MotorStage.Crawl;
            if (skills.Walk < OpenAt) return MotorStage.Stand;
            return MotorStage.Walk;
        }
    }

    /// <summary>
    /// Joint targets, a support check, and stage skill. Targets are perceived joint radians.
    /// Buffers are allocated in the constructor. Tick does not allocate.
    /// </summary>
    public sealed class ProceduralMotor : ILimbSense
    {
        public const float CrawlPad = 0.02f;

        /// <summary>Age, four stage skills, then joint angles and targets. Lengths and capsule radii are rebuilt from age.</summary>
        public const int SkeletonRecordFloats = 1 + 4 + ProceduralRig.BoneCount * 2;
        public const int SkeletonRecordBytes = SkeletonRecordFloats * 4;

        /// <summary>JointNames order mapped onto bones. Neck, hands, and feet have no channel yet.</summary>
        public static readonly int[] ChannelBone =
        {
            (int)ProceduralBone.LeftThigh,
            (int)ProceduralBone.LeftShin,
            (int)ProceduralBone.RightThigh,
            (int)ProceduralBone.RightShin,
            (int)ProceduralBone.LeftUpperArm,
            (int)ProceduralBone.LeftForearm,
            (int)ProceduralBone.RightUpperArm,
            (int)ProceduralBone.RightForearm,
            (int)ProceduralBone.Head,
            (int)ProceduralBone.Spine
        };

        public readonly ProceduralRig Rig;
        public readonly float[] Angle;
        public readonly float[] Target;
        public readonly float[] JointX, JointY, JointZ, EndX, EndY, EndZ;
        public MotorSkills Skills;
        public float ComX, ComY;
        public float SupportMin, SupportMax;
        public bool Balanced;
        public float MaxPenetration;
        public int TouchCount;
        public readonly SelfTouch[] Touches = new SelfTouch[8];
        readonly float[] _world;
        readonly float[] _seen;
        readonly float[] _safe;

        public ProceduralMotor(int birthSeed)
        {
            Rig = new ProceduralRig(birthSeed);
            int n = ProceduralRig.BoneCount;
            Angle = new float[n];
            Target = new float[n];
            _world = new float[n];
            _seen = new float[JointNames.Count];
            JointX = new float[n];
            JointY = new float[n];
            JointZ = new float[n];
            EndX = new float[n];
            EndY = new float[n];
            EndZ = new float[n];
            _safe = new float[n];
            ClearPose();
        }

        public MotorStage Stage => MotorStages.Unlocked(Skills);

        public void AdvanceGrowth(float days, bool sleeping)
        {
            Rig.Advance(days, sleeping);
            Refresh();
        }

        /// <summary>Copies perceived joint radians. Does not read a parent controller or grant skill.</summary>
        public void Perceive(float[] jointRadians)
        {
            if (jointRadians == null) return;
            int n = jointRadians.Length < JointNames.Count ? jointRadians.Length : JointNames.Count;
            float age = BodyClearance.Age01(Rig);
            for (int i = 0; i < n; i++)
            {
                int bone = ChannelBone[i];
                Target[bone] = BodyClearance.Clamp(bone, age, jointRadians[i]);
            }
        }

        /// <summary>Teacher writes JointNames.Count radians into its buffer. A false result leaves targets unchanged.</summary>
        public bool AcceptTeacher(IPoseTeacher teacher)
        {
            if (teacher == null || !teacher.TryCopyObservedPose(_seen)) return false;
            Perceive(_seen);
            return true;
        }

        public float MeanAbsTargetError()
        {
            float sum = 0f;
            for (int i = 0; i < JointNames.Count; i++)
            {
                float d = Angle[ChannelBone[i]] - Target[ChannelBone[i]];
                if (d < 0f) d = -d;
                sum += d;
            }
            return sum / JointNames.Count;
        }

        /// <summary>Scores the child's own error on the next closed stage. Already-open stages do not gain.</summary>
        public void Practice(MotorStage stage, float meanAbsError)
        {
            MotorStage next = Stage + 1;
            if (stage != next || stage > MotorStage.Walk) return;
            if (meanAbsError < 0f) meanAbsError = 0f;
            float gain = MotorStages.PracticeStep - meanAbsError;
            if (gain <= 0f) return;
            if (gain > MotorStages.PracticeStep) gain = MotorStages.PracticeStep;
            switch (stage)
            {
                case MotorStage.Roll: Skills.Roll = Clamp01(Skills.Roll + gain); break;
                case MotorStage.Crawl: Skills.Crawl = Clamp01(Skills.Crawl + gain); break;
                case MotorStage.Stand: Skills.Stand = Clamp01(Skills.Stand + gain); break;
                case MotorStage.Walk: Skills.Walk = Clamp01(Skills.Walk + gain); break;
            }
            Refresh();
        }

        public void Tick(float dt)
        {
            if (dt < 0f) dt = 0f;
            ClampTargets();
            float blend = dt <= 0f ? 0f : 1f - (float)Math.Exp(-Gain(Stage) * dt);
            int n = ProceduralRig.BoneCount;
            for (int i = 0; i < n; i++) Angle[i] += (Target[i] - Angle[i]) * blend;
            ClearPose();
        }

        public void SnapToTargets()
        {
            ClampTargets();
            for (int i = 0; i < ProceduralRig.BoneCount; i++) Angle[i] = Target[i];
            ClearPose();
        }

        /// <summary>Poses the current angles and measures overlap. Does not change angles.</summary>
        public float MeasureCurrentPenetration()
        {
            Rig.Pose(Angle, _world, JointX, JointY, JointZ, EndX, EndY, EndZ);
            int ignored = 0;
            return BodyClearance.MaxPenetration(this, null, ref ignored, 0);
        }

        public void CopyLimbState(float[] angles, float[] effort)
        {
            int n = angles == null ? 0 : angles.Length;
            if (n > ProceduralRig.BoneCount) n = ProceduralRig.BoneCount;
            for (int i = 0; i < n; i++) angles[i] = Angle[i];
            if (effort == null) return;
            int m = effort.Length < n ? effort.Length : n;
            for (int i = 0; i < m; i++) effort[i] = 0f;
        }

        void ClampTargets()
        {
            float age = BodyClearance.Age01(Rig);
            for (int i = 0; i < ProceduralRig.BoneCount; i++)
                Target[i] = BodyClearance.Clamp(i, age, Target[i]);
        }

        void ClearPose()
        {
            int n = ProceduralRig.BoneCount;
            for (int pass = 0; pass < 6; pass++)
            {
                Rig.Pose(Angle, _world, JointX, JointY, JointZ, EndX, EndY, EndZ);
                int touches = 0;
                float depth = BodyClearance.MaxPenetration(this, Touches, ref touches, Touches.Length);
                TouchCount = touches;
                MaxPenetration = depth;
                if (depth <= BodyClearance.PenetrationSlop)
                {
                    for (int i = 0; i < n; i++) _safe[i] = Angle[i];
                    Refresh();
                    Remeasure();
                    return;
                }
                for (int i = 0; i < n; i++)
                {
                    Angle[i] += (_safe[i] - Angle[i]) * 0.5f;
                    Target[i] = Angle[i];
                }
            }
            for (int i = 0; i < n; i++)
            {
                Angle[i] = _safe[i];
                Target[i] = _safe[i];
            }
            Refresh();
            Remeasure();
        }

        void Remeasure()
        {
            int touches = 0;
            MaxPenetration = BodyClearance.MaxPenetration(this, Touches, ref touches, Touches.Length);
            TouchCount = touches;
        }

        public void Refresh()
        {
            Rig.Pose(Angle, _world, JointX, JointY, JointZ, EndX, EndY, EndZ);
            float mass = 0f, cx = 0f, cy = 0f;
            for (int i = 0; i < ProceduralRig.BoneCount; i++)
            {
                float m = Rig.Mass[i];
                cx += m * (JointX[i] + EndX[i]) * 0.5f;
                cy += m * (JointY[i] + EndY[i]) * 0.5f;
                mass += m;
            }
            ComX = cx / mass;
            ComY = cy / mass;
            Support(out SupportMin, out SupportMax);
            Balanced = ComX >= SupportMin - 0.0001f && ComX <= SupportMax + 0.0001f;
        }

        void Support(out float min, out float max)
        {
            MotorStage stage = Stage;
            if (stage <= MotorStage.Roll)
            {
                int spine = (int)ProceduralBone.Spine;
                float a = JointX[spine];
                float b = EndX[spine];
                min = (a < b ? a : b) - Rig.HalfSupport;
                max = (a > b ? a : b) + Rig.HalfSupport;
                return;
            }
            if (stage == MotorStage.Crawl)
            {
                Include(JointX[(int)ProceduralBone.LeftShin], out min, out max);
                IncludeMore(JointX[(int)ProceduralBone.RightShin], ref min, ref max);
                IncludeMore(EndX[(int)ProceduralBone.LeftHand], ref min, ref max);
                IncludeMore(EndX[(int)ProceduralBone.RightHand], ref min, ref max);
                min -= CrawlPad;
                max += CrawlPad;
                return;
            }
            FootSpan((int)ProceduralBone.LeftFoot, out min, out max);
            FootSpan((int)ProceduralBone.RightFoot, out float footMin, out float footMax);
            if (footMin < min) min = footMin;
            if (footMax > max) max = footMax;
        }

        static void Include(float x, out float min, out float max)
        {
            min = x;
            max = x;
        }

        static void IncludeMore(float x, ref float min, ref float max)
        {
            if (x < min) min = x;
            if (x > max) max = x;
        }

        void FootSpan(int bone, out float min, out float max)
        {
            float a = JointX[bone];
            float b = EndX[bone];
            min = a < b ? a : b;
            max = a > b ? a : b;
        }

        static float Gain(MotorStage stage)
        {
            switch (stage)
            {
                case MotorStage.Roll: return 3f;
                case MotorStage.Crawl: return 4.5f;
                case MotorStage.Stand: return 6f;
                case MotorStage.Walk: return 8f;
                default: return 2f;
            }
        }

        static float Clamp01(float value)
        {
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }

        internal void WriteSkeleton(BinaryWriter writer)
        {
            writer.Write(Rig.DevelopmentDays);
            writer.Write(Skills.Roll);
            writer.Write(Skills.Crawl);
            writer.Write(Skills.Stand);
            writer.Write(Skills.Walk);
            for (int i = 0; i < ProceduralRig.BoneCount; i++) writer.Write(Angle[i]);
            for (int i = 0; i < ProceduralRig.BoneCount; i++) writer.Write(Target[i]);
        }

        internal void ReadSkeleton(BinaryReader reader)
        {
            Rig.RestoreDevelopment(ReadFinite(reader, 0f, HumanoidAnatomy.AdultAgeDays, "age"));
            Skills.Roll = ReadFinite(reader, 0f, 1f, "roll");
            Skills.Crawl = ReadFinite(reader, 0f, 1f, "crawl");
            Skills.Stand = ReadFinite(reader, 0f, 1f, "stand");
            Skills.Walk = ReadFinite(reader, 0f, 1f, "walk");
            int n = ProceduralRig.BoneCount;
            for (int i = 0; i < n; i++) Angle[i] = ReadFinite(reader, -16f, 16f, "angle");
            for (int i = 0; i < n; i++) Target[i] = ReadFinite(reader, -16f, 16f, "target");
            for (int i = 0; i < n; i++) _safe[i] = Angle[i];
            Refresh();
            Remeasure();
        }

        static float ReadFinite(BinaryReader reader, float min, float max, string label)
        {
            float value = reader.ReadSingle();
            if (float.IsNaN(value) || float.IsInfinity(value) || value < min || value > max)
                throw new InvalidDataException("Invalid skeleton " + label + ".");
            return value;
        }
    }
}
