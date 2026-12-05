using System;

namespace DreamMachine.Body
{
    public struct SelfTouch
    {
        public int PatchA;
        public int PatchB;
        public float Gap;
    }

    /// <summary>
    /// Joint ranges and non-adjacent bone capsules. Pair list is built once.
    /// Patch ids match <see cref="BodySegment"/> for the bones that exist.
    /// </summary>
    public static class BodyClearance
    {
        public const float PenetrationSlop = 0.001f;
        public const float TouchBand = 0.008f;
        public static readonly byte[] PairA;
        public static readonly byte[] PairB;
        public static readonly int PairCount;

        static readonly int[] PatchId =
        {
            (int)BodySegment.Pelvis,
            (int)BodySegment.Torso,
            (int)BodySegment.Neck,
            (int)BodySegment.Head,
            (int)BodySegment.LeftUpperArm,
            (int)BodySegment.LeftForearm,
            (int)BodySegment.LeftHand,
            (int)BodySegment.RightUpperArm,
            (int)BodySegment.RightForearm,
            (int)BodySegment.RightHand,
            (int)BodySegment.LeftThigh,
            (int)BodySegment.LeftShin,
            (int)BodySegment.LeftFoot,
            (int)BodySegment.RightThigh,
            (int)BodySegment.RightShin,
            (int)BodySegment.RightFoot
        };

        static readonly float[] BabyMin =
        {
            0f, -0.5f, -0.7f, -0.6f,
            -1.4f, 0f, -0.7f, -1.4f, 0f, -0.7f,
            -0.9f, 0f, -0.8f, -0.9f, 0f, -0.8f
        };
        static readonly float[] BabyMax =
        {
            0f, 1.5f, 0.9f, 0.8f,
            2.4f, 2.15f, 0.9f, 2.4f, 2.15f, 0.9f,
            2.4f, 2.5f, 0.6f, 2.4f, 2.5f, 0.6f
        };
        static readonly float[] AdultMin =
        {
            0f, -0.35f, -0.55f, -0.45f,
            -1.15f, -0.12f, -0.6f, -1.15f, -0.12f, -0.6f,
            -0.5f, 0f, -0.7f, -0.5f, 0f, -0.7f
        };
        static readonly float[] AdultMax =
        {
            0f, 1.5f, 0.75f, 0.65f,
            2.7f, 2.55f, 0.8f, 2.7f, 2.55f, 0.8f,
            2.1f, 2.4f, 0.5f, 2.1f, 2.4f, 0.5f
        };

        static BodyClearance()
        {
            int count = 0;
            int n = ProceduralRig.BoneCount;
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                    if (!Adjacent(i, j)) count++;
            PairA = new byte[count];
            PairB = new byte[count];
            PairCount = count;
            int w = 0;
            for (int i = 0; i < n; i++)
            {
                for (int j = i + 1; j < n; j++)
                {
                    if (Adjacent(i, j)) continue;
                    PairA[w] = (byte)i;
                    PairB[w] = (byte)j;
                    w++;
                }
            }
        }

        public static bool Adjacent(int a, int b)
        {
            return ProceduralRig.Parent[a] == b || ProceduralRig.Parent[b] == a;
        }

        public static int Patch(int bone) => PatchId[bone];

        public static float Age01(ProceduralRig rig)
        {
            float t = rig.DevelopmentDays / HumanoidAnatomy.AdultAgeDays;
            if (t < 0f) return 0f;
            if (t > 1f) return 1f;
            return t;
        }

        public static void Limits(int bone, float age01, out float min, out float max)
        {
            min = BabyMin[bone] + (AdultMin[bone] - BabyMin[bone]) * age01;
            max = BabyMax[bone] + (AdultMax[bone] - BabyMax[bone]) * age01;
        }

        public static float Clamp(int bone, float age01, float angle)
        {
            Limits(bone, age01, out float min, out float max);
            if (angle < min) return min;
            if (angle > max) return max;
            return angle;
        }

        public static float Radius(ProceduralRig rig, int bone)
        {
            float skin = rig.StandingHeight * 0.005f;
            if (bone == (int)ProceduralBone.Pelvis) return rig.HipWidth * 0.16f + skin;
            float len = rig.Length[bone];
            if (bone == (int)ProceduralBone.Head) return len * 0.2f + skin;
            if (bone == (int)ProceduralBone.Spine) return len * 0.11f + skin;
            return len * 0.12f + skin;
        }

