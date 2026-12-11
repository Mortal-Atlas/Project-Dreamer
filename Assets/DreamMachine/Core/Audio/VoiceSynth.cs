using System;
using System.Threading;
using DreamMachine.Body;
using DreamMachine.Social;

namespace DreamMachine.Audio
{
    /// <summary>Individual anatomy and current vocal condition. Stable traits derive from the saved person and birth seed.</summary>
    public readonly struct VocalIdentity
    {
        public readonly Sex Sex;
        public readonly float DevelopmentDays, FoldLengthMetres, FoldTension, MinPitchHz, MaxPitchHz;
        public readonly float ResonanceHz, Timbre, Cadence, Expressiveness, BreathsPerMinute, RespiratoryEfficiency;
        public readonly float Fatigue, Soreness;
        public readonly string Accent;
        public readonly TractScale Tract;
        public readonly TractShape Articulation;

        public VocalIdentity(Sex sex, int seed, float age, TractScale anatomy, TractShape articulation,
            float breaths, float efficiency, float fatigue, float soreness)
        {
            Sex = sex;
            DevelopmentDays = age;
            Articulation = articulation;
            Fatigue = fatigue;
            Soreness = soreness;
            BreathsPerMinute = breaths;
            RespiratoryEfficiency = efficiency;
            Accent = "en-US";
            float individual = (unchecked((uint)seed * 2654435761u) >> 24) / 255f - .5f;
            float puberty = Math.Clamp((age / HumanoidAnatomy.AdultAgeDays - .62f) / .34f, 0f, 1f);
            bool male = sex == Sex.Male;
            float adultPitch = male ? 132f : 224f;
            float pitch = (anatomy.RestPitchHz * (1f - puberty) + adultPitch * puberty) * (1f + .18f * individual);
            float length = anatomy.LengthMetres * (1f + .08f * individual + (male ? .03f : -.10f) * puberty);
            Tract = new TractScale(anatomy.BodySize, length, pitch);
            FoldLengthMetres = .004f + (male ? .013f : .008f) * puberty + .001f * individual;
            FoldTension = .58f + .10f * individual + .10f * soreness;
            MinPitchHz = pitch * .76f;
            MaxPitchHz = pitch * 1.39f;
            ResonanceHz = 343f / (4f * length);
            Timbre = .50f + .24f * individual;
            Cadence = 1f + .12f * individual - .16f * fatigue - .10f * (1f - efficiency);
            Expressiveness = .82f + .20f * individual - .20f * soreness;
        }
    }

    /// <summary>One render frame. Plain floats so the audio thread can copy it without sharing a mouth array.</summary>
    public struct VoiceParams
    {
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
        public float Glottal;
        public float Oscillator;
        public float Noise;
        public float PitchHz;
        public float Loudness;
        public float Tenseness;
        public float TractLength;
        public float BodySize;
        public int Wave;

