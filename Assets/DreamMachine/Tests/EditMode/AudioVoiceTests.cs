using System;
using System.IO;
using DreamMachine.Audio;
using DreamMachine.Body;
using DreamMachine.Social;
using NUnit.Framework;

namespace DreamMachine.Tests
{
    public sealed class AudioVoiceTests
    {
        const int Rate = 44100;

        [Test]
        public void VowelsProduceDistinctFormantPeaks()
        {
            var scale = TractScale.FromBodySize(1f);
            float[] f1 = new float[5];
            float[] low = new float[5];
            float[] high = new float[5];
            var names = new[] { "A", "I", "U", "E", "O" };
            for (int vowel = 0; vowel < 5; vowel++)
            {
                float[] audio = RenderSettled(VoiceForFormant(vowel, scale), 8192);
                AssertFinite(audio, names[vowel]);
                float[] mag = Spectrum(audio);
                f1[vowel] = PeakHz(mag, 200f, 1100f);
                low[vowel] = Band(mag, 350f, 900f);
                high[vowel] = Band(mag, 1500f, 3200f);
                float contrast = PeakMag(mag, 200f, 3400f) / Median(mag, 200f, 3400f);
                Assert.Greater(contrast, 2.2f, names[vowel] + " spectrum is not formant-shaped");
            }
            Assert.Greater(f1[0], f1[1] + 150f, "A F1 " + f1[0] + " I F1 " + f1[1]);
            Assert.Greater(f1[0], f1[2] + 150f, "A F1 " + f1[0] + " U F1 " + f1[2]);
            Assert.Greater(low[0], low[1] * 3f, "open A should carry more low energy than I");
            Assert.Greater(high[1], high[2] * 3f, "I should keep a higher formant than rounded U");
            Assert.Greater(high[3], high[4] * 1.6f, "E should stay brighter than O");
            for (int a = 0; a < 5; a++)
            {
                for (int b = a + 1; b < 5; b++)
                {
                    float gap = Math.Abs(f1[a] - f1[b]) + Math.Abs(high[a] - high[b]) * 80f;
                    Assert.Greater(gap, 70f, names[a] + " vs " + names[b] + " F1 " + f1[a] + "/" + f1[b]
                        + " high " + high[a] + "/" + high[b]);
                }
            }
        }

        [Test]
        public void ParameterJumpsStayFiniteAndDoNotClick()
        {
            var synth = new VoiceSynth(Rate);
            var adult = TractScale.FromBodySize(1f);
            var open = VoiceVowels.Pose(0, adult);
            open.PitchHz = 140f;
            var shut = VoiceVowels.Pose(1, adult);
            shut.PitchHz = 700f;
            shut.LipOpening = 0.05f;
            shut.TongueDiameter = 0.02f;
            shut.Jaw = 0.05f;
            var audio = new float[6000];
            synth.Render(open, audio, 0, 3000);
            synth.Render(shut, audio, 3000, 3000);
            AssertFinite(audio, "jump");
            float steady = MaxDelta(audio, 800, 1800);
            float jump = MaxDelta(audio, 3000, 700);
            Assert.Less(jump, steady * 1.4f + 0.03f, "steady " + steady + " jump " + jump);
            Assert.Less(jump, 0.55f);
        }

