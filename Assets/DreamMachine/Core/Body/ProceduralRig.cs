using System;

namespace DreamMachine.Body
{
    /// <summary>Parent-before-child humanoid bones. Lengths come from <see cref="HumanoidAnatomy"/>.</summary>
    public enum ProceduralBone : byte
    {
        Pelvis = 0,
        Spine,
        Neck,
        Head,
        LeftUpperArm,
        LeftForearm,
        LeftHand,
        RightUpperArm,
        RightForearm,
        RightHand,
        LeftThigh,
        LeftShin,
        LeftFoot,
        RightThigh,
        RightShin,
        RightFoot,
        Count
    }

    /// <summary>
    /// Baby-sized bone lengths. Growth samples the shared anatomy curve and advances only while sleeping.
    /// </summary>
    public sealed class ProceduralRig
    {
        public const int BoneCount = (int)ProceduralBone.Count;
        public const float HeelFraction = 0.32f;

        public static readonly string[] Names =
        {
            "pelvis", "spine", "neck", "head",
            "leftUpperArm", "leftForearm", "leftHand",
            "rightUpperArm", "rightForearm", "rightHand",
            "leftThigh", "leftShin", "leftFoot",
            "rightThigh", "rightShin", "rightFoot"
        };

        public static readonly sbyte[] Parent =
        {
            -1,
            (sbyte)ProceduralBone.Pelvis,
            (sbyte)ProceduralBone.Spine,
            (sbyte)ProceduralBone.Neck,
            (sbyte)ProceduralBone.Spine,
            (sbyte)ProceduralBone.LeftUpperArm,
            (sbyte)ProceduralBone.LeftForearm,
            (sbyte)ProceduralBone.Spine,
            (sbyte)ProceduralBone.RightUpperArm,
            (sbyte)ProceduralBone.RightForearm,
            (sbyte)ProceduralBone.Pelvis,
            (sbyte)ProceduralBone.LeftThigh,
            (sbyte)ProceduralBone.LeftShin,
            (sbyte)ProceduralBone.Pelvis,
            (sbyte)ProceduralBone.RightThigh,
            (sbyte)ProceduralBone.RightShin
        };

        /// <summary>Rest direction in rig space: +X forward, +Y up. Positive hinge swings this toward +X.</summary>
        public static readonly float[] RestX =
        {
            0f, 0f, 0f, 0f,
            0f, 0f, 0f, 0f, 0f, 0f,
            0f, 0f, 1f, 0f, 0f, 1f
        };

        public static readonly float[] RestY =
        {
            1f, 1f, 1f, 1f,
            -1f, -1f, -1f, -1f, -1f, -1f,
            -1f, -1f, 0f, -1f, -1f, 0f
        };

        /// <summary>Placeholder mass per metre. Not a measured inertia.</summary>
        public static readonly float[] Density =
        {
            0f, 1.2f, 0.8f, 2.4f,
            1f, 0.9f, 0.45f, 1f, 0.9f, 0.45f,
            1.3f, 1.1f, 0.5f, 1.3f, 1.1f, 0.5f
        };

        public readonly HumanoidAnatomy Anatomy;
        public readonly float[] Length;
        public readonly float[] Mass;
        public readonly float[] AttachZ;
        public float DevelopmentDays;
        public float StandingHeight;
        public float HipWidth;
        public float ShoulderWidth;
        public float HalfSupport;

        public ProceduralRig(int birthSeed)
        {
            Anatomy = new HumanoidAnatomy(birthSeed);
            Length = new float[BoneCount];
            Mass = new float[BoneCount];
            AttachZ = new float[BoneCount];
            Apply(Anatomy.AtAge(0f));
        }

        public float HeadFraction => Length[(int)ProceduralBone.Head] / StandingHeight;

        /// <summary>Awake time does not change lengths. Sleep time samples the anatomy curve once per call.</summary>
        public void Advance(float days, bool sleeping)
        {
            if (!sleeping || days <= 0f || DevelopmentDays >= HumanoidAnatomy.AdultAgeDays) return;
            float next = DevelopmentDays + days;
            if (next > HumanoidAnatomy.AdultAgeDays) next = HumanoidAnatomy.AdultAgeDays;
            DevelopmentDays = next;
            Apply(Anatomy.AtAge(DevelopmentDays));
        }