        public static void ApplyPhonemeArticulation(ref VoiceParams frame, in SpeechUtterance utt, float u,
            in TractScale size, float expressiveness = 1f)
        {
            byte[] phonemes = utt.Phonemes;
            byte tok = phonemes != null && phonemes.Length > 0
                ? phonemes[Math.Clamp((int)(u * phonemes.Length), 0, phonemes.Length - 1)]
                : (byte)1;

            float inflection = utt.Prosody switch
            {
                SpeechProsody.Encouraging => MathF.Sin(u * MathF.PI) * 24f + u * 16f,
                SpeechProsody.Warm => MathF.Sin(u * MathF.PI) * 14f,
                SpeechProsody.Descriptive => MathF.Cos(u * MathF.PI * 1.5f) * 10f,
                SpeechProsody.Calm => -8f * u,
                _ => MathF.Sin(u * MathF.PI * 2f) * 12f
            };
            frame.PitchHz = Math.Clamp(size.RestPitchHz + inflection * expressiveness, 75f, 520f);
            frame.Tenseness = 0.64f;

            if (tok == 0)
            {
                frame.Loudness *= 0.12f;
                frame.LipOpening = 0.15f;
                frame.Jaw = 0.25f;
                return;
            }
            if (tok <= 5) // Vowels: a, e, i, o, u
            {
                frame.TonguePosition = tok == 2 || tok == 3 ? 0.85f : tok == 1 ? 0.42f : 0.18f;
                frame.TongueDiameter = tok == 1 ? 0.84f : tok == 4 || tok == 5 ? 0.36f : 0.24f;
                frame.LipOpening = tok == 5 || tok == 4 ? 0.18f : 0.72f;
                frame.Jaw = tok == 1 ? 0.86f : 0.46f;
                frame.Velum = 0.02f;
                frame.Noise = 0.03f;
            }
            else if (tok <= 7) // Nasals: m, n
            {
                frame.TonguePosition = tok == 6 ? 0.35f : 0.82f;
                frame.TongueDiameter = 0.15f;
                frame.LipOpening = tok == 6 ? 0.04f : 0.38f;
                frame.LipPressure = tok == 6 ? 0.7f : 0.1f;
                frame.Velum = 0.82f;
                frame.Noise = 0.02f;
            }
            else if (tok <= 10) // Stops: p/b, t/d, k/g
            {
                frame.TonguePosition = tok == 8 ? 0.4f : tok == 9 ? 0.86f : 0.22f;
                frame.TongueDiameter = 0.10f;
                frame.LipOpening = tok == 8 ? 0.05f : 0.45f;
                frame.LipPressure = tok == 8 ? 0.85f : 0f;
                frame.TongueTipPressure = tok == 9 ? 0.85f : 0f;
                frame.TongueBodyPressure = tok == 10 ? 0.85f : 0f;
                frame.Velum = 0f;
                frame.Noise = 0.14f;
            }
            else // Fricatives & liquids
            {
                frame.TonguePosition = tok == 12 ? 0.78f : 0.56f;
                frame.TongueDiameter = 0.28f;
                frame.LipOpening = 0.42f;
                frame.Jaw = 0.38f;
                frame.Velum = 0.02f;
                frame.Noise = tok == 12 ? 0.32f : 0.16f;
            }
        }

        public static VoiceParams From(in MouthState mouth, in TractShape shape, TractScale scale, float loudness)
        {
            var frame = new VoiceParams();
            frame.TonguePosition = mouth.TonguePosition;
            frame.TongueDiameter = mouth.TongueDiameter;
            frame.LipOpening = mouth.LipOpening;
            frame.Jaw = mouth.Jaw;
            frame.Velum = mouth.Velum;
            frame.LipPressure = mouth.LipPressure;
            frame.TongueTipPressure = mouth.TongueTipPressure;
            frame.TongueBodyPressure = mouth.TongueBodyPressure;
            frame.TeethRidgePressure = mouth.TeethRidgePressure;
            frame.HardPalatePressure = mouth.HardPalatePressure;
            frame.SoftPalatePressure = mouth.SoftPalatePressure;
            frame.JawPressure = mouth.JawPressure;
            frame.PitchHz = shape.PitchHz;
            frame.Tenseness = shape.GlottalTension;
            frame.Glottal = shape.GlottalTension > 0.05f ? 1f : 0.2f;
            frame.Noise = shape.GlottalTension < 0.2f ? 0.22f : 0.03f;
            frame.Loudness = loudness < 0f ? 0f : (loudness > 1f ? 1f : loudness);
            frame.TractLength = scale.LengthMetres;
            frame.BodySize = scale.BodySize;
            return frame;
        }
    }

    /// <summary>Canonical A I U E O poses in the shared mouth controls. 0 is back or closed, 1 is front or open.</summary>
    public static class VoiceVowels
    {
        public static VoiceParams Pose(int vowel, TractScale scale)
        {
            var frame = new VoiceParams();
            if (vowel == 1)
            {
                frame.TonguePosition = 0.941f;
                frame.TongueDiameter = 0.048f;
                frame.LipOpening = 0.481f;
                frame.Jaw = 0.28f;
            }
            else if (vowel == 2)
            {
                frame.TonguePosition = 0.071f;
                frame.TongueDiameter = 0.103f;
                frame.LipOpening = 0.052f;
                frame.Jaw = 0.35f;
            }
            else if (vowel == 3)
            {
                frame.TonguePosition = 0.765f;
                frame.TongueDiameter = 0.345f;
                frame.LipOpening = 0.593f;
                frame.Jaw = 0.50f;
            }
            else if (vowel == 4)
            {
                frame.TonguePosition = 0.206f;
                frame.TongueDiameter = 0.414f;
                frame.LipOpening = 0.222f;
                frame.Jaw = 0.60f;
            }
            else
            {
                frame.TonguePosition = 0.353f;
                frame.TongueDiameter = 0.897f;
                frame.LipOpening = 0.889f;
                frame.Jaw = 0.95f;
            }
            frame.Velum = 0.02f;
            frame.Glottal = 1f;
            frame.Tenseness = 0.62f;
            frame.Loudness = 0.9f;
            frame.PitchHz = scale.RestPitchHz;
            frame.TractLength = scale.LengthMetres;
            frame.BodySize = scale.BodySize;
            return frame;
        }
    }

