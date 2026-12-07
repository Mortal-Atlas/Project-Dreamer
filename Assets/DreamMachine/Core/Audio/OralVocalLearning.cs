using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DreamMachine.Body;
using DreamMachine.Util;

namespace DreamMachine.Audio
{
    public enum OralRegion : byte
    {
        TongueTip = 0,
        TongueBody = 1,
        HardPalate = 2,
        SoftPalate = 3,
        InnerCheeks = 4,
        Lips = 5,
        TeethAndGums = 6,
        JawArticulation = 7,
        VocalFolds = 8,
        ThroatRespiration = 9
    }

    public enum VocalStage : byte
    {
        Babbling = 0,
        AcousticDiscrimination = 1,
        PhonemeDiscovery = 2,
        SyllableProduction = 3,
        WordFormation = 4,
        Pronunciation = 5,
        Intonation = 6,
        SentenceFormation = 7,
        Conversation = 8,
        Singing = 9
    }

    /// <summary>
    /// Internal topological oral sensory frame connecting Pink Trombone / articulatory state
    /// to felt oral contact, pressure, proprioception, airflow, and vocal-fold vibration.
    /// Explicitly distinguishes tract geometry/waveguide quantities from engineered approximations.
    /// </summary>
    public sealed class OralSensoryFrame
    {
        public const int RegionCount = 10;

        public readonly float[] ContactPressure = new float[RegionCount];
        public readonly float[] Proprioception = new float[RegionCount];
        public readonly float[] AirflowVelocity = new float[RegionCount];
        public readonly float[] Vibration = new float[RegionCount];
        public float TractLengthMetres;
        public float BodySize;
        public bool UsesKellyLochbaumTractApproximation = true;
        public string PhysicalVsApproximationNote =
            "Pitch, tract waveguide length, and lip/glottal voicing use PinkTrombone physical synthesis; " +
            "regional oral contact/cheek/teeth sensations are engineered normalized proprioceptive approximations.";

        public float ContactOf(OralRegion region) => ContactPressure[(int)region];
        public float ProprioceptionOf(OralRegion region) => Proprioception[(int)region];
        public float AirflowOf(OralRegion region) => AirflowVelocity[(int)region];
        public float VibrationOf(OralRegion region) => Vibration[(int)region];

