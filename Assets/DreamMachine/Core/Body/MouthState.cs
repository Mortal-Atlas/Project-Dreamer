namespace DreamMachine.Body
{
    /// <summary>VRoid/VRM A I U E O weights. Not a mesh pose.</summary>
    public struct VowelWeights
    {
        public float A, I, U, E, O;
    }

    /// <summary>
    /// Shared mouth contract. Segment buffer is allocated once by <see cref="Create"/>.
    /// feature/senses should import this file at merge. Do not fork a second mouth type.
    /// Skin map ids 0..19 are body segments. Mouth ids stay at 32..39.
    /// </summary>
    public struct MouthState
    {
        public const int SegmentCount = 44;
        public const int PatchBase = 32;
        public const int UpperLipId = 32;
        public const int LowerLipId = 33;
        public const int TongueTipId = 34;
        public const int TongueBodyId = 35;
        public const int TeethRidgeId = 36;
        public const int HardPalateId = 37;
        public const int SoftPalateId = 38;
        public const int JawId = 39;

        public const float PainCap = 1f;
        public const float PainThreshold = 0.4f;
        public const float PainDecayPerSecond = 0.5f;

        public float[] Segments;
        public float TonguePosition;
        public float TongueDiameter;
        public float LipOpening;
        public float Jaw;
        public float Velum;

        public float LipPressure;
        public float TongueTipPressure;
        public float TongueBodyPressure;
        public float TeethRidgePressure;
        public float HardPalatePressure;
        public float SoftPalatePressure;
        public float JawPressure;

        public float LipPain;
        public float TongueTipPain;
        public float TongueBodyPain;
        public float TeethRidgePain;
        public float HardPalatePain;
        public float SoftPalatePain;
        public float JawPain;

        public static MouthState Create()
        {
            return new MouthState { Segments = new float[SegmentCount] };
        }

        public float PressureOf(int patchId)
        {
            if (patchId == UpperLipId || patchId == LowerLipId) return LipPressure;
            if (patchId == TongueTipId) return TongueTipPressure;
            if (patchId == TongueBodyId) return TongueBodyPressure;
            if (patchId == TeethRidgeId) return TeethRidgePressure;
            if (patchId == HardPalateId) return HardPalatePressure;
            if (patchId == SoftPalateId) return SoftPalatePressure;
            if (patchId == JawId) return JawPressure;
            return 0f;
        }

        /// <summary>Felt pose: tongue position, tongue diameter, lip opening, jaw, velum.</summary>
        public int CopyProprioception(float[] destination)
        {
            if (destination == null || destination.Length < 5) return 0;
            destination[0] = TonguePosition;
            destination[1] = TongueDiameter;
            destination[2] = LipOpening;
            destination[3] = Jaw;
            destination[4] = Velum;
            return 5;
        }

        public void Refresh()
        {
            if (Segments == null || Segments.Length < SegmentCount) return;
            float lip = Unit(LipOpening);
            float jaw = Unit(Jaw);
            float velum = Unit(Velum);
            float diameter = Unit(TongueDiameter);
            float front = Unit(TonguePosition);
            float ridge = front > 0.65f ? diameter : 0.85f + 0.15f * jaw;
            float hard = front > 0.4f ? 0.25f + 0.75f * diameter : 0.9f;
            float body = front < 0.6f ? diameter : 0.8f + 0.2f * jaw;
            float tip = front > 0.55f ? diameter : 0.8f + 0.2f * jaw;
            for (int i = 0; i < 6; i++) Segments[i] = lip;
            for (int i = 6; i < 13; i++) Segments[i] = ridge;
            for (int i = 13; i < 23; i++) Segments[i] = hard;
            for (int i = 23; i < 31; i++) Segments[i] = velum;
            for (int i = 31; i < 38; i++) Segments[i] = body;
            for (int i = 38; i < 42; i++) Segments[i] = tip;
            Segments[42] = jaw;
            Segments[43] = jaw;
            LipPressure = Closure(0, 6);
            TeethRidgePressure = Closure(6, 13);
            HardPalatePressure = Closure(13, 23);
            SoftPalatePressure = Closure(23, 31);
            TongueBodyPressure = Closure(31, 38);
            TongueTipPressure = Closure(38, 42);
            JawPressure = Closure(42, 44);
        }

        public void Tick(float dt)
        {
            Refresh();
            if (dt < 0f) dt = 0f;
            float drop = PainDecayPerSecond * dt;
            LipPain = Bump(LipPain, LipPressure, drop);
            TongueTipPain = Bump(TongueTipPain, TongueTipPressure, drop);
            TongueBodyPain = Bump(TongueBodyPain, TongueBodyPressure, drop);
            TeethRidgePain = Bump(TeethRidgePain, TeethRidgePressure, drop);
            HardPalatePain = Bump(HardPalatePain, HardPalatePressure, drop);
            SoftPalatePain = Bump(SoftPalatePain, SoftPalatePressure, drop);
            JawPain = Bump(JawPain, JawPressure, drop);
        }

        public static VowelWeights BlendVowels(in MouthState mouth)
        {
            float jaw = Unit(mouth.Jaw);
            float lip = Unit(mouth.LipOpening);
            float front = Unit(mouth.TonguePosition);
            float back = 1f - front;
            float a = jaw * lip;
            float i = front * lip * (1f - 0.6f * jaw);
            float u = back * (1f - lip);
            float e = front * (1f - 0.3f * lip) * (1f - 0.5f * jaw);
            float o = back * jaw * (1f - lip);
            float sum = a + i + u + e + o;
            if (sum > 1f)
            {
                float scale = 1f / sum;
                a *= scale;
                i *= scale;
                u *= scale;
                e *= scale;
                o *= scale;
            }
            return new VowelWeights { A = a, I = i, U = u, E = e, O = o };
        }

        float Closure(int start, int end)
        {
            float worst = 0f;
            for (int i = start; i < end; i++)
            {
                float contact = 1f - Segments[i];
                if (contact < 0f) contact = 0f;
                if (contact > worst) worst = contact;
            }
            return worst;
        }

        static float Bump(float pain, float pressure, float drop)
        {
            pain -= drop;
            if (pain < 0f) pain = 0f;
            float signal = pressure - PainThreshold;
            if (signal < 0f) signal = 0f;
            if (signal > PainCap) signal = PainCap;
            if (signal > pain) pain = signal;
            if (pain > PainCap) pain = PainCap;
            return pain;
        }

        static float Unit(float value)
        {
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }
    }

    /// <summary>Picks the nearest speakers for sample playback. Everyone else stays an event.</summary>
    public static class VoiceRenderGate
    {
        public const int DefaultNearest = 8;

        public static int MarkNearest(float[] distance, int count, byte[] render, int nearest)
        {
            if (nearest <= 0) nearest = DefaultNearest;
            if (distance == null || render == null || count <= 0) return 0;
            if (count > distance.Length) count = distance.Length;
            if (count > render.Length) count = render.Length;
            for (int i = 0; i < count; i++) render[i] = 0;
            int limit = nearest < count ? nearest : count;
            int marked = 0;
            for (int pick = 0; pick < limit; pick++)
            {
                int best = -1;
                float bestDistance = 0f;
                for (int i = 0; i < count; i++)
                {
                    if (render[i] != 0) continue;
                    if (best >= 0 && distance[i] >= bestDistance) continue;
                    best = i;
                    bestDistance = distance[i];
                }
                if (best < 0) break;
                render[best] = 1;
                marked++;
            }
            return marked;
        }
    }
}
