using System;
using System.Numerics;
using DreamMachine.Elements;

namespace DreamMachine.Body
{
    /// <summary>Per-ear timing and level on top of <see cref="ImpactHearing"/>. Playback is not produced here.</summary>
    public readonly struct BinauralEvent
    {
        public readonly AuditoryCue Cue;
        public readonly float LeftLevel, RightLevel, ItdSeconds, Transmission;

        public BinauralEvent(AuditoryCue cue, float leftLevel, float rightLevel, float itdSeconds, float transmission)
        {
            Cue = cue;
            LeftLevel = leftLevel;
            RightLevel = rightLevel;
            ItdSeconds = itdSeconds;
            Transmission = transmission;
        }

        public float Ild => LeftLevel - RightLevel;
    }

    public readonly struct PhonemeEvent
    {
        public readonly int Tick;
        public readonly byte Id;
        public readonly float Level;

        public PhonemeEvent(int tick, byte id, float level)
        {
            Tick = tick;
            Id = id;
            Level = level;
        }
    }

    /// <summary>Wall muffling. Return 1 for open air and below 1 when the coarse grid blocks the path.</summary>
    public interface ISoundOcclusion
    {
        float Transmission(Vector3 source, Vector3 head);
    }

    /// <summary>Human speakers and headphones. Learners do not read this.</summary>
    public interface IHumanPlayback
    {
        void Offer(int tick, byte phoneme, float level);
    }

    public sealed class NoHumanPlayback : IHumanPlayback
    {
        public void Offer(int tick, byte phoneme, float level) { }
    }

    public static class BinauralHearing
    {
        public const float EarHalfSpan = 0.065f;
        public const float SoundSpeed = 343f;

        /// <summary>
        /// Level, bearing, and threshold come from <see cref="ImpactHearing.Hear"/>.
        /// ITD is the ear path difference. Positive ITD means the left ear is closer.
        /// </summary>
        public static bool TryHear(SurfaceImpact impact, Vector3 head, float yawDegrees, int birthSeed,
            ISoundOcclusion occlusion, out BinauralEvent heard)
        {
            float transmission = occlusion == null ? 1f : occlusion.Transmission(impact.Point, head);
            if (transmission < 0f) transmission = 0f;
            if (transmission > 1f) transmission = 1f;
            AuditoryCue? cue = ImpactHearing.Hear(impact, head, yawDegrees, birthSeed, transmission);
            if (cue == null)
            {
                heard = default;
                return false;
            }
            Ears(head, yawDegrees, out Vector3 left, out Vector3 right);
            float leftLevel = Level(ImpactHearing.Hear(impact, left, yawDegrees, birthSeed, transmission));
            float rightLevel = Level(ImpactHearing.Hear(impact, right, yawDegrees, birthSeed, transmission));
            float itd = (Distance(impact.Point, right) - Distance(impact.Point, left)) / SoundSpeed;
            heard = new BinauralEvent(cue.Value, leftLevel, rightLevel, itd, transmission);
            return true;
        }

        static void Ears(Vector3 head, float yawDegrees, out Vector3 left, out Vector3 right)
        {
            float yaw = yawDegrees * (MathF.PI / 180f);
            float rx = MathF.Cos(yaw) * EarHalfSpan;
            float rz = -MathF.Sin(yaw) * EarHalfSpan;
            right = new Vector3(head.X + rx, head.Y, head.Z + rz);
            left = new Vector3(head.X - rx, head.Y, head.Z - rz);
        }

        static float Level(AuditoryCue? cue) => cue.HasValue ? cue.Value.Level : 0f;

        static float Distance(Vector3 a, Vector3 b)
        {
            float dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
            return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }

    /// <summary>Samples up to eight cells of <see cref="ElementGrid"/> between source and head. Wood, stone, and ice muffle.</summary>
    public sealed class GridOcclusion : ISoundOcclusion
    {
        public const float SolidMuffle = 0.15f;
        public const int MaxSteps = 8;
        readonly ElementGrid _grid;
        readonly float _halfExtent;

        public GridOcclusion(ElementGrid grid, float halfExtent)
        {
            _grid = grid;
            _halfExtent = halfExtent;
        }

        public float Transmission(Vector3 source, Vector3 head)
        {
            if (_grid == null || _halfExtent <= 0f) return 1f;
            _grid.CellAt(source.X, source.Z, _halfExtent, out int x0, out int y0);
            _grid.CellAt(head.X, head.Z, _halfExtent, out int x1, out int y1);
            int span = Math.Abs(x1 - x0);
            int spanY = Math.Abs(y1 - y0);
            if (spanY > span) span = spanY;
            int steps = span > MaxSteps ? MaxSteps : span;
            for (int i = 1; i < steps; i++)
            {
                int x = x0 + (x1 - x0) * i / steps;
                int y = y0 + (y1 - y0) * i / steps;
                byte material = _grid.Material[_grid.Index(x, y)];
                if (material == ElementGrid.Wood || material == ElementGrid.Stone || material == ElementGrid.IceBlock)
                    return SolidMuffle;
            }
            return 1f;
        }
    }

    /// <summary>Phoneme events for every simulated tick. The time dial does not drop entries, and this buffer holds no audio samples.</summary>
    public sealed class PhonemeStream
    {
        public const int Capacity = 32;
        readonly PhonemeEvent[] _events = new PhonemeEvent[Capacity];
        int _start, _count;

        public int Count => _count;

        public void Push(int tick, byte phoneme, float level)
        {
            if (_count == Capacity) _start = (_start + 1) % Capacity;
            else _count++;
            _events[(_start + _count - 1) % Capacity] = new PhonemeEvent(tick, phoneme, level);
        }

        public PhonemeEvent At(int index) => _events[(_start + index) % Capacity];
    }
}
