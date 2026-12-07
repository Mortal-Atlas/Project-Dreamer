using System;
using System.Collections.Generic;
using DreamMachine.Util;

namespace DreamMachine.Wetware
{
    public enum DevelopmentalSeason : byte
    {
        Spring = 0,
        Summer = 1,
        Autumn = 2,
        Winter = 3
    }

    public enum SymphonicStreamMode : byte
    {
        Structured = 0,
        TemporallyShuffled = 1,
        RepetitiveLowVariation = 2,
        DiverseStructured = 3
    }

    /// <summary>
    /// Four overlapping, temporally structured experience streams inspired by orchestral sections
    /// (functional developmental analogy, NOT hardcoded instrument-to-neuron anatomy).
    /// </summary>
    public struct SymphonicExperienceFrame
    {
        public float PercussionBody;
        public float PianoWoodwindsEnvironment;
        public float HornsCulture;
        public float StringsSocial;
        public DevelopmentalSeason Season;
        public float PhaseCoherence;
        public float Novelty;
        public float PredictionError;

        public readonly float TotalEnergy =>
            PercussionBody + PianoWoodwindsEnvironment + HornsCulture + StringsSocial;
    }

    /// <summary>
    /// Generates matched-energy symphonic experience sequences (Structured, TemporallyShuffled,
    /// RepetitiveLowVariation, DiverseStructured) across recurring seasonal developmental cycles
    /// and feeds them through ReciprocalWetwareBridge's trainable encoder without hardcoding regions.
    /// </summary>
    public static class SymphonicStreamScheduler
    {
        public static List<SymphonicExperienceFrame> GenerateStream(
            SymphonicStreamMode mode,
            int steps,
            int seed = 79)
        {
            if (steps < 1) throw new ArgumentOutOfRangeException(nameof(steps));
            var frames = new List<SymphonicExperienceFrame>(steps);

            for (int t = 0; t < steps; t++)
            {
                DevelopmentalSeason season = (DevelopmentalSeason)((t * 4 / Math.Max(4, steps)) % 4);
                float phase = (t % 24) / 24.0f * MathF.PI * 2f;
                float seasonMod = season == DevelopmentalSeason.Spring ? 0.12f
                    : season == DevelopmentalSeason.Summer ? 0.18f
                    : season == DevelopmentalSeason.Autumn ? 0.08f : 0.02f;

                float body, env, cul, soc, nov, predErr;
                if (mode == SymphonicStreamMode.RepetitiveLowVariation)
                {
                    body = 0.55f + 0.04f * MathF.Sin(phase);
                    env = 0.45f + 0.03f * MathF.Cos(phase);
                    cul = 0.40f;
                    soc = 0.45f;
                    nov = 0.10f;
                    predErr = 0.08f;
                }
                else if (mode == SymphonicStreamMode.DiverseStructured)
                {
                    body = Clamp01(0.55f + 0.25f * MathF.Sin(phase) + seasonMod * 0.4f);
                    env = Clamp01(0.50f + 0.32f * MathF.Sin(phase * 1.5f + 0.7f) + seasonMod);
                    cul = Clamp01(0.45f + 0.35f * MathF.Cos(phase * 0.75f + (int)season * 0.6f) + seasonMod);
                    soc = Clamp01(0.48f + 0.30f * MathF.Sin(phase * 2.0f + 1.3f));
                    nov = Clamp01(0.35f + 0.40f * MathF.Abs(MathF.Sin(phase * 1.25f)));
                    predErr = Clamp01(0.18f + 0.35f * MathF.Abs(MathF.Cos(phase * 0.5f)));
                }
                else
                {
                    // Structured baseline (also source multiset for TemporallyShuffled control).
                    body = Clamp01(0.56f + 0.22f * MathF.Sin(phase));
                    env = Clamp01(0.48f + 0.26f * MathF.Sin(phase + 0.6f) + seasonMod);
                    cul = Clamp01(0.42f + 0.28f * MathF.Cos(phase * 0.5f) + seasonMod);
                    soc = Clamp01(0.46f + 0.24f * MathF.Sin(phase * 1.5f + 1.0f));
                    nov = Clamp01(0.25f + 0.30f * MathF.Abs(MathF.Sin(phase)));
                    predErr = Clamp01(0.15f + 0.25f * MathF.Abs(MathF.Cos(phase)));
                }

                float coherence = 1f - Math.Abs(env - soc) * 0.5f;
                frames.Add(new SymphonicExperienceFrame
                {
                    PercussionBody = body,
                    PianoWoodwindsEnvironment = env,
                    HornsCulture = cul,
                    StringsSocial = soc,
                    Season = season,
                    PhaseCoherence = Clamp01(coherence),
                    Novelty = nov,
                    PredictionError = predErr
                });
            }

            if (mode == SymphonicStreamMode.TemporallyShuffled && frames.Count > 1)
            {
                // Energy-matched temporal shuffle control: exact identical multiset of frames, permuted order.
                var rng = new SeededRandom(seed);
                for (int i = frames.Count - 1; i > 0; i--)
                {
                    int j = rng.NextInt(i + 1);
                    SymphonicExperienceFrame tmp = frames[i];
                    frames[i] = frames[j];
                    frames[j] = tmp;
                }
            }

            return frames;
        }