        [Test]
        public void NewbornTractIsHigherThanAdult()
        {
            var babyRig = new ProceduralRig(9);
            var adultRig = new ProceduralRig(9);
            adultRig.Advance(HumanoidAnatomy.AdultAgeDays, true);
            TractScale fromBaby = VoiceSize.FromRig(babyRig);
            TractScale fromAdult = VoiceSize.FromRig(adultRig);
            Assert.Less(fromBaby.LengthMetres, fromAdult.LengthMetres);
            Assert.Greater(fromBaby.RestPitchHz, fromAdult.RestPitchHz);

            var babyScale = TractScale.FromBodySize(0f);
            var adultScale = TractScale.FromBodySize(1f);
            float[] baby = RenderSettled(VoiceForFormant(0, babyScale), 8192);
            float[] adult = RenderSettled(VoiceForFormant(0, adultScale), 8192);
            float[] babyMag = Spectrum(baby);
            float[] adultMag = Spectrum(adult);
            float babyF1 = PeakHz(babyMag, 200f, 2000f);
            float adultF1 = PeakHz(adultMag, 200f, 2000f);
            float babyCenter = Centroid(babyMag, 200f, 7500f);
            float adultCenter = Centroid(adultMag, 200f, 7500f);
            Assert.Greater(babyF1, adultF1 * 1.35f, "baby F1 " + babyF1 + " adult F1 " + adultF1);
            Assert.Greater(babyCenter, adultCenter, "baby centroid " + babyCenter + " adult " + adultCenter);

            float babyPitch = PitchHz(RenderSettled(VoiceForPitch(babyScale), 12000));
            float adultPitch = PitchHz(RenderSettled(VoiceForPitch(adultScale), 12000));
            Assert.Greater(babyPitch, 280f, "baby pitch " + babyPitch);
            Assert.Less(adultPitch, 220f, "adult pitch " + adultPitch);
            Assert.Greater(babyPitch, adultPitch * 1.7f);
        }

        [Test]
        public void OnlyEightOfFiftyTalkingAgentsRender()
        {
            var distance = new float[50];
            var mark = new byte[50];
            var agents = new VoiceParams[50];
            var scale = TractScale.FromBodySize(1f);
            for (int i = 0; i < 50; i++)
            {
                distance[i] = i;
                agents[i] = VoiceForFormant(i % 5, scale);
                agents[i].Loudness = 0.8f;
            }
            Assert.AreEqual(8, VoiceRenderGate.MarkNearest(distance, 50, mark, 8));
            for (int i = 0; i < 50; i++)
                Assert.AreEqual(i < 8 ? (byte)1 : (byte)0, mark[i]);

            var sink = new CountSink();
            var roster = new VoiceRoster(Rate, 64);
            var mix = new float[1024];
            int rendered = roster.RenderNearest(distance, agents, 50, mix, mix.Length, sink);
            Assert.AreEqual(8, rendered);
            Assert.AreEqual(50, sink.Count);
            Assert.AreEqual(8 * mix.Length, roster.SamplesRendered);
            Assert.Greater(Energy(mix), 1e-6f);
        }