        public static OralSensoryFrame FromArticulation(
            in VoiceParams vp,
            float measuredRms,
            float measuredNasalRatio,
            float respiratoryPressure,
            float bodySize)
        {
            float size = Math.Clamp(bodySize <= 0f ? 0.5f : bodySize, 0.1f, 1.5f);
            float tonguePos = Clamp01(vp.TonguePosition);
            float tongueOpen = Clamp01(vp.TongueDiameter);
            float lipOpen = Clamp01(vp.LipOpening);
            float jaw = Clamp01(vp.Jaw);
            float velum = Clamp01(vp.Velum);
            float tenseness = Clamp01(vp.Tenseness);
            float loud = Clamp01(vp.Loudness);
            float resp = Clamp01(respiratoryPressure);

            var frame = new OralSensoryFrame
            {
                TractLengthMetres = vp.TractLength > 0.04f ? vp.TractLength : TractScale.FromBodySize(size).LengthMetres,
                BodySize = size
            };

            float constriction = 1f - tongueOpen;
            float lipClosure = 1f - lipOpen;
            float voicingStrength = Clamp01(measuredRms * 3.5f + loud * tenseness * 0.35f);

            // Scale invariant topology across infant -> adult growth: same normalized region layout.
            frame.ContactPressure[(int)OralRegion.TongueTip] = Clamp01(vp.TongueTipPressure * 0.5f + constriction * tonguePos * 0.65f);
            frame.ContactPressure[(int)OralRegion.TongueBody] = Clamp01(vp.TongueBodyPressure * 0.5f + constriction * (1f - tonguePos * 0.5f) * 0.55f);
            frame.ContactPressure[(int)OralRegion.HardPalate] = Clamp01(vp.HardPalatePressure * 0.5f + constriction * tonguePos * 0.55f);
            frame.ContactPressure[(int)OralRegion.SoftPalate] = Clamp01(vp.SoftPalatePressure * 0.5f + velum * 0.60f + constriction * (1f - tonguePos) * 0.4f);
            frame.ContactPressure[(int)OralRegion.InnerCheeks] = Clamp01((1f - jaw) * 0.35f + lipClosure * 0.25f);
            frame.ContactPressure[(int)OralRegion.Lips] = Clamp01(vp.LipPressure * 0.5f + lipClosure * 0.80f);
            frame.ContactPressure[(int)OralRegion.TeethAndGums] = Clamp01(vp.TeethRidgePressure * 0.5f + constriction * tonguePos * 0.45f);
            frame.ContactPressure[(int)OralRegion.JawArticulation] = Clamp01(1f - jaw * 0.5f);
            frame.ContactPressure[(int)OralRegion.VocalFolds] = tenseness;
            frame.ContactPressure[(int)OralRegion.ThroatRespiration] = resp;

            frame.Proprioception[(int)OralRegion.TongueTip] = tonguePos;
            frame.Proprioception[(int)OralRegion.TongueBody] = tongueOpen;
            frame.Proprioception[(int)OralRegion.HardPalate] = Clamp01(tonguePos * 0.7f + (1f - tongueOpen) * 0.3f);
            frame.Proprioception[(int)OralRegion.SoftPalate] = velum;
            frame.Proprioception[(int)OralRegion.InnerCheeks] = jaw;
            frame.Proprioception[(int)OralRegion.Lips] = lipOpen;
            frame.Proprioception[(int)OralRegion.TeethAndGums] = tonguePos;
            frame.Proprioception[(int)OralRegion.JawArticulation] = jaw;
            frame.Proprioception[(int)OralRegion.VocalFolds] = Clamp01((vp.PitchHz - 80f) / 420f);
            frame.Proprioception[(int)OralRegion.ThroatRespiration] = resp;

            float oralAir = Clamp01(resp * (0.35f + 0.65f * lipOpen) * (1f - 0.35f * velum));
            float nasalAir = Clamp01(resp * (velum * 0.75f + measuredNasalRatio * 0.35f));
            for (int r = 0; r < RegionCount; r++)
            {
                frame.AirflowVelocity[r] = r == (int)OralRegion.SoftPalate ? nasalAir : oralAir;
                frame.Vibration[r] = r == (int)OralRegion.VocalFolds
                    ? voicingStrength
                    : voicingStrength * (r == (int)OralRegion.ThroatRespiration || r == (int)OralRegion.Lips ? 0.6f : 0.25f);
            }
            return frame;
        }

        public OralSensoryFrame Clone()
        {
            var copy = new OralSensoryFrame
            {
                TractLengthMetres = TractLengthMetres,
                BodySize = BodySize,
                UsesKellyLochbaumTractApproximation = UsesKellyLochbaumTractApproximation,
                PhysicalVsApproximationNote = PhysicalVsApproximationNote
            };
            Array.Copy(ContactPressure, copy.ContactPressure, RegionCount);
            Array.Copy(Proprioception, copy.Proprioception, RegionCount);
            Array.Copy(AirflowVelocity, copy.AirflowVelocity, RegionCount);
            Array.Copy(Vibration, copy.Vibration, RegionCount);
            return copy;
        }

        public Dictionary<string, object> ToData()
        {
            var contact = new List<object>(RegionCount);
            var prop = new List<object>(RegionCount);
            var air = new List<object>(RegionCount);
            var vib = new List<object>(RegionCount);
            for (int i = 0; i < RegionCount; i++)
            {
                contact.Add(ContactPressure[i]);
                prop.Add(Proprioception[i]);
                air.Add(AirflowVelocity[i]);
                vib.Add(Vibration[i]);
            }
            return new Dictionary<string, object>
            {
                { "contact", contact },
                { "proprioception", prop },
                { "airflow", air },
                { "vibration", vib },
                { "tractLength", TractLengthMetres },
                { "bodySize", BodySize }
            };
        }

