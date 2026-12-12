using System;
using System.Collections.Generic;
using DreamMachine.Util;

namespace DreamMachine.Body
{
    public enum SomaticChannel : byte
    {
        NormalForce, ShearForce, Wetness, MotorActivation, Fatigue, BreathRate, HeartRate, Discomfort
    }

    public enum SomaticOrigin : byte { Physical, Remembered, Imagined }
    public enum SomaticSource : byte { PalmCollision, ParkSkin, Physiology, Recall, Dream }

    public static class SomaticSite
    {
        public const int Heart = 32, Lungs = 33, MuscleSystem = 34, Interoception = 35;
        public static string Describe(int site) => site switch
        {
            Heart => "Heart", Lungs => "Lungs", MuscleSystem => "Muscle system", Interoception => "Interoception",
            >= 64 => ((BodySegment)((site - 64) / 16)) + " patch " + (site - 64) % 16,
            _ => "Unmapped"
        };

        public static int Skin(BodySegment segment, int patch = 0) => (int)segment * 16 + Math.Clamp(patch, 0, 15) + 64;
    }

    public readonly struct SomaticSample
    {
        public readonly int Site;
        public readonly SomaticChannel Channel;
        public readonly SomaticOrigin Origin;
        public readonly SomaticSource Source;
        public readonly long Milliseconds;
        public readonly float Value, Baseline, Duration, Confidence;

        internal SomaticSample(int site, SomaticChannel channel, SomaticOrigin origin, SomaticSource source,
            long milliseconds, float value, float baseline, float duration, float confidence)
        {
            Site = site;
            Channel = channel;
            Origin = origin;
            Source = source;
            Milliseconds = milliseconds;
            Value = value;
            Baseline = baseline;
            Duration = duration;
            Confidence = confidence;
        }

        public string Unit => Channel switch
        {
            SomaticChannel.NormalForce or SomaticChannel.ShearForce => "N",
            SomaticChannel.BreathRate => "breaths/min",
            SomaticChannel.HeartRate => "beats/min",
            _ => "normalized"
        };
    }

    // Runtime observations use bounded streams. Autobiographical experiences remain in Library III.
    public sealed class SomaticField
    {
        public const int SamplesPerStream = 24;
        const int MaxStreams = 60;
        readonly SortedDictionary<int, List<SomaticSample>> _streams = new SortedDictionary<int, List<SomaticSample>>();

        static int Key(int site, SomaticChannel channel, SomaticOrigin origin) => (site << 8) | ((int)channel << 2) | (int)origin;

        public IReadOnlyList<SomaticSample> Trace(int site, SomaticChannel channel, SomaticOrigin origin = SomaticOrigin.Physical) =>
            _streams.TryGetValue(Key(site, channel, origin), out var stream) ? stream : Array.Empty<SomaticSample>();

        public IEnumerable<SomaticSample> Latest
        {
            get
            {
                foreach (var stream in _streams.Values) yield return stream[stream.Count - 1];
            }
        }

        public bool Record(int site, SomaticChannel channel, long milliseconds, float value, float baseline,
            float duration, float confidence, SomaticSource source)
        {
            var origin = source switch
            {
                SomaticSource.Recall => SomaticOrigin.Remembered,
                SomaticSource.Dream => SomaticOrigin.Imagined,
                _ => SomaticOrigin.Physical
            };
            if (site < 0 || site >= 384 || milliseconds < 0 || (uint)channel > (uint)SomaticChannel.Discomfort ||
                (uint)source > (uint)SomaticSource.Dream || !float.IsFinite(value) || !float.IsFinite(baseline) ||
                !float.IsFinite(duration) || !float.IsFinite(confidence) || duration <= 0f) return false;
            int key = Key(site, channel, origin);
            if (!_streams.TryGetValue(key, out var stream))
            {
                if (_streams.Count == MaxStreams) return false;
                _streams.Add(key, stream = new List<SomaticSample>(SamplesPerStream));
            }
            if (stream.Count > 0 && milliseconds <= stream[stream.Count - 1].Milliseconds) return false;
            if (stream.Count == SamplesPerStream) stream.RemoveAt(0);
            stream.Add(new SomaticSample(site, channel, origin, source, milliseconds, value, baseline,
                duration, Math.Clamp(confidence, 0f, 1f)));
            return true;
        }

        internal List<object> ToData()
        {
            var rows = new List<object>();
            foreach (var stream in _streams.Values)
            foreach (var sample in stream)
                rows.Add(new object[] { sample.Site, (int)sample.Channel, (int)sample.Source, sample.Milliseconds,
                    sample.Value, sample.Baseline, sample.Duration, sample.Confidence });
            return rows;
        }

        internal static SomaticField FromData(object data)
        {
            var field = new SomaticField();
            foreach (var row in MiniJson.AsArray(data))
            {
                var r = MiniJson.AsArray(row);
                field.Record(MiniJson.AsInt(r[0]), (SomaticChannel)MiniJson.AsInt(r[1]),
                    Convert.ToInt64(r[3], System.Globalization.CultureInfo.InvariantCulture),
                    MiniJson.AsFloat(r[4]), MiniJson.AsFloat(r[5]), MiniJson.AsFloat(r[6]), MiniJson.AsFloat(r[7]),
                    (SomaticSource)MiniJson.AsInt(r[2]));
            }
            return field;
        }
    }
}
