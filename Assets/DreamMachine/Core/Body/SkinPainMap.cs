using System;

namespace DreamMachine.Body
{
    /// <summary>
    /// Skin pressure and a capped pain signal. Pain fades on its own and is never scaled by a training rate.
    /// </summary>
    public sealed class SkinPainMap
    {
        public const float Cap = 1f;
        public const float Threshold = 0.4f;
        public const float DecayPerSecond = 0.5f;
        public const float ParesthesiaOnsetSeconds = 4.0f;
        public const float ParesthesiaCap = 0.85f;
        public const float ParesthesiaPressureThreshold = 0.25f;
        public const float ParesthesiaReleaseThreshold = 0.15f;
        public const int PatchCount = (int)BodySegment.Environment;

        readonly float[] _pressure = new float[PatchCount];
        readonly float[] _pain = new float[PatchCount];
        readonly float[] _compressionSeconds = new float[PatchCount];
        readonly float[] _paresthesia = new float[PatchCount];
        readonly float[] _tingle = new float[PatchCount];

        public float PressureOf(int patch) => (uint)patch >= (uint)PatchCount ? 0f : _pressure[patch];
        public float PainOf(int patch) => (uint)patch >= (uint)PatchCount ? 0f : _pain[patch];
        public float ParesthesiaOf(int patch) => (uint)patch >= (uint)PatchCount ? 0f : _paresthesia[patch];
        public float TingleOf(int patch) => (uint)patch >= (uint)PatchCount ? 0f : _tingle[patch];
        public float SensoryReliabilityOf(int patch) => 1f - 0.55f * ParesthesiaOf(patch);
        public float MotorReliabilityOf(int patch) => 1f - 0.40f * ParesthesiaOf(patch);

        public float MaxParesthesia
        {
            get
            {
                float max = 0f;
                for (int i = 0; i < PatchCount; i++)
                    if (_paresthesia[i] > max) max = _paresthesia[i];
                return max;
            }
        }

        public int MostAffectedPatch
        {
            get
            {
                int best = -1;
                float max = 0.01f;
                for (int i = 0; i < PatchCount; i++)
                    if (_paresthesia[i] > max) { max = _paresthesia[i]; best = i; }
                return best;
            }
        }

        public void SetPressure(int patch, float pressure)
        {
            if ((uint)patch >= (uint)PatchCount) return;
            if (pressure < 0f) pressure = 0f;
            _pressure[patch] = pressure;
            float signal = pressure - Threshold;
            if (signal < 0f) signal = 0f;
            if (signal > Cap) signal = Cap;
            if (signal > _pain[patch]) _pain[patch] = signal;
        }

        public void Tick(float dt)
        {
            if (dt <= 0f) return;
            float drop = DecayPerSecond * dt;
            for (int i = 0; i < PatchCount; i++)
            {
                float pain = _pain[i] - drop;
                if (pain < 0f) pain = 0f;
                if (pain > Cap) pain = Cap;
                _pain[i] = pain;

                float p = _pressure[i];
                if (p >= ParesthesiaPressureThreshold)
                {
                    _compressionSeconds[i] += dt;
                    if (_compressionSeconds[i] >= ParesthesiaOnsetSeconds)
                    {
                        float rate = Math.Min(0.45f, 0.14f + (p - ParesthesiaPressureThreshold) * 0.45f);
                        _paresthesia[i] = Math.Min(ParesthesiaCap, _paresthesia[i] + rate * dt);
                    }
                    _tingle[i] = Math.Max(0f, _tingle[i] - 0.35f * dt);
                }
                else if (p < ParesthesiaReleaseThreshold)
                {
                    _compressionSeconds[i] = 0f;
                    if (_paresthesia[i] > 0.001f)
                    {
                        float recovery = Math.Min(_paresthesia[i], 0.28f * dt);
                        _paresthesia[i] -= recovery;
                        _tingle[i] = Math.Min(0.75f, _tingle[i] + recovery * 1.4f);
                    }
                    else
                    {
                        _paresthesia[i] = 0f;
                        _tingle[i] = Math.Max(0f, _tingle[i] - 0.30f * dt);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Whether a seen contact and a felt patch name the same skin on the same tick.
    /// This does not score an illusion and does not change pain.
    /// </summary>
    public interface IRubberHandProbe
    {
        bool SameContact(int seenPatch, int feltPatch, int tickDelta);
    }

    public sealed class RubberHandStub : IRubberHandProbe
    {
        public bool SameContact(int seenPatch, int feltPatch, int tickDelta) =>
            seenPatch == feltPatch && tickDelta == 0;
    }
}
