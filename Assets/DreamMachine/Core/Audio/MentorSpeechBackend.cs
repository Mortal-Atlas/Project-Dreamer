using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace DreamMachine.Audio
{
    public enum SpeechGenderHint : byte
    {
        Neutral = 0,
        Male = 1,
        Female = 2
    }

    public sealed class SpeechRequest
    {
        public int SequenceId;
        public int SpeakerSeat;
        public string SpeakerName = "";
        public SpeechGenderHint Gender = SpeechGenderHint.Neutral;
        public string Text = "";
        public float SimSeconds;
        public float Loudness = 0.75f;
        public string VoiceProfile = "default";
    }

    public sealed class SpeechResult
    {
        public bool Success;
        public int SequenceId;
        public int SpeakerSeat;
        public int SampleRate;
        public float[] PcmSamples = Array.Empty<float>();
        public float Rms;
        public float Peak;
        public float DurationSec;
        public bool FromCache;
        public string BackendName = "";
        public string CachedWavPath = "";
        public string Text = "";
        public string Error = "";
    }

    /// <summary>
    /// End-to-end diagnostic stage counters for mentor speech verification (G1).
    /// </summary>
    public sealed class MentorSpeechTelemetry
    {
        public int IntentCreated;
        public int UtteranceText;
        public int SynthesisRequested;
        public int PcmReady;
        public int AudioSourceStarted;
        public int SamplesPlayed;
        public int LearnerHeard;
        public int CacheHits;
        public int Failures;
        public float LastRms;
        public float LastPeak;
        public int LastSampleRate;
        public string LastBackend = "";
        public string LastWavPath = "";
        public string LastText = "";
        public string LastError = "";
    }

    public interface IMentorSpeechBackend
    {
        string BackendName { get; }
        SpeechResult Synthesize(SpeechRequest request, string cacheDir);
    }

    /// <summary>
    /// Pure C# PCM-16 WAV codec and deterministic SHA-256 phrase cache hashing.
    /// </summary>
    public static class WavPcmCodec
    {
        public static string ComputeCacheKey(string backend, SpeechGenderHint gender, string voiceProfile, string text)
        {
            string raw = $"{backend}|{gender}|{voiceProfile ?? "default"}|{(text ?? "").Trim()}";
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(raw));
                var sb = new StringBuilder(32);
                for (int i = 0; i < 16 && i < hash.Length; i++)
                    sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public static bool TryDecodeWavPcm16(byte[] wav, out int sampleRate, out float[] monoSamples, out float rms, out float peak, out string error)
        {
            sampleRate = 0;
            monoSamples = Array.Empty<float>();
            rms = 0f;
            peak = 0f;
            error = "";
            if (wav == null || wav.Length < 44)
            {
                error = "WAV buffer too short";
                return false;
            }
            if (wav[0] != (byte)'R' || wav[1] != (byte)'I' || wav[2] != (byte)'F' || wav[3] != (byte)'F' ||
                wav[8] != (byte)'W' || wav[9] != (byte)'A' || wav[10] != (byte)'V' || wav[11] != (byte)'E')
            {
                error = "Invalid RIFF/WAVE header";
                return false;
            }

            int channels = 1;
            int bitsPerSample = 16;
            int dataOffset = -1;
            int dataSize = 0;

            int pos = 12;
            while (pos + 8 <= wav.Length)
            {
                string chunkId = Encoding.ASCII.GetString(wav, pos, 4);
                int chunkSize = BitConverter.ToInt32(wav, pos + 4);
                int payload = pos + 8;
                if (chunkSize < 0 || payload + chunkSize > wav.Length)
                    chunkSize = Math.Max(0, wav.Length - payload);

                if (chunkId == "fmt " && chunkSize >= 16)
                {
                    channels = BitConverter.ToInt16(wav, payload + 2);
                    sampleRate = BitConverter.ToInt32(wav, payload + 4);
                    bitsPerSample = BitConverter.ToInt16(wav, payload + 14);
                }
                else if (chunkId == "data")
                {
                    dataOffset = payload;
                    dataSize = chunkSize;
                    break;
                }
                pos = payload + chunkSize + (chunkSize & 1);
            }

            if (dataOffset < 0 || dataSize < 2 || sampleRate < 8000 || bitsPerSample != 16 || channels < 1)
            {
                error = $"Unsupported WAV format (rate={sampleRate}, bits={bitsPerSample}, ch={channels}, data={dataSize})";
                return false;
            }

            int frameBytes = channels * 2;
            int frameCount = dataSize / frameBytes;
            monoSamples = new float[frameCount];
            double sumSq = 0.0;
            float maxAbs = 0f;

            for (int f = 0; f < frameCount; f++)
            {
                double acc = 0.0;
                int baseIdx = dataOffset + f * frameBytes;
                for (int c = 0; c < channels; c++)
                {
                    short s = BitConverter.ToInt16(wav, baseIdx + c * 2);
                    acc += s / 32768.0;
                }
                float val = (float)(acc / channels);
                monoSamples[f] = val;
                float a = Math.Abs(val);
                if (a > maxAbs) maxAbs = a;
                sumSq += (double)val * val;
            }

            rms = frameCount > 0 ? (float)Math.Sqrt(sumSq / frameCount) : 0f;
            peak = maxAbs;
            return frameCount > 0;
        }
    }

    /// <summary>
    /// 100% offline, $0 local mentor speech synthesizer.
    /// Uses Windows built-in SAPI offline voices (Microsoft David Desktop for Male / Merlin,
    /// Microsoft Zira Desktop for Female / Marie) with SHA-256 disk caching outside Assets/Git.
    /// </summary>
    public sealed class LocalOfflineTtsBackend : IMentorSpeechBackend
    {
        public string BackendName => "LocalWindowsSapiOffline";

        public SpeechResult Synthesize(SpeechRequest request, string cacheDir)
        {
            var res = new SpeechResult
            {
                SequenceId = request?.SequenceId ?? 0,
                SpeakerSeat = request?.SpeakerSeat ?? -1,
                BackendName = BackendName,
                Text = request?.Text ?? ""
            };
            if (request == null || string.IsNullOrWhiteSpace(request.Text))
            {
                res.Error = "Empty utterance text";
                return res;
            }

            try
            {
                if (string.IsNullOrWhiteSpace(cacheDir))
                    cacheDir = Path.Combine(Path.GetTempPath(), "dreamer-speech-cache");
                Directory.CreateDirectory(cacheDir);

                string key = WavPcmCodec.ComputeCacheKey(BackendName, request.Gender, request.VoiceProfile, request.Text);
                string wavPath = Path.Combine(cacheDir, key + ".wav");
                res.CachedWavPath = wavPath;

                if (File.Exists(wavPath) && new FileInfo(wavPath).Length > 64)
                {
                    res.FromCache = true;
                }
                else
                {
                    if (!RenderViaWindowsSapi(request.Text, request.Gender, wavPath, out string synthErr))
                    {
                        res.Error = synthErr;
                        return res;
                    }
                }

                byte[] bytes = File.ReadAllBytes(wavPath);
                if (!WavPcmCodec.TryDecodeWavPcm16(bytes, out int rate, out float[] pcm, out float rms, out float peak, out string decErr))
                {
                    res.Error = decErr;
                    return res;
                }

                res.Success = true;
                res.SampleRate = rate;
                res.PcmSamples = pcm;
                res.Rms = rms;
                res.Peak = peak;
                res.DurationSec = (float)pcm.Length / rate;
                return res;
            }
            catch (Exception ex)
            {
                res.Error = ex.Message;
                return res;
            }
        }

        static bool RenderViaWindowsSapi(string text, SpeechGenderHint gender, string outWavPath, out string error)
        {
            error = "";
            string tempPath = outWavPath + ".tmp";
            string safeText = (text ?? "").Replace("'", "''").Replace("\r", " ").Replace("\n", " ");
            string safeOut = tempPath.Replace("'", "''");
            string voiceHint = gender == SpeechGenderHint.Female ? "Zira" : "David";

            string script =
                "Add-Type -AssemblyName System.Speech; " +
                "$s = New-Object System.Speech.Synthesis.SpeechSynthesizer; " +
                "$v = $s.GetInstalledVoices() | Where-Object { $_.Enabled -and $_.VoiceInfo.Name -like '*" + voiceHint + "*' } | Select-Object -First 1; " +
                "if ($v) { $s.SelectVoice($v.VoiceInfo.Name) }; " +
                "$s.Rate = 0; $s.Volume = 100; " +
                "$s.SetOutputToWaveFile('" + safeOut + "'); " +
                "$s.Speak('" + safeText + "'); " +
                "$s.SetOutputToNull(); $s.Dispose();";

            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand " + encoded,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };

            using (var proc = Process.Start(psi))
            {
                if (proc == null)
                {
                    error = "Failed to start offline SAPI synthesis worker";
                    return false;
                }
                if (!proc.WaitForExit(8000))
                {
                    try { proc.Kill(); } catch { }
                    error = "Offline SAPI synthesis timed out";
                    return false;
                }
                if (proc.ExitCode != 0 || !File.Exists(tempPath) || new FileInfo(tempPath).Length < 64)
                {
                    string stderr = "";
                    try { stderr = proc.StandardError.ReadToEnd(); } catch { }
                    error = $"Offline SAPI failed (exit={proc.ExitCode}): {stderr}";
                    return false;
                }
            }

            if (File.Exists(outWavPath)) File.Delete(outWavPath);
            File.Move(tempPath, outWavPath);
            return true;
        }
    }
}
