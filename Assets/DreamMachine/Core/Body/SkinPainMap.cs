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
        public const int PatchCount = (int)BodySegment.Environment;

        readonly float[] _pressure = new float[PatchCount];
        readonly float[] _pain = new float[PatchCount];

        public float PressureOf(int patch) => (uint)patch >= (uint)PatchCount ? 0f : _pressure[patch];
        public float PainOf(int patch) => (uint)patch >= (uint)PatchCount ? 0f : _pain[patch];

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