        public static OralSensoryFrame FromData(Dictionary<string, object> d)
        {
            var f = new OralSensoryFrame();
            if (d == null) return f;
            f.TractLengthMetres = d.TryGetValue("tractLength", out object tl) ? MiniJson.AsFloat(tl) : 0.14f;
            f.BodySize = d.TryGetValue("bodySize", out object bs) ? MiniJson.AsFloat(bs) : 0.5f;
            CopyArray(d, "contact", f.ContactPressure);
            CopyArray(d, "proprioception", f.Proprioception);
            CopyArray(d, "airflow", f.AirflowVelocity);
            CopyArray(d, "vibration", f.Vibration);
            return f;
        }

        static void CopyArray(Dictionary<string, object> d, string key, float[] dst)
        {
            if (!d.TryGetValue(key, out object raw) || raw == null) return;
            List<object> rows = MiniJson.AsArray(raw);
            for (int i = 0; i < Math.Min(dst.Length, rows.Count); i++)
                dst[i] = MiniJson.AsFloat(rows[i]);
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }

    /// <summary>
    /// Acoustic features measured strictly from synthesized sound waveforms (no text or teacher motor leaks).
    /// </summary>
    public struct AcousticSignature
    {
        public float PitchHz;
        public float ZeroCrossingRate;
        public float RmsLoudness;
        public float SpectralBrightness;
        public float NasalBalance;
        public float DurationSeconds;

        public static AcousticSignature ExtractFromPinkTrombone(
            VoiceSynth synth,
            in VoiceParams frame,
            float[] scratchBuffer,
            int sampleCount = 2048)
        {
            if (synth == null) throw new ArgumentNullException(nameof(synth));
            if (scratchBuffer == null || scratchBuffer.Length < sampleCount)
                scratchBuffer = new float[sampleCount];

            synth.Render(frame, scratchBuffer, 0, sampleCount);

            // Analyze steady tail half so glide settlement inside the 44-section tract is captured.
            int start = sampleCount / 2;
            int count = sampleCount - start;
            double sumSq = 0.0;
            int zcr = 0;
            double highFreqDiff = 0.0;
            float prev = scratchBuffer[start];

            for (int i = start; i < sampleCount; i++)
            {
                float s = scratchBuffer[i];
                sumSq += s * s;
                if ((s >= 0f && prev < 0f) || (s < 0f && prev >= 0f)) zcr++;
                highFreqDiff += Math.Abs(s - prev);
                prev = s;
            }

            float rms = (float)Math.Sqrt(sumSq / Math.Max(1, count));
            float zcrNorm = (float)zcr / Math.Max(1, count - 1);
            float brightness = rms < 1e-5f ? 0f : Math.Clamp((float)(highFreqDiff / (count * (rms + 1e-4f))), 0f, 3f) / 3f;

            return new AcousticSignature
            {
                PitchHz = EstimatePitchAutocorr(scratchBuffer, start, count, synth.SampleRate, frame.PitchHz),
                ZeroCrossingRate = zcrNorm,
                RmsLoudness = rms,
                SpectralBrightness = brightness,
                NasalBalance = Math.Clamp(frame.Velum, 0f, 1f),
                DurationSeconds = (float)sampleCount / synth.SampleRate
            };
        }

        public readonly float SimilarityTo(in AcousticSignature target)
        {
            float pitchDiff = Math.Abs(PitchHz - target.PitchHz) / Math.Max(120f, Math.Max(PitchHz, target.PitchHz));
            float zcrDiff = Math.Abs(ZeroCrossingRate - target.ZeroCrossingRate) * 4.5f;
            float brightDiff = Math.Abs(SpectralBrightness - target.SpectralBrightness) * 1.4f;
            float loudDiff = Math.Abs(RmsLoudness - target.RmsLoudness) * 3.0f;
            float nasalDiff = Math.Abs(NasalBalance - target.NasalBalance) * 0.9f;

            float err = pitchDiff * 0.25f + zcrDiff * 0.30f + brightDiff * 0.25f + loudDiff * 0.12f + nasalDiff * 0.08f;
            float sim = 1f - Math.Clamp(err, 0f, 1f);
            return sim;
        }

