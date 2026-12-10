using System;
using System.IO;
using NUnit.Framework;
using DreamMachine.Audio;

namespace DreamMachine.Tests.EditMode
{
    public class MentorSpeechAndPersistenceTests
    {
        [Test]
        public void OfflineMentorSpeech_SynthesizesDistinctAudibleMerlinAndMarieWavsWithCaching()
        {
            string cacheDir = Path.Combine(Path.GetTempPath(), "dreamer-speech-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var backend = new LocalOfflineTtsBackend();
                var merlinReq = new SpeechRequest
                {
                    SequenceId = 1,
                    SpeakerSeat = 0,
                    SpeakerName = "Merlin",
                    Gender = SpeechGenderHint.Male,
                    Text = "Look how steadily Arthur explores today.",
                    VoiceProfile = "merlin"
                };
                var marieReq = new SpeechRequest
                {
                    SequenceId = 2,
                    SpeakerSeat = 1,
                    SpeakerName = "Marie",
                    Gender = SpeechGenderHint.Female,
                    Text = "Yes, let us give them space to try.",
                    VoiceProfile = "marie"
                };

                SpeechResult merlinRes = backend.Synthesize(merlinReq, cacheDir);
                SpeechResult marieRes = backend.Synthesize(marieReq, cacheDir);

                Assert.IsTrue(merlinRes.Success, merlinRes.Error);
                Assert.IsTrue(marieRes.Success, marieRes.Error);
                Assert.GreaterOrEqual(merlinRes.SampleRate, 16000);
                Assert.GreaterOrEqual(marieRes.SampleRate, 16000);
                Assert.Greater(merlinRes.Rms, 0.015f, "Merlin WAV must have nonzero audible RMS");
                Assert.Greater(marieRes.Rms, 0.015f, "Marie WAV must have nonzero audible RMS");
                Assert.Greater(merlinRes.DurationSec, 0.4f);
                Assert.Greater(marieRes.DurationSec, 0.4f);
                Assert.AreNotEqual(merlinRes.CachedWavPath, marieRes.CachedWavPath);

                // Second call hits deterministic SHA-256 disk cache immediately.
                SpeechResult merlinCached = backend.Synthesize(merlinReq, cacheDir);
                Assert.IsTrue(merlinCached.Success);
                Assert.IsTrue(merlinCached.FromCache);
                Assert.AreEqual(merlinRes.PcmSamples.Length, merlinCached.PcmSamples.Length);
            }
            finally
            {
                try { if (Directory.Exists(cacheDir)) Directory.Delete(cacheDir, true); } catch { }
            }
        }

        [Test]
        public void WavPcmCodec_RejectsCorruptOrTruncatedWavGracefully()
        {
            Assert.IsFalse(WavPcmCodec.TryDecodeWavPcm16(new byte[12], out _, out _, out _, out _, out string err));
            Assert.IsFalse(string.IsNullOrEmpty(err));
            Assert.IsFalse(WavPcmCodec.TryDecodeWavPcm16(new byte[64], out _, out _, out _, out _, out err));
            Assert.IsFalse(string.IsNullOrEmpty(err));
        }
    }
}