        /// <summary>Puts growth back to a saved age and rebuilds lengths, mass, and capsule size from it.</summary>
        internal void RestoreDevelopment(float days)
        {
            DevelopmentDays = days;
            Apply(Anatomy.AtAge(days));
        }

        /// <summary>Writes joint and end points. Caller owns every buffer. No allocation.</summary>
        public void Pose(float[] local, float[] world, float[] jx, float[] jy, float[] jz, float[] ex, float[] ey, float[] ez)
        {
            for (int i = 0; i < BoneCount; i++)
            {
                int parent = Parent[i];
                float angle = local[i];
                if (parent >= 0) angle += world[parent];
                world[i] = angle;
                float c = (float)Math.Cos(angle);
                float s = (float)Math.Sin(angle);
                float dx = RestX[i] * c + RestY[i] * s;
                float dy = -RestX[i] * s + RestY[i] * c;
                float ox = parent < 0 ? 0f : ex[parent];
                float oy = parent < 0 ? 0f : ey[parent];
                float oz = (parent < 0 ? 0f : ez[parent]) + AttachZ[i];
                float length = Length[i];
                if (i == (int)ProceduralBone.LeftFoot || i == (int)ProceduralBone.RightFoot)
                {
                    float heel = HeelFraction * length;
                    jx[i] = ox - dx * heel;
                    jy[i] = oy - dy * heel;
                    jz[i] = oz;
                    ex[i] = jx[i] + dx * length;
                    ey[i] = jy[i] + dy * length;
                    ez[i] = oz;
                }
                else
                {
                    jx[i] = ox;
                    jy[i] = oy;
                    jz[i] = oz;
                    ex[i] = ox + dx * length;
                    ey[i] = oy + dy * length;
                    ez[i] = oz;
                }
            }
        }

        void Apply(HumanoidDimensions d)
        {
            StandingHeight = d.Height;
            HipWidth = d.HipWidth;
            ShoulderWidth = d.ShoulderWidth;
            Length[(int)ProceduralBone.Pelvis] = 0f;
            Length[(int)ProceduralBone.Spine] = d.Torso;
            Length[(int)ProceduralBone.Neck] = d.Neck;
            Length[(int)ProceduralBone.Head] = d.Head;
            Length[(int)ProceduralBone.LeftUpperArm] = Length[(int)ProceduralBone.RightUpperArm] = d.UpperArm;
            Length[(int)ProceduralBone.LeftForearm] = Length[(int)ProceduralBone.RightForearm] = d.Forearm;
            Length[(int)ProceduralBone.LeftHand] = Length[(int)ProceduralBone.RightHand] = d.Hand;
            Length[(int)ProceduralBone.LeftThigh] = Length[(int)ProceduralBone.RightThigh] = d.Thigh;
            float shin = d.Shin + d.AnkleHeight;
            Length[(int)ProceduralBone.LeftShin] = Length[(int)ProceduralBone.RightShin] = shin;
            Length[(int)ProceduralBone.LeftFoot] = Length[(int)ProceduralBone.RightFoot] = d.Foot;
            for (int i = 0; i < BoneCount; i++) AttachZ[i] = 0f;
            AttachZ[(int)ProceduralBone.LeftUpperArm] = d.ShoulderWidth * 0.5f;
            AttachZ[(int)ProceduralBone.RightUpperArm] = -d.ShoulderWidth * 0.5f;
            AttachZ[(int)ProceduralBone.LeftThigh] = d.HipWidth * 0.5f;
            AttachZ[(int)ProceduralBone.RightThigh] = -d.HipWidth * 0.5f;
            for (int i = 0; i < BoneCount; i++) Mass[i] = Length[i] * Density[i];
            Mass[(int)ProceduralBone.Pelvis] = d.HipWidth * 1.2f;
            HalfSupport = (d.HipWidth > d.Head ? d.HipWidth : d.Head) * 0.5f;
        }
    }
}