        [Test]
        public void AmbienceCrossfadeSelectsBedByLocation()
        {
            var director = new AmbienceDirector(Rate);
            AssertPlace(AmbienceDirector.Home, indoor: true);
            AssertPlace(AmbienceDirector.Store, indoor: true);
            AssertPlace(AmbienceDirector.School, indoor: true);
            AssertPlace(AmbienceDirector.Bus, indoor: true);
            AssertPlace(AmbienceDirector.Mall, indoor: true);
            AssertPlace(AmbienceDirector.StreetHub, indoor: false);
            AssertPlace(AmbienceDirector.Playground, indoor: false);
            AssertPlace(AmbienceDirector.Beach, indoor: false);
            AssertPlace(AmbienceDirector.Alley, indoor: false);
            Assert.IsTrue(AmbienceDirector.HasSeasonSlot(AmbienceDirector.Home));
            Assert.IsTrue(AmbienceDirector.HasSeasonSlot(AmbienceDirector.StreetHub));
            Assert.IsFalse(AmbienceDirector.IsKnown("not-a-place"));

            director.TransitionTo("home", 0f);
            Assert.AreEqual(AmbienceDirector.Home, director.SettledId);
            Assert.IsTrue(director.UsesSyntheticRoom("home"));
            director.SetSceneZone("home", true);
            Assert.IsFalse(director.UsesSyntheticRoom("home"), "a scene AudioReverbZone replaces the synthetic room");
            Assert.IsFalse(director.UsesSyntheticRoom("beach"));

            director.TransitionTo("store", 0.35f);
            Assert.AreEqual("store", director.TargetId);
            Assert.AreEqual(AmbienceDirector.Home, director.OutgoingId);
            var early = new float[2048];
            director.MixMono(early);
            Assert.AreEqual(AmbienceDirector.Home, director.SettledId);
            var rest = new float[Rate];
            director.MixMono(rest);
            Assert.AreEqual(AmbienceDirector.Store, director.SettledId);

            director.SetSeason(0, true);
            Assert.AreEqual(0, director.SeasonId);
            Assert.IsTrue(director.HolidayLayer);
            Assert.AreEqual(AmbienceDirector.Store, director.TargetId);

            MediaCache cache = MediaCache.Load(FindManifest(), 4096);
            MediaItem room = cache.Find(AmbienceDirector.HomeMedia);
            Assert.IsFalse(string.IsNullOrEmpty(room.License));
            Assert.IsTrue(string.IsNullOrEmpty(room.Sha256));
            Assert.IsFalse(string.IsNullOrEmpty(cache.Find(AmbienceDirector.TrafficMedia).License));
            Assert.IsFalse(string.IsNullOrEmpty(cache.Find(AmbienceDirector.WindMedia).License));
            Assert.IsFalse(string.IsNullOrEmpty(cache.Find(AmbienceDirector.OneShotMedia).License));

            director.TransitionTo("not-a-place", 0f);
            Assert.AreEqual(AmbienceDirector.Neutral, director.SettledId);
            float quiet = Energy(Take(new AmbienceDirector(Rate), "not-a-place", 4096));
            float home = Energy(Take(new AmbienceDirector(Rate), AmbienceDirector.Home, 4096));
            float street = Goertzel(Take(new AmbienceDirector(Rate), AmbienceDirector.StreetHub, 8192), 0, 8192, Rate, 95f);
            float hum = Goertzel(Take(new AmbienceDirector(Rate), AmbienceDirector.Home, 8192), 0, 8192, Rate, 95f);
            Assert.Greater(home, quiet * 3f);
            Assert.Greater(street, hum * 3f, "street hub should carry the traffic hum");
        }

        [Test]
        public void NewYearSongSingsThroughTheTract()
        {
            Assert.IsFalse(HolidayMelody.TryPitch(32, 0.2, out _));
            var synth = new VoiceSynth(Rate);
            var frame = VoiceVowels.Pose(0, TractScale.FromBodySize(1f));
            var audio = new float[Rate];
            int at = 0;
            while (at < audio.Length)
            {
                int n = 1024;
                if (at + n > audio.Length) n = audio.Length - at;
                var sung = frame;
                Assert.IsTrue(HolidayMelody.Apply(HolidayMelody.NewYear, at / (double)Rate, ref sung));
                synth.Render(sung, audio, at, n);
                at += n;
            }
            AssertFinite(audio, "song");
            Assert.Greater(Energy(audio), 1e-5f);
            float first = PitchAt(audio, 8000, 4000);
            float later = PitchAt(audio, 42000, 1800);
            Assert.Greater(Math.Abs(first - later), 40f, "first " + first + " later " + later);
        }

        [Test]
        public void MouthPainDoesNotSilenceTheVoice()
        {
            MouthState mouth = MouthState.Create();
            mouth.LipOpening = 0.8f;
            mouth.Jaw = 0.8f;
            mouth.LipPain = MouthState.PainCap;
            mouth.JawPain = MouthState.PainCap;
            var shape = new TractShape { Lips = 0.8f, TongueDiameter = 0.8f, GlottalTension = 0.6f, PitchHz = 180f };
            VoiceParams frame = VoiceParams.From(mouth, shape, TractScale.FromBodySize(1f), 0.45f);
            Assert.AreEqual(0.45f, frame.Loudness);
            Assert.AreEqual(0.8f, frame.LipOpening);
        }

        static string FindManifest()
        {
            var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (dir != null)
            {
                string path = Path.Combine(dir.FullName, "Assets", "DreamMachine", "Data", "media_manifest.json");
                if (File.Exists(path)) return path;
                dir = dir.Parent;
            }
            Assert.Fail("media_manifest.json was not found");
            return "";
        }