    /// <summary>Tract length and rest pitch from the rig's head share of height. Baby head is about a quarter of height, adult about an eighth.</summary>
    public static class VoiceSize
    {
        public static TractScale FromRig(ProceduralRig rig)
        {
            if (rig == null) return TractScale.FromBodySize(1f);
            float age = rig.DevelopmentDays / HumanoidAnatomy.AdultAgeDays;
            if (age < 0f) age = 0f;
            if (age > 1f) age = 1f;
            HumanoidDimensions dims = rig.Anatomy.AtAge(rig.DevelopmentDays);
            float height = dims.Height < 0.2f ? 0.2f : dims.Height;
            float share = dims.Head / height;
            float grown = (0.25f - share) / (0.25f - 0.125f);
            if (grown < 0f) grown = 0f;
            if (grown > 1f) grown = 1f;
            float t = 0.5f * age + 0.5f * grown;
            return new TractScale(t, 0.07f + 0.10f * t, 420f - 280f * t);
        }
    }

    /// <summary>Main thread publishes, audio thread reads the other slot. No allocation after construction.</summary>
    public sealed class VoiceSnapshot
    {
        readonly VoiceParams[] _slots = new VoiceParams[2];
        int _published;

        public VoiceSnapshot()
        {
            var rest = TractScale.FromBodySize(1f);
            _slots[0] = VoiceVowels.Pose(0, rest);
            _slots[0].Loudness = 0f;
            _slots[1] = _slots[0];
        }

        public void Publish(in VoiceParams frame)
        {
            int next = Volatile.Read(ref _published) ^ 1;
            _slots[next] = frame;
            Volatile.Write(ref _published, next);
        }

        public VoiceParams Read()
        {
            return _slots[Volatile.Read(ref _published)];
        }
    }

    /// <summary>
    /// Glottis, two oscillators, and noise, all through one tract.
    /// Blend is the oscillator share of the voiced source. Render does not allocate.
    /// </summary>
    public sealed class VoiceSynth
    {
        readonly PinkTrombone _tract;
        readonly float[] _mono;
        readonly int _sampleRate;
        float _phaseA;
        float _phaseB;
        float _env;
        float _lp;
        float _dcX;
        float _dcY;
        float _outGain = 1f;
        int _blockPos;

        public VoiceSynth(int sampleRate)
        {
            _sampleRate = sampleRate < 8000 ? 44100 : sampleRate;
            _tract = new PinkTrombone(_sampleRate);
            _mono = new float[4096];
        }

        public int SampleRate => _sampleRate;

        public void FadeIn()
        {
            _outGain = 0f;
        }