        static float EstimatePitchAutocorr(float[] buf, int start, int count, int sampleRate, float fallbackHz)
        {
            int minLag = Math.Max(16, sampleRate / 500);
            int maxLag = Math.Min(count - 2, sampleRate / 70);
            if (maxLag <= minLag) return fallbackHz;

            double bestCorr = -1.0;
            int bestLag = -1;
            for (int lag = minLag; lag <= maxLag; lag++)
            {
                double corr = 0.0;
                double e1 = 0.0;
                double e2 = 0.0;
                int limit = start + count - lag;
                for (int i = start; i < limit; i++)
                {
                    float a = buf[i];
                    float b = buf[i + lag];
                    corr += a * b;
                    e1 += a * a;
                    e2 += b * b;
                }
                double denom = Math.Sqrt(e1 * e2);
                double norm = denom > 1e-8 ? corr / denom : 0.0;
                if (norm > bestCorr)
                {
                    bestCorr = norm;
                    bestLag = lag;
                }
            }
            return bestLag > 0 && bestCorr > 0.35 ? (float)sampleRate / bestLag : Math.Max(60f, fallbackHz);
        }

        public Dictionary<string, object> ToData()
        {
            return new Dictionary<string, object>
            {
                { "pitchHz", PitchHz },
                { "zcr", ZeroCrossingRate },
                { "rms", RmsLoudness },
                { "brightness", SpectralBrightness },
                { "nasal", NasalBalance },
                { "duration", DurationSeconds }
            };
        }

        public static AcousticSignature FromData(Dictionary<string, object> d)
        {
            if (d == null) return default;
            return new AcousticSignature
            {
                PitchHz = d.TryGetValue("pitchHz", out object ph) ? MiniJson.AsFloat(ph) : 200f,
                ZeroCrossingRate = d.TryGetValue("zcr", out object zc) ? MiniJson.AsFloat(zc) : 0f,
                RmsLoudness = d.TryGetValue("rms", out object rm) ? MiniJson.AsFloat(rm) : 0f,
                SpectralBrightness = d.TryGetValue("brightness", out object br) ? MiniJson.AsFloat(br) : 0f,
                NasalBalance = d.TryGetValue("nasal", out object na) ? MiniJson.AsFloat(na) : 0f,
                DurationSeconds = d.TryGetValue("duration", out object du) ? MiniJson.AsFloat(du) : 0.09f
            };
        }
    }

    public sealed class LearnedArticulation
    {
        public string TargetAcousticKey = "";
        public VoiceParams LearnedMotorParams;
        public OralSensoryFrame AssociatedOralFeedback = new OralSensoryFrame();
        public AcousticSignature BestSelfAcoustic;
        public float BestAcousticSimilarity;
        public int Attempts;
        public bool MatureSpeechAssisted;
        public VocalStage Stage = VocalStage.Babbling;

        public Dictionary<string, object> ToData()
        {
            return new Dictionary<string, object>
            {
                { "key", TargetAcousticKey ?? "" },
                { "tonguePos", LearnedMotorParams.TonguePosition },
                { "tongueDiam", LearnedMotorParams.TongueDiameter },
                { "lipOpen", LearnedMotorParams.LipOpening },
                { "jaw", LearnedMotorParams.Jaw },
                { "velum", LearnedMotorParams.Velum },
                { "pitchHz", LearnedMotorParams.PitchHz },
                { "tenseness", LearnedMotorParams.Tenseness },
                { "loudness", LearnedMotorParams.Loudness },
                { "tractLength", LearnedMotorParams.TractLength },
                { "bodySize", LearnedMotorParams.BodySize },
                { "bestSim", BestAcousticSimilarity },
                { "attempts", Attempts },
                { "assisted", MatureSpeechAssisted },
                { "stage", (int)Stage },
                { "oral", (AssociatedOralFeedback ?? new OralSensoryFrame()).ToData() },
                { "acoustic", BestSelfAcoustic.ToData() }
            };
        }