        static void AssertPlace(string id, bool indoor)
        {
            Assert.IsTrue(AmbienceDirector.IsKnown(id), id);
            Assert.AreEqual(indoor, AmbienceDirector.IsIndoor(id), id);
            Assert.IsTrue(AmbienceDirector.HasSeasonSlot(id), id);
            Assert.IsFalse(string.IsNullOrEmpty(AmbienceDirector.MediaId(id)), id);
        }

        static VoiceParams VoiceForFormant(int vowel, TractScale scale)
        {
            VoiceParams frame = VoiceVowels.Pose(vowel, scale);
            frame.Glottal = 0f;
            frame.Oscillator = 0f;
            frame.Noise = 1f;
            frame.Loudness = 1f;
            frame.Tenseness = 0.2f;
            return frame;
        }

        static VoiceParams VoiceForPitch(TractScale scale)
        {
            VoiceParams frame = VoiceVowels.Pose(0, scale);
            frame.Glottal = 1f;
            frame.Oscillator = 0f;
            frame.Noise = 0f;
            frame.Loudness = 1f;
            frame.Tenseness = 0.7f;
            frame.PitchHz = scale.RestPitchHz;
            return frame;
        }

        static float[] RenderSettled(VoiceParams frame, int count)
        {
            var synth = new VoiceSynth(Rate);
            var warm = new float[18000];
            synth.Render(frame, warm, 0, warm.Length);
            var audio = new float[count];
            synth.Render(frame, audio, 0, count);
            return audio;
        }

        static float[] Take(AmbienceDirector director, int count)
        {
            var audio = new float[count];
            director.MixMono(audio);
            return audio;
        }

        static float[] Take(AmbienceDirector director, string location, int count)
        {
            director.TransitionTo(location, 0f);
            return Take(director, count);
        }

        static void AssertFinite(float[] audio, string label)
        {
            for (int i = 0; i < audio.Length; i++)
                Assert.IsTrue(float.IsFinite(audio[i]), label + " sample " + i);
        }

        static float MaxDelta(float[] audio, int start, int count)
        {
            float max = 0f;
            int end = start + count;
            if (end > audio.Length) end = audio.Length;
            for (int i = start + 1; i < end; i++)
            {
                float delta = Math.Abs(audio[i] - audio[i - 1]);
                if (delta > max) max = delta;
            }
            return max;
        }

        static float Energy(float[] audio)
        {
            double sum = 0d;
            for (int i = 0; i < audio.Length; i++) sum += audio[i] * audio[i];
            return (float)Math.Sqrt(sum / audio.Length);
        }

        static float[] Spectrum(float[] audio)
        {
            int n = audio.Length;
            var real = new float[n];
            var imag = new float[n];
            for (int i = 0; i < n; i++)
            {
                float window = 0.5f - 0.5f * MathF.Cos(6.2831853f * i / (n - 1));
                real[i] = audio[i] * window;
            }
            Fft(real, imag);
            var mag = new float[n / 2];
            for (int i = 0; i < mag.Length; i++) mag[i] = MathF.Sqrt(real[i] * real[i] + imag[i] * imag[i]);
            return mag;
        }

