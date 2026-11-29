using System;
using System.Numerics;

namespace DreamMachine.Body
{
    public enum ImpactSurface : byte { Floor, Shelf }
    public enum ImpactMaterial : byte { Reference, Wood }
    public enum ImpactExposure : byte { Natural, Silent, AcousticBarrier, OpaqueScreen }
    public enum ImpactLookSite : byte { Direction, Floor, Shelf }

    internal readonly struct SoundLookCandidate
    {
        public readonly ImpactLookSite Site;
        public readonly Vector2 Target;
        public readonly float Confidence, Score;
        public SoundLookCandidate(ImpactLookSite site, Vector2 target, float confidence, float score)
        { Site = site; Target = target; Confidence = confidence; Score = score; }
    }

    // Research/physics payload. Only Hear() may turn a source into a learner observation.
    public readonly struct SurfaceImpact
    {
        public readonly int Tick, Substep;
        public readonly Vector3 Point, Normal;
        public readonly float Impulse, ApproachSpeed;
        public readonly ImpactSurface Surface;
        public readonly ImpactMaterial Material;

        public SurfaceImpact(int tick, int substep, Vector3 point, Vector3 normal, float impulse,
            float approachSpeed, ImpactSurface surface, ImpactMaterial material = ImpactMaterial.Reference)
        {
            Tick = tick; Substep = substep; Point = point; Normal = normal;
            Impulse = impulse; ApproachSpeed = approachSpeed; Surface = surface; Material = material;
        }

        public float Strength => Math.Clamp((Material == ImpactMaterial.Wood ? 13f : 20f) * Impulse * (1f + ApproachSpeed), 0f, 3f);
        public float DecaySeconds => Material == ImpactMaterial.Wood
            ? (Surface == ImpactSurface.Shelf ? .047f : .026f)
            : (Surface == ImpactSurface.Shelf ? .065f : .035f);
    }

    public readonly struct AuditoryCue
    {
        public readonly int Tick;
        public readonly float Bearing, Uncertainty, Level, Duration;
        public readonly bool Bright;
        public readonly BodySegment Receiver => BodySegment.Head;

        internal AuditoryCue(int tick, float bearing, float uncertainty, float level, float duration, bool bright)
        { Tick = tick; Bearing = bearing; Uncertainty = uncertainty; Level = level; Duration = duration; Bright = bright; }
    }

    public static class ImpactHearing
    {
        const float RadToDeg = 180f / MathF.PI;
        public const float Threshold = .016f;

        public static AuditoryCue? Hear(SurfaceImpact impact, Vector3 head, float yaw, int birthSeed, float transmission)
        {
            var delta = impact.Point - head;
            float level = impact.Strength * (.90f + .20f * (unchecked((uint)birthSeed * 2654435761u) % 101) / 100f)
                * transmission / (.36f + delta.LengthSquared());
            if (!float.IsFinite(level) || level < Threshold) return null;

            float uncertainty = Math.Clamp(17f / (1f + 40f * level), 4f, 14f);
            uint jitter = unchecked((uint)(impact.Tick * 1664525 + birthSeed * 1013904223));
            jitter ^= jitter >> 11;
            float bias = ((jitter & 255u) / 127.5f - 1f) * (.22f * uncertainty);
            float bearing = Wrap(MathF.Atan2(delta.X, delta.Z) * RadToDeg - yaw);
            bearing = Wrap(2f * MathF.Round((bearing + bias) * .5f));
            return new AuditoryCue(impact.Tick, bearing, uncertainty, level, impact.DecaySeconds,
                impact.DecaySeconds >= .05f);
        }

        public static float Wrap(float angle) => MathF.IEEERemainder(angle, 360f);
    }
}