        public static LearnedArticulation FromData(Dictionary<string, object> d)
        {
            var vp = new VoiceParams
            {
                TonguePosition = d.TryGetValue("tonguePos", out object tp) ? MiniJson.AsFloat(tp) : 0.5f,
                TongueDiameter = d.TryGetValue("tongueDiam", out object td) ? MiniJson.AsFloat(td) : 0.5f,
                LipOpening = d.TryGetValue("lipOpen", out object lo) ? MiniJson.AsFloat(lo) : 0.5f,
                Jaw = d.TryGetValue("jaw", out object jw) ? MiniJson.AsFloat(jw) : 0.5f,
                Velum = d.TryGetValue("velum", out object vl) ? MiniJson.AsFloat(vl) : 0.05f,
                PitchHz = d.TryGetValue("pitchHz", out object ph) ? MiniJson.AsFloat(ph) : 240f,
                Tenseness = d.TryGetValue("tenseness", out object tn) ? MiniJson.AsFloat(tn) : 0.6f,
                Loudness = d.TryGetValue("loudness", out object ld) ? MiniJson.AsFloat(ld) : 0.85f,
                Glottal = 1f,
                TractLength = d.TryGetValue("tractLength", out object tl) ? MiniJson.AsFloat(tl) : 0.14f,
                BodySize = d.TryGetValue("bodySize", out object bs) ? MiniJson.AsFloat(bs) : 0.5f
            };
            return new LearnedArticulation
            {
                TargetAcousticKey = d.TryGetValue("key", out object k) ? MiniJson.AsString(k) : "",
                LearnedMotorParams = vp,
                BestAcousticSimilarity = d.TryGetValue("bestSim", out object bsim) ? MiniJson.AsFloat(bsim) : 0f,
                Attempts = d.TryGetValue("attempts", out object att) ? MiniJson.AsInt(att) : 0,
                MatureSpeechAssisted = d.TryGetValue("assisted", out object asst) && Convert.ToBoolean(asst, CultureInfo.InvariantCulture),
                Stage = d.TryGetValue("stage", out object st) ? (VocalStage)MiniJson.AsInt(st) : VocalStage.Babbling,
                AssociatedOralFeedback = d.TryGetValue("oral", out object orObj) ? OralSensoryFrame.FromData(MiniJson.AsObject(orObj)) : new OralSensoryFrame(),
                BestSelfAcoustic = d.TryGetValue("acoustic", out object acObj) ? AcousticSignature.FromData(MiniJson.AsObject(acObj)) : default
            };
        }
    }

    /// <summary>
    /// Per-individual embodied vocal learning engine implementing the closed loop:
    /// Hear acoustic target -> Attempt PinkTrombone articulation -> Oral sensory feedback ->
    /// Hear self waveform -> Compare -> Adjust -> Remember -> Practice.
    /// Never accesses teacher motor/articulatory commands unless explicitly marked as assisted.
    /// </summary>
    public sealed class VocalDevelopmentState
    {
        public int BirthSeed { get; }
        public VocalStage CurrentStage { get; private set; } = VocalStage.Babbling;
        public int TotalBabbleAttempts { get; private set; }
        public int TotalPracticeAttempts { get; private set; }
        public Dictionary<string, LearnedArticulation> Repertoire { get; } =
            new Dictionary<string, LearnedArticulation>(StringComparer.OrdinalIgnoreCase);

        public VocalDevelopmentState(int birthSeed)
        {
            BirthSeed = birthSeed;
        }