        public static SymphonicExperienceFrame FromLiveExperience(
            float heartRate,
            float energy,
            float sensorySalience,
            float musicalActivity,
            float culturalPrior,
            float socialActivity,
            float predictionError,
            DevelopmentalSeason season)
        {
            float body = Clamp01(energy * 0.65f + Clamp01((heartRate - 50f) / 110f) * 0.35f);
            float env = Clamp01(sensorySalience);
            float cul = Clamp01(musicalActivity * 0.55f + culturalPrior * 0.45f);
            float soc = Clamp01(socialActivity);
            float coh = Clamp01(1f - Math.Abs(env - soc) * 0.45f - Math.Abs(body - cul) * 0.25f);
            return new SymphonicExperienceFrame
            {
                PercussionBody = body,
                PianoWoodwindsEnvironment = env,
                HornsCulture = cul,
                StringsSocial = soc,
                Season = season,
                PhaseCoherence = coh,
                Novelty = Clamp01(Math.Abs(env - culturalPrior) * 0.6f + musicalActivity * 0.4f),
                PredictionError = Clamp01(predictionError)
            };
        }

        public static void ApplyToBridge(
            ReciprocalWetwareBridge bridge,
            in SymphonicExperienceFrame frame,
            float dtSeconds = 0.05f)
        {
            if (bridge == null) throw new ArgumentNullException(nameof(bridge));

            float energy = Clamp01(frame.PercussionBody);
            float metabolicLoad = Clamp01(1f - frame.PercussionBody);
            float sensory = Clamp01(frame.PianoWoodwindsEnvironment * 0.85f + frame.Novelty * 0.15f);
            float cultural = Clamp01(frame.HornsCulture);
            float confidence = Clamp01(frame.StringsSocial * 0.65f + frame.PhaseCoherence * 0.35f);
            float uncertainty = Clamp01(frame.PredictionError);
            float frustration = Clamp01(frame.PredictionError * 0.5f);

            bridge.Advance(
                dtSeconds,
                energy: energy,
                hunger: metabolicLoad * 0.4f,
                thirst: metabolicLoad * 0.3f,
                sensorySalience: sensory,
                culturalPrior: cultural,
                livedConfidence: confidence,
                uncertainty: uncertainty,
                frustration: frustration);
        }

        public static float NeuralDifferentiation(ReciprocalWetwareBridge a, ReciprocalWetwareBridge b)
        {
            if (a == null || b == null) return 0f;
            float[] ratesA = a.CopyPopulationRates();
            float[] ratesB = b.CopyPopulationRates();
            int len = Math.Min(ratesA.Length, ratesB.Length);
            float diff = 0f;
            for (int i = 0; i < len; i++)
                diff += Math.Abs(ratesA[i] - ratesB[i]);
            float rateDiff = len == 0 ? 0f : diff / len;

            if (a.Backend is ConnectomeSubstrateBackend ca && b.Backend is ConnectomeSubstrateBackend cb)
                return rateDiff + ca.StructuralDivergenceFrom(cb);
            return rateDiff;
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
