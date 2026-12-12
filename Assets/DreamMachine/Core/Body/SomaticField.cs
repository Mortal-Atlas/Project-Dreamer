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

        public (float Pressure, float SpeedScale) RegulateGrip(int palmSite, long now, float pressure)
        {
            var normalTrace = Trace(palmSite, SomaticChannel.NormalForce);
            if (normalTrace.Count == 0) return (pressure, 1f);
            var normal = normalTrace[normalTrace.Count - 1];
            if (normal.Source != SomaticSource.PalmCollision || now < normal.Milliseconds ||
                now - normal.Milliseconds > 100L || normal.Confidence < .6f)
                return (pressure, 1f);
            var shearTrace = Trace(palmSite, SomaticChannel.ShearForce);
            float shear = shearTrace.Count > 0 && shearTrace[shearTrace.Count - 1].Milliseconds == normal.Milliseconds
                ? shearTrace[shearTrace.Count - 1].Value : 0f;
            // Protective feedback acts on observed contact. It does not infer a required target force from the object.
            float load = Math.Clamp((normal.Value - 1.8f) / 3.2f, 0f, 1f);
            float slipRisk = Math.Clamp((shear - .35f * normal.Value) / 1.25f, 0f, 1f);
            float corrected = Math.Clamp(pressure - .22f * load + .08f * slipRisk * (1f - load), .12f, .95f);
            return (corrected, 1f - Math.Max(.50f * load, .30f * slipRisk));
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