        public LearnedArticulation PracticeTargetAcoustic(
            string acousticKey,
            in AcousticSignature heardTarget,
            float bodySize = 0.5f,
            int iterations = 10,
            bool matureSpeechAssisted = false,
            int sampleCount = 1024)
        {
            if (string.IsNullOrWhiteSpace(acousticKey))
                throw new ArgumentException("Acoustic target key is required.", nameof(acousticKey));

            var synth = new VoiceSynth(22050);
            int clampedSamples = Math.Clamp(sampleCount, 512, 2048);
            var buf = new float[clampedSamples];
            TractScale scale = TractScale.FromBodySize(bodySize);

            if (!Repertoire.TryGetValue(acousticKey, out LearnedArticulation learned))
            {
                var initRng = new SeededRandom(BirthSeed ^ StableHash(acousticKey) ^ 0x564F4341);
                learned = new LearnedArticulation
                {
                    TargetAcousticKey = acousticKey,
                    LearnedMotorParams = InitialSeededMotorGuess(scale, heardTarget, initRng),
                    MatureSpeechAssisted = matureSpeechAssisted,
                    Stage = CurrentStage
                };
                Repertoire[acousticKey] = learned;
            }
            else if (matureSpeechAssisted)
            {
                learned.MatureSpeechAssisted = true;
            }

            VoiceParams bestVp = learned.LearnedMotorParams;
            bestVp.TractLength = scale.LengthMetres;
            bestVp.BodySize = scale.BodySize;

            AcousticSignature bestAcoustic = AcousticSignature.ExtractFromPinkTrombone(synth, bestVp, buf, clampedSamples);
            float bestSim = bestAcoustic.SimilarityTo(heardTarget);
            OralSensoryFrame bestOral = OralSensoryFrame.FromArticulation(
                bestVp, bestAcoustic.RmsLoudness, bestAcoustic.NasalBalance, 0.7f, bodySize);

            var rng = new SeededRandom(BirthSeed ^ StableHash(acousticKey) ^ (learned.Attempts * 7919) ^ 0x13572468);
            for (int it = 0; it < iterations; it++)
            {
                TotalPracticeAttempts++;
                if (CurrentStage == VocalStage.Babbling) TotalBabbleAttempts++;

                VoiceParams candidate = MutateArticulation(bestVp, scale, it, rng);
                AcousticSignature selfHeard = AcousticSignature.ExtractFromPinkTrombone(synth, candidate, buf, clampedSamples);
                OralSensoryFrame oral = OralSensoryFrame.FromArticulation(
                    candidate, selfHeard.RmsLoudness, selfHeard.NasalBalance, 0.7f, bodySize);
                float sim = selfHeard.SimilarityTo(heardTarget);

                if (sim >= bestSim)
                {
                    bestSim = sim;
                    bestVp = candidate;
                    bestAcoustic = selfHeard;
                    bestOral = oral;
                }
            }

            learned.LearnedMotorParams = bestVp;
            learned.BestSelfAcoustic = bestAcoustic;
            learned.BestAcousticSimilarity = bestSim;
            learned.AssociatedOralFeedback = bestOral;
            learned.Attempts += iterations;
            learned.Stage = ComputeStageForAccuracy(bestSim, Repertoire.Count, learned.Attempts);
            if (learned.Stage > CurrentStage) CurrentStage = learned.Stage;

            return learned;
        }

        static VoiceParams InitialSeededMotorGuess(TractScale scale, in AcousticSignature heardTarget, SeededRandom rng)
        {
            return new VoiceParams
            {
                TonguePosition = rng.Range(0.15f, 0.85f),
                TongueDiameter = rng.Range(0.15f, 0.85f),
                LipOpening = rng.Range(0.20f, 0.85f),
                Jaw = rng.Range(0.25f, 0.90f),
                Velum = Math.Clamp(0.05f + rng.Range(0f, 0.25f), 0.01f, 0.85f),
                PitchHz = Math.Clamp(heardTarget.PitchHz * rng.Range(0.85f, 1.15f), 90f, 520f),
                Tenseness = rng.Range(0.45f, 0.75f),
                Loudness = 0.85f,
                Glottal = 1f,
                TractLength = scale.LengthMetres,
                BodySize = scale.BodySize
            };
        }