        public static int CountOverlaps(ProceduralMotor motor)
        {
            if (motor == null) return 0;
            int count = 0;
            for (int p = 0; p < PairCount; p++)
            {
                int a = PairA[p];
                int b = PairB[p];
                if (Adjacent(a, b)) continue;
                if (Gap(motor, a, b) < -PenetrationSlop) count++;
            }
            return count;
        }

        public static float MaxPenetration(ProceduralMotor motor, SelfTouch[] touches, ref int touchCount, int touchCapacity)
        {
            touchCount = 0;
            float worst = 0f;
            for (int p = 0; p < PairCount; p++)
            {
                int a = PairA[p];
                int b = PairB[p];
                float gap = Gap(motor, a, b);
                if (gap < -PenetrationSlop)
                {
                    float depth = -gap;
                    if (depth > worst) worst = depth;
                    continue;
                }
                if (gap <= TouchBand && touchCount < touchCapacity && touches != null)
                {
                    touches[touchCount].PatchA = Patch(a);
                    touches[touchCount].PatchB = Patch(b);
                    touches[touchCount].Gap = gap;
                    touchCount++;
                }
            }
            return worst;
        }

        public static float Gap(ProceduralMotor motor, int a, int b)
        {
            Capsule(motor, a, out float a0x, out float a0y, out float a0z, out float a1x, out float a1y, out float a1z);
            Capsule(motor, b, out float b0x, out float b0y, out float b0z, out float b1x, out float b1y, out float b1z);
            float dist = SegmentDistance(a0x, a0y, a0z, a1x, a1y, a1z, b0x, b0y, b0z, b1x, b1y, b1z);
            return dist - Radius(motor.Rig, a) - Radius(motor.Rig, b);
        }

        static void Capsule(ProceduralMotor motor, int bone, out float x0, out float y0, out float z0, out float x1, out float y1, out float z1)
        {
            if (bone == (int)ProceduralBone.Pelvis)
            {
                float h = motor.Rig.HipWidth * 0.2f;
                x0 = 0f; y0 = -h; z0 = 0f;
                x1 = 0f; y1 = h; z1 = 0f;
                return;
            }
            float jx = motor.JointX[bone], jy = motor.JointY[bone], jz = motor.JointZ[bone];
            float ex = motor.EndX[bone], ey = motor.EndY[bone], ez = motor.EndZ[bone];
            x0 = jx + (ex - jx) * 0.18f;
            y0 = jy + (ey - jy) * 0.18f;
            z0 = jz + (ez - jz) * 0.18f;
            x1 = jx + (ex - jx) * 0.82f;
            y1 = jy + (ey - jy) * 0.82f;
            z1 = jz + (ez - jz) * 0.82f;
        }

        static float SegmentDistance(
            float ax, float ay, float az, float bx, float by, float bz,
            float cx, float cy, float cz, float dx, float dy, float dz)
        {
            float ux = bx - ax, uy = by - ay, uz = bz - az;
            float vx = dx - cx, vy = dy - cy, vz = dz - cz;
            float wx = ax - cx, wy = ay - cy, wz = az - cz;
            float a = ux * ux + uy * uy + uz * uz;
            float b = ux * vx + uy * vy + uz * vz;
            float c = vx * vx + vy * vy + vz * vz;
            float d = ux * wx + uy * wy + uz * wz;
            float e = vx * wx + vy * wy + vz * wz;
            float s, t;
            float denom = a * c - b * b;
            if (a <= 1e-10f && c <= 1e-10f) { s = 0f; t = 0f; }
            else if (a <= 1e-10f)
            {
                s = 0f;
                t = Clamp01(e / c);
            }
            else if (c <= 1e-10f)
            {
                t = 0f;
                s = Clamp01(-d / a);
            }
            else if (denom <= 1e-10f)
            {
                s = 0f;
                t = Clamp01(e / c);
            }
            else
            {
                s = Clamp01((b * e - c * d) / denom);
                t = (b * s + e) / c;
                if (t < 0f) { t = 0f; s = Clamp01(-d / a); }
                else if (t > 1f) { t = 1f; s = Clamp01((b - d) / a); }
            }
            float px = ax + s * ux - (cx + t * vx);
            float py = ay + s * uy - (cy + t * vy);
            float pz = az + s * uz - (cz + t * vz);
            return (float)Math.Sqrt(px * px + py * py + pz * pz);
        }

        static float Clamp01(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }
    }
}