        public void Render(in VoiceParams frame, float[] destination, int offset, int count)
        {
            if (destination == null || count <= 0) return;
            float length = frame.TractLength > 0.04f ? frame.TractLength : TractScale.FromBodySize(frame.BodySize).LengthMetres;
            float pitch = frame.PitchHz > 1f ? frame.PitchHz : TractScale.FromBodySize(frame.BodySize).RestPitchHz;
            int steps = PinkTrombone.StepsForLength(length);
            float pos = Sat(frame.TonguePosition);
            float open = Sat(frame.TongueDiameter);
            _tract.SetArticulation(
                12f + 17f * pos,
                2.05f + 1.45f * open,
                0.25f + 1.35f * Sat(frame.LipOpening),
                Sat(frame.Jaw),
                Sat(frame.Velum),
                Sat(frame.LipPressure),
                Sat(frame.TongueTipPressure),
                Sat(frame.TongueBodyPressure),
                Sat(frame.TeethRidgePressure),
                Sat(frame.HardPalatePressure),
                Sat(frame.SoftPalatePressure));
            _tract.SetGlottis(pitch, frame.Tenseness, frame.Loudness, steps, frame.BodySize);

            float glottal = Sat(frame.Glottal);
            float oscillator = Sat(frame.Oscillator);
            float noiseAmt = Sat(frame.Noise);
            float voiced = glottal + oscillator;
            float blend = voiced <= 0.0001f ? 0f : oscillator / voiced;
            float level = glottal;
            if (oscillator > level) level = oscillator;
            if (noiseAmt > level) level = noiseAmt;
            float loud = Sat(frame.Loudness);

            for (int n = 0; n < count; n++)
            {
                float lambda = _blockPos / 64f;
                float noise = _tract.NextNoise();
                float sourceG = _tract.NextGlottal(lambda, noise);
                float hz = _tract.PitchAt(lambda);
                float osc = Oscillators(hz, frame.Wave, noise, loud);
                float excitation = ((1f - blend) * sourceG + blend * osc) * (voiced > 0f ? 1f : 0f);
                excitation += noiseAmt * noise * 0.22f;
                excitation *= level;
                if (excitation > 0.55f) excitation = 0.55f;
                if (excitation < -0.55f) excitation = -0.55f;

                float lip = 0f;
                float noseOut = 0f;
                for (int s = 0; s < steps; s++)
                {
                    _tract.TractStep(excitation, noise, lambda);
                    lip += _tract.LipOutput;
                    noseOut += _tract.NoseOutput;
                }
                float sample = (lip + noseOut) * (0.55f / steps) * loud;
                sample = sample - _dcX + 0.995f * _dcY;
                _dcX = (lip + noseOut) * (0.55f / steps) * loud;
                _dcY = sample;
                if (!float.IsFinite(sample)) sample = 0f;
                _outGain += (1f - _outGain) * 0.004f;
                sample = MathF.Tanh(sample * 1.15f) * _outGain;
                destination[offset + n] = sample;
                _blockPos++;
                if (_blockPos >= 64)
                {
                    _tract.FinishBlock();
                    _blockPos = 0;
                }
            }
        }

        public void Filter(VoiceSnapshot snapshot, float[] interleaved, int channels)
        {
            if (snapshot == null || interleaved == null || channels <= 0) return;
            VoiceParams frame = snapshot.Read();
            int frames = interleaved.Length / channels;
            int done = 0;
            while (done < frames)
            {
                int n = frames - done;
                if (n > _mono.Length) n = _mono.Length;
                Render(frame, _mono, 0, n);
                for (int i = 0; i < n; i++)
                {
                    float sample = _mono[i];
                    int at = (done + i) * channels;
                    for (int c = 0; c < channels; c++) interleaved[at + c] = sample;
                }
                done += n;
            }
        }

        float Oscillators(float hz, int wave, float noise, float loudness)
        {
            if (hz < 40f) hz = 40f;
            float a = Wave(ref _phaseA, hz, wave, noise);
            float b = Wave(ref _phaseB, hz * 1.007f, wave == 3 ? 0 : wave, noise);
            float mixed = a + 0.35f * b;
            float cutoff = 1f - MathF.Exp(-2f * MathF.PI * 1800f / _sampleRate);
            _lp += cutoff * (mixed - _lp);
            float target = loudness > 0.02f ? 1f : 0f;
            float rate = target > _env ? 0.02f : 0.004f;
            _env += (target - _env) * rate;
            return _lp * _env;
        }

        float Wave(ref float phase, float hz, int wave, float noise)
        {
            phase += hz / _sampleRate;
            if (phase >= 1f) phase -= 1f;
            if (wave == 1) return 1f - 4f * MathF.Abs(phase - 0.5f);
            if (wave == 2) return 2f * phase - 1f;
            if (wave == 3) return noise;
            return MathF.Sin(6.2831853f * phase);
        }

        static float Sat(float value)
        {
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }
    }
}