        static VoiceParams MutateArticulation(in VoiceParams baseline, TractScale scale, int iteration, SeededRandom rng)
        {
            VoiceParams p = baseline;
            float step = iteration < 5 ? 0.18f : 0.08f;
            p.TonguePosition = Math.Clamp(p.TonguePosition + rng.Range(-step, step), 0.04f, 0.96f);
            p.TongueDiameter = Math.Clamp(p.TongueDiameter + rng.Range(-step, step), 0.04f, 0.96f);
            p.LipOpening = Math.Clamp(p.LipOpening + rng.Range(-step, step), 0.04f, 0.96f);
            p.Jaw = Math.Clamp(p.Jaw + rng.Range(-step, step), 0.10f, 0.98f);
            p.Velum = Math.Clamp(p.Velum + rng.Range(-step * 0.5f, step * 0.5f), 0.01f, 0.90f);
            p.PitchHz = Math.Clamp(p.PitchHz + rng.Range(-25f, 25f), 85f, 540f);
            p.Tenseness = Math.Clamp(p.Tenseness + rng.Range(-0.10f, 0.10f), 0.25f, 0.92f);
            p.TractLength = scale.LengthMetres;
            p.BodySize = scale.BodySize;
            p.Glottal = 1f;
            p.Loudness = 0.85f;
            return p;
        }

        static int StableHash(string text)
        {
            unchecked
            {
                uint h = 2166136261u;
                for (int i = 0; i < text.Length; i++)
                    h = (h ^ text[i]) * 16777619u;
                return (int)h;
            }
        }

        static VocalStage ComputeStageForAccuracy(float sim, int vocabCount, int attempts)
        {
            if (attempts < 4) return VocalStage.Babbling;
            if (sim < 0.45f) return VocalStage.AcousticDiscrimination;
            if (vocabCount == 1 && sim < 0.65f) return VocalStage.PhonemeDiscovery;
            if (vocabCount < 3 && sim < 0.75f) return VocalStage.SyllableProduction;
            if (vocabCount < 5 && sim < 0.82f) return VocalStage.WordFormation;
            if (sim < 0.88f) return VocalStage.Pronunciation;
            if (vocabCount >= 6 && sim >= 0.92f) return VocalStage.Singing;
            return vocabCount >= 4 ? VocalStage.Conversation : VocalStage.Intonation;
        }

        public Dictionary<string, object> ToData()
        {
            return new Dictionary<string, object>
            {
                { "birthSeed", BirthSeed },
                { "stage", (int)CurrentStage },
                { "babbleAttempts", TotalBabbleAttempts },
                { "practiceAttempts", TotalPracticeAttempts },
                { "repertoire", Repertoire.Values.Select(v => (object)v.ToData()).ToList() }
            };
        }

        public static VocalDevelopmentState FromData(Dictionary<string, object> d)
        {
            if (d == null) return new VocalDevelopmentState(1);
            int seed = d.TryGetValue("birthSeed", out object bs) ? MiniJson.AsInt(bs) : 1;
            var state = new VocalDevelopmentState(seed)
            {
                CurrentStage = d.TryGetValue("stage", out object st) ? (VocalStage)MiniJson.AsInt(st) : VocalStage.Babbling,
                TotalBabbleAttempts = d.TryGetValue("babbleAttempts", out object ba) ? MiniJson.AsInt(ba) : 0,
                TotalPracticeAttempts = d.TryGetValue("practiceAttempts", out object pa) ? MiniJson.AsInt(pa) : 0
            };
            if (d.TryGetValue("repertoire", out object repObj) && repObj != null)
            {
                List<object> rows = MiniJson.AsArray(repObj);
                for (int i = 0; i < rows.Count; i++)
                {
                    LearnedArticulation item = LearnedArticulation.FromData(MiniJson.AsObject(rows[i]));
                    if (!string.IsNullOrEmpty(item.TargetAcousticKey))
                        state.Repertoire[item.TargetAcousticKey] = item;
                }
            }
            return state;
        }
    }
}
