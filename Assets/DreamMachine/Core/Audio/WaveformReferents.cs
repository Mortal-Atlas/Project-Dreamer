using System;
using System.Collections.Generic;
using DreamMachine.Development;

namespace DreamMachine.Audio
{
    /// <summary>Experimental acoustic imitation at a fixed sample rate. This receiver accepts only PCM and perceptual cues.</summary>
    public sealed class WaveformReferents
    {
        public const int SampleRate = 16000;
        static readonly int[] Bands = { 310, 440, 620, 880, 1240, 1750, 2470, 3490, 4940 };
        const int FrameCount = 6;
        const int MaxExposures = 24;
        readonly List<(float[] Features, SensoryFeatureCue Cue)> _exposures = new List<(float[], SensoryFeatureCue)>();

        public bool Observe(float[] samples, in SensoryFeatureCue visibleCue, bool jointAttention)
        {
            if (!jointAttention || visibleCue.VisualSalience < .2f || _exposures.Count >= MaxExposures) return false;
            var features = Analyze(samples);
            if (features == null) return false;
            _exposures.Add((features, visibleCue));
            return true;
        }

        public bool Interpret(float[] samples, SensoryFeatureCue[] candidates, out int selection, out float margin)
        {
            selection = -1;
            margin = 0f;
            if (candidates == null || candidates.Length < 2) return false;
            var features = Analyze(samples);
            if (features == null || _exposures.Count == 0) return false;
            float best = float.PositiveInfinity, next = float.PositiveInfinity;
            for (int option = 0; option < candidates.Length; option++)
            {
                float closest = float.PositiveInfinity;
                int observations = 0;
                foreach (var exposure in _exposures)
                {
                    if (exposure.Cue.Similarity(candidates[option]) < .87f) continue;
                    observations++;
                    float difference = 0f;
                    for (int i = 0; i < features.Length; i++)
                        difference += Math.Abs(features[i] - exposure.Features[i]);
                    closest = Math.Min(closest, difference / features.Length);
                }
                if (observations < 2) continue;
                if (closest < best) { next = best; best = closest; selection = option; }
                else next = Math.Min(closest, next);
            }
            if (float.IsFinite(next)) margin = next - best;
            if (selection >= 0 && best < .30f && margin > .009f) return true;
            selection = -1;
            return false;
        }

        static float[] Analyze(float[] samples)
        {
            if (samples == null || samples.Length < 1024 || samples.Length > SampleRate * 3) return null;
            double power = 0;
            foreach (float sample in samples)
            {
                if (!float.IsFinite(sample)) return null;
                power += sample * sample;
            }
            if (power / samples.Length < .000004) return null;
            var features = new float[Bands.Length * FrameCount];
            for (int frame = 0; frame < FrameCount; frame++)
            {
                const int length = 400;
                int center = (2 * frame + 1) * samples.Length / (FrameCount * 2);
                int start = Math.Clamp(center - length / 2, 0, samples.Length - length);
                double sum = 0;
                for (int band = 0; band < Bands.Length; band++)
                {
                    double response = 0;
                    for (int offset = -1; offset <= 1; offset++)
                    {
                        double factor = 2 * Math.Cos(2 * Math.PI * Bands[band] * (1 + offset * .09) / SampleRate);
                        double previous = 0, before = 0;
                        for (int i = 0; i < length; i++)
                        {
                            double window = 1 - Math.Abs(2.0 * i / (length - 1) - 1);
                            double current = samples[start + i] * window + factor * previous - before;
                            before = previous;
                            previous = current;
                        }
                        response += Math.Sqrt(Math.Max(0, before * before + previous * previous - factor * previous * before));
                    }
                    features[frame * Bands.Length + band] = (float)response;
                    sum += response;
                }
                if (sum <= .0001) continue;
                for (int band = 0; band < Bands.Length; band++)
                    features[frame * Bands.Length + band] /= (float)sum;
            }
            return features;
        }
    }
}
