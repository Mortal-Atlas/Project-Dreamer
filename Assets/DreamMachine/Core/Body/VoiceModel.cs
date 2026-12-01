namespace DreamMachine.Body
{
    public enum PhonemeClass : byte
    {
        Rest = 0,
        Vowel = 1,
        Nasal = 2,
        Stop = 3,
        Fricative = 4
    }

    /// <summary>Normalized articulator pose. 0 is closed or back, 1 is open or front.</summary>
    public struct TractShape
    {
        public float TonguePosition;
        public float TongueDiameter;
        public float Lips;
        public float Velum;
        public float GlottalTension;
        public float PitchHz;
    }

    /// <summary>Body size 0 is a newborn tract. Size 1 is the adult placeholder.</summary>
    public readonly struct TractScale
    {
        public readonly float BodySize;
        public readonly float LengthMetres;
        public readonly float RestPitchHz;

        public TractScale(float bodySize, float lengthMetres, float restPitchHz)
        {
            BodySize = bodySize;
            LengthMetres = lengthMetres;
            RestPitchHz = restPitchHz;
        }

        public static TractScale FromBodySize(float bodySize)
        {
            if (bodySize < 0f) bodySize = 0f;
            if (bodySize > 1f) bodySize = 1f;
            return new TractScale(bodySize, 0.07f + 0.10f * bodySize, 420f - 280f * bodySize);
        }
    }

    /// <summary>Coarse class from the pose. Not a waveguide and not a sampled phoneme.</summary>
    public static class TractClassifier
    {
        public static PhonemeClass Classify(TractShape shape)
        {
            if (shape.GlottalTension < 0.05f && shape.Lips < 0.15f && shape.TongueDiameter < 0.15f)
                return PhonemeClass.Rest;
            if (shape.Lips < 0.2f && shape.TongueDiameter < 0.25f)
                return PhonemeClass.Stop;
            if (shape.Velum > 0.6f)
                return PhonemeClass.Nasal;
            if (shape.TongueDiameter < 0.45f && shape.Lips < 0.55f)
                return PhonemeClass.Fricative;
            return PhonemeClass.Vowel;
        }
    }

    /// <summary>Source mix for one path. Glottal pulse, a tone oscillator, and noise. No samples.</summary>
    public struct ExcitationMix
    {
        public float Glottal;
        public float Oscillator;
        public float Noise;
        public float PitchHz;

        public void Clamp()
        {
            Glottal = Unit(Glottal);
            Oscillator = Unit(Oscillator);
            Noise = Unit(Noise);
            if (PitchHz < 40f) PitchHz = 40f;
            if (PitchHz > 800f) PitchHz = 800f;
        }

        static float Unit(float value)
        {
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }
    }

    public readonly struct SourceFilterEvent
    {
        public readonly int SpeakerId;
        public readonly int Tick;
        public readonly ExcitationMix Source;
        public readonly TractShape Tract;
        public readonly TractScale Scale;
        public readonly float Loudness;

        public SourceFilterEvent(int speakerId, int tick, ExcitationMix source, TractShape tract, TractScale scale, float loudness)
        {
            SpeakerId = speakerId;
            Tick = tick;
            Source = source;
            Tract = tract;
            Scale = scale;
            Loudness = loudness < 0f ? 0f : (loudness > 1f ? 1f : loudness);
        }
    }

    /// <summary>
    /// One heard or spoken event. feature/senses PhonemeStream can later take Tick, Phoneme, and Loudness.
    /// Speaker and pitch have no field on that ring yet.
    /// </summary>
    public readonly struct UtteranceEvent
    {
        public readonly int SpeakerId;
        public readonly int Tick;
        public readonly byte Phoneme;
        public readonly float PitchHz;
        public readonly float Loudness;

        public UtteranceEvent(int speakerId, int tick, byte phoneme, float pitchHz, float loudness)
        {
            SpeakerId = speakerId;
            Tick = tick;
            Phoneme = phoneme;
            PitchHz = pitchHz;
            Loudness = loudness;
        }

        public static UtteranceEvent FromTract(int speakerId, int tick, TractShape shape, float loudness)
        {
            if (loudness < 0f) loudness = 0f;
            if (loudness > 1f) loudness = 1f;
            return new UtteranceEvent(speakerId, tick, (byte)TractClassifier.Classify(shape), shape.PitchHz, loudness);
        }
    }

    public interface IUtteranceSink
    {
        void Offer(in UtteranceEvent utterance);
    }

    /// <summary>Human-only sample render. The kernel never calls this during a tick.</summary>
    public interface IHumanVoiceRender
    {
        void Render(in SourceFilterEvent frame);
    }

    /// <summary>Human-only text playback. No Piper binary is called.</summary>
    public interface IPiperPlayback
    {
        void Speak(int speakerId, int tick, string text);
    }

    /// <summary>Moves the child's own tract toward a heard class and pitch. It never receives a parent tract.</summary>
    public sealed class BabbleLearner
    {
        public const float Step = 0.08f;
        public TractShape Shape;
        public TractScale Scale;

        public BabbleLearner(float bodySize)
        {
            Scale = TractScale.FromBodySize(bodySize);
            Shape.TonguePosition = 0.2f;
            Shape.TongueDiameter = 0.1f;
            Shape.Lips = 0.05f;
            Shape.Velum = 0.05f;
            Shape.GlottalTension = 0.4f;
            Shape.PitchHz = Scale.RestPitchHz;
        }

        public PhonemeClass OwnClass => TractClassifier.Classify(Shape);

        public void NudgeToward(byte heardClass, float heardPitch)
        {
            CommandFromFelt(heardClass, heardPitch, Shape.TonguePosition, Shape.TongueDiameter, Shape.Lips, Shape.Velum);
        }

        /// <summary>Motor command from a heard class plus the mouth the child feels. Felt values are not a parent tract.</summary>
        public void CommandFromFelt(byte heardClass, float heardPitch, float feltTongue, float feltDiameter, float feltLips, float feltVelum)
        {
            if (heardPitch < 40f) heardPitch = 40f;
            if (heardPitch > 800f) heardPitch = 800f;
            float pitchStep = heardPitch - Shape.PitchHz;
            if (pitchStep > 8f) pitchStep = 8f;
            if (pitchStep < -8f) pitchStep = -8f;
            Shape.PitchHz += pitchStep;
            TractShape goal = Canon((PhonemeClass)heardClass);
            Shape.TonguePosition = Move(feltTongue, goal.TonguePosition);
            Shape.TongueDiameter = Move(feltDiameter, goal.TongueDiameter);
            Shape.Lips = Move(feltLips, goal.Lips);
            Shape.Velum = Move(feltVelum, goal.Velum);
            Shape.GlottalTension = Move(Shape.GlottalTension, goal.GlottalTension);
        }

        public void ApplyCommand(ref MouthState mouth)
        {
            mouth.TonguePosition = Shape.TonguePosition;
            mouth.TongueDiameter = Shape.TongueDiameter;
            mouth.LipOpening = Shape.Lips;
            mouth.Jaw = Shape.Lips;
            mouth.Velum = Shape.Velum;
            mouth.Refresh();
        }

        public void Speak(int speakerId, int tick, float loudness, IUtteranceSink sink)
        {
            if (sink == null) return;
            sink.Offer(UtteranceEvent.FromTract(speakerId, tick, Shape, loudness));
        }

        static TractShape Canon(PhonemeClass kind)
        {
            TractShape goal = new TractShape();
            if (kind == PhonemeClass.Nasal)
            {
                goal.TonguePosition = 0.4f;
                goal.TongueDiameter = 0.7f;
                goal.Lips = 0.6f;
                goal.Velum = 0.9f;
                goal.GlottalTension = 0.45f;
            }
            else if (kind == PhonemeClass.Fricative)
            {
                goal.TonguePosition = 0.7f;
                goal.TongueDiameter = 0.3f;
                goal.Lips = 0.4f;
                goal.Velum = 0.1f;
                goal.GlottalTension = 0.25f;
            }
            else if (kind == PhonemeClass.Rest)
            {
                goal.TonguePosition = 0.3f;
                goal.TongueDiameter = 0.05f;
                goal.Lips = 0.05f;
                goal.Velum = 0.05f;
                goal.GlottalTension = 0f;
            }
            else if (kind == PhonemeClass.Stop)
            {
                goal.TonguePosition = 0.2f;
                goal.TongueDiameter = 0.1f;
                goal.Lips = 0.05f;
                goal.Velum = 0.05f;
                goal.GlottalTension = 0.4f;
            }
            else
            {
                goal.TonguePosition = 0.6f;
                goal.TongueDiameter = 0.85f;
                goal.Lips = 0.85f;
                goal.Velum = 0.1f;
                goal.GlottalTension = 0.55f;
            }
            return goal;
        }

        static float Move(float current, float goal)
        {
            float delta = goal - current;
            if (delta > Step) delta = Step;
            if (delta < -Step) delta = -Step;
            float value = current + delta;
            if (value < 0f) value = 0f;
            if (value > 1f) value = 1f;
            return value;
        }
    }
}