        static void Fft(float[] real, float[] imag)
        {
            int n = real.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    float swap = real[i];
                    real[i] = real[j];
                    real[j] = swap;
                    swap = imag[i];
                    imag[i] = imag[j];
                    imag[j] = swap;
                }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                float angle = -6.2831853f / len;
                float wReal = MathF.Cos(angle);
                float wImag = MathF.Sin(angle);
                for (int i = 0; i < n; i += len)
                {
                    float curReal = 1f;
                    float curImag = 0f;
                    int half = len >> 1;
                    for (int k = 0; k < half; k++)
                    {
                        int even = i + k;
                        int odd = even + half;
                        float oddReal = real[odd] * curReal - imag[odd] * curImag;
                        float oddImag = real[odd] * curImag + imag[odd] * curReal;
                        real[odd] = real[even] - oddReal;
                        imag[odd] = imag[even] - oddImag;
                        real[even] += oddReal;
                        imag[even] += oddImag;
                        float nextReal = curReal * wReal - curImag * wImag;
                        curImag = curReal * wImag + curImag * wReal;
                        curReal = nextReal;
                    }
                }
            }
        }

        static float Centroid(float[] mag, float low, float high)
        {
            int n = mag.Length * 2;
            int a = (int)(low * n / Rate);
            int b = (int)(high * n / Rate);
            if (a < 1) a = 1;
            if (b >= mag.Length) b = mag.Length - 1;
            double weight = 0d;
            double mass = 0d;
            for (int i = a; i <= b; i++)
            {
                weight += i * (double)mag[i];
                mass += mag[i];
            }
            if (mass <= 1e-12d) return 0f;
            return (float)(weight / mass * (Rate / (double)n));
        }

        static float Band(float[] mag, float low, float high)
        {
            int n = mag.Length * 2;
            int a = (int)(low * n / Rate);
            int b = (int)(high * n / Rate);
            if (a < 1) a = 1;
            if (b >= mag.Length) b = mag.Length - 1;
            double sum = 0d;
            for (int i = a; i <= b; i++) sum += mag[i];
            return (float)(sum / (b - a + 1));
        }

        static float PeakHz(float[] mag, float low, float high)
        {
            int bin = PeakBin(mag, low, high);
            return bin * (Rate / (float)(mag.Length * 2));
        }

        static float PeakMag(float[] mag, float low, float high)
        {
            return mag[PeakBin(mag, low, high)];
        }

        static int PeakBin(float[] mag, float low, float high)
        {
            int n = mag.Length * 2;
            int a = (int)(low * n / Rate);
            int b = (int)(high * n / Rate);
            if (a < 1) a = 1;
            if (b >= mag.Length) b = mag.Length - 1;
            int best = a;
            for (int i = a; i <= b; i++)
                if (mag[i] > mag[best]) best = i;
            return best;
        }

        static float Median(float[] mag, float low, float high)
        {
            int n = mag.Length * 2;
            int a = (int)(low * n / Rate);
            int b = (int)(high * n / Rate);
            if (a < 1) a = 1;
            if (b >= mag.Length) b = mag.Length - 1;
            int count = b - a + 1;
            var copy = new float[count];
            for (int i = 0; i < count; i++) copy[i] = mag[a + i];
            Array.Sort(copy);
            return copy[count / 2];
        }

        static float PitchHz(float[] audio)
        {
            return PitchAt(audio, audio.Length / 3, audio.Length / 3);
        }

        static float PitchAt(float[] audio, int start, int count)
        {
            if (start + count > audio.Length) count = audio.Length - start;
            int minLag = Rate / 900;
            int maxLag = Rate / 70;
            float best = float.MinValue;
            int lag = minLag;
            for (int candidate = minLag; candidate <= maxLag; candidate += 2)
            {
                double sum = 0d;
                for (int i = 0; i < count - candidate; i++)
                    sum += audio[start + i] * audio[start + i + candidate];
                if (sum > best)
                {
                    best = (float)sum;
                    lag = candidate;
                }
            }
            return Rate / (float)lag;
        }

        static float Goertzel(float[] audio, int start, int count, int sampleRate, float freq)
        {
            double w = 2d * Math.PI * freq / sampleRate;
            double coeff = 2d * Math.Cos(w);
            double s1 = 0d;
            double s2 = 0d;
            for (int i = 0; i < count; i++)
            {
                double s0 = audio[start + i] + coeff * s1 - s2;
                s2 = s1;
                s1 = s0;
            }
            return (float)(s1 * s1 + s2 * s2 - coeff * s1 * s2);
        }

        sealed class CountSink : IUtteranceSink
        {
            public int Count;

            public void Offer(in UtteranceEvent utterance)
            {
                Count++;
            }
        }
    }
}
