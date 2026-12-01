using DreamMachine.Body;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class VoiceSmokeTests
    {
        [Test]
        public void BabyTractClassifiesAndNudgesFromHeardClassOnly()
        {
            TractScale baby = TractScale.FromBodySize(0f);
            TractScale adult = TractScale.FromBodySize(1f);
            Assert.Less(baby.LengthMetres, adult.LengthMetres);
            Assert.Greater(baby.RestPitchHz, adult.RestPitchHz);

            var child = new BabbleLearner(0f);
            var bystander = new BabbleLearner(0f);
            Assert.AreEqual(PhonemeClass.Stop, child.OwnClass);
            Assert.AreEqual(baby.RestPitchHz, child.Shape.PitchHz);
            for (int i = 0; i < 12; i++) child.NudgeToward((byte)PhonemeClass.Vowel, 300f);
            Assert.AreEqual(PhonemeClass.Vowel, child.OwnClass);
            Assert.Less(child.Shape.PitchHz, baby.RestPitchHz);
            Assert.Greater(child.Shape.PitchHz, 300f);
            Assert.AreEqual(baby.RestPitchHz, bystander.Shape.PitchHz);
            Assert.AreEqual(PhonemeClass.Stop, bystander.OwnClass);

            var mix = new ExcitationMix { Glottal = 1f, Oscillator = 0.5f, Noise = 2f, PitchHz = baby.RestPitchHz };
            mix.Clamp();
            Assert.AreEqual(1f, mix.Glottal);
            Assert.AreEqual(0.5f, mix.Oscillator);
            Assert.AreEqual(1f, mix.Noise);
            var sink = new OneUtterance();
            child.Speak(4, 9, 0.7f, sink);
            Assert.AreEqual(1, sink.Count);
            Assert.AreEqual(4, sink.Last.SpeakerId);
            Assert.AreEqual(9, sink.Last.Tick);
            Assert.AreEqual((byte)PhonemeClass.Vowel, sink.Last.Phoneme);
            Assert.AreEqual(0.7f, sink.Last.Loudness);

            MouthState open = MouthState.Create();
            open.Jaw = 1f;
            open.LipOpening = 1f;
            open.TonguePosition = 0.2f;
            VowelWeights vowels = MouthState.BlendVowels(open);
            Assert.Greater(vowels.A, vowels.I);
        }

        [Test]
        public void ClosedLipsTouchAndOpenLipsClear()
        {
            Assert.Greater(MouthState.UpperLipId, 19);
            Assert.AreEqual(MouthState.LowerLipId, MouthState.UpperLipId + 1);
            MouthState mouth = MouthState.Create();
            mouth.LipOpening = 0f;
            mouth.Refresh();
            Assert.Greater(mouth.LipPressure, 0.9f);
            Assert.AreEqual(mouth.LipPressure, mouth.PressureOf(MouthState.UpperLipId));
            Assert.AreEqual(mouth.LipPressure, mouth.PressureOf(MouthState.LowerLipId));
            mouth.LipOpening = 1f;
            mouth.Refresh();
            Assert.AreEqual(0f, mouth.LipPressure);
            mouth.Tick(0f);
            Assert.LessOrEqual(mouth.LipPain, MouthState.PainCap);
        }

        [Test]
        public void MotifSpreadCountsDistinctAgentsOnce()
        {
            var emitter = new FixedMotif
            {
                Motif = new MotifEvent
                {
                    MotifId = 7,
                    Count = 2,
                    Pitch0 = 220f,
                    Pitch1 = 247f,
                    Gap0 = 2f
                }
            };
            Assert.IsTrue(emitter.TryEmit(3, 10, out MotifEvent heard));
            Assert.AreEqual(3, heard.SpeakerId);
            Assert.AreEqual(10, heard.Tick);
            Assert.AreEqual(220f, heard.PitchAt(0));

            var spread = new MotifSpread();
            Assert.AreEqual(1, spread.Note(heard.MotifId, heard.SpeakerId));
            Assert.AreEqual(2, spread.Note(heard.MotifId, 5));
            Assert.AreEqual(2, spread.Note(heard.MotifId, 3));
            Assert.AreEqual(2, spread.Agents(7));
            Assert.AreEqual(0, spread.Agents(8));
        }

        sealed class OneUtterance : IUtteranceSink
        {
            public UtteranceEvent Last;
            public int Count;
            public void Offer(in UtteranceEvent utterance)
            {
                Last = utterance;
                Count++;
            }
        }
    }
}
