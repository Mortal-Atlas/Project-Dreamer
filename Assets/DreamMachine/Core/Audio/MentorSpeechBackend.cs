using System;
using System.Collections.Generic;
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

    public enum SpeechBackendKind : byte
    {
        TemporaryPlatformFallback = 0,
        OpenSourceLocalBinary = 1,
        TestStub = 2
    }

    public sealed class SpeechRequest
    {
        public int SequenceId;
        public int SessionGeneration = 1;
        public int SpeakerSeat;
        public string SpeakerName = "";
        public SpeechGenderHint Gender = SpeechGenderHint.Neutral;
        public string Text = "";
        public float SimSeconds;
        public float Loudness = 0.75f;
        public string VoiceProfile = "default";
        public float Cadence = 1f;
    }

    public static class MentorVoiceAssignments
    {
        public static string Profile(SpeechGenderHint gender) => gender switch
        {
            SpeechGenderHint.Male => "merlin",
            SpeechGenderHint.Female => "marie",
            _ => "default"
        };

        public static string KokoroVoice(SpeechGenderHint gender) => gender switch
        {
            SpeechGenderHint.Male => "am_michael",
            SpeechGenderHint.Female => "af_heart",
            _ => ""
        };

        public static string PiperVoice(SpeechGenderHint gender) => gender switch
        {
            SpeechGenderHint.Male => "en_US-ryan-medium",
            SpeechGenderHint.Female => "en_US-ljspeech-medium",
            _ => ""
        };
    }

    public sealed class SpeechResult
    {
        public bool Success;
        public int SequenceId;
        public int SessionGeneration = 1;
        public int SpeakerSeat;
        public int SampleRate;
        public float[] PcmSamples = Array.Empty<float>();
        public float Rms;
        public float Peak;
        public float DurationSec;
        public bool FromCache;
        public string BackendName = "";
        public string VoiceModel = "";
        public string CachedWavPath = "";
        public string Text = "";
        public string Error = "";
    }

    /// <summary>
    /// End-to-end 7-stage diagnostic telemetry for mentor speech verification:
    /// 1) Intended -> 2) Synthesized -> 3) Started -> 4) Completed/Interrupted ->
    /// 5) Acoustically Available -> 6) Learner Perceived -> 7) Learner Comprehended.
    /// </summary>
    public sealed class MentorSpeechTelemetry
    {
        public int IntentCreated;
        public int UtteranceText;
        public int SynthesisRequested;
        public int PcmReady;
        public int AudioSourceStarted;
        public int PlaybackCompleted;
        public int PlaybackInterrupted;
        public int AcousticallyAvailable;
        public int SamplesPlayed;
        public int LearnerHeard;
        public int LearnerComprehended;
        public int PendingEvicted;
        public int ReadyDropped;
        public int StaleDiscarded;
        public int CacheHits;
        public int Failures;
        public int ActiveSpeakerSeat = -1;
        public int ActiveSequenceId;
        public float ActiveUtteranceProgress;
        public float LastRms;
        public float LastPeak;
        public int LastSampleRate;
        public string BackendKindLabel = "";
        public string LicenseLabel = "";
        public string LastBackend = "";
        public string LastVoiceModel = "";
        public string LastWavPath = "";
        public string LastText = "";
        public string LastError = "";
    }

    public interface IMentorSpeechBackend
    {
        string BackendName { get; }
        SpeechBackendKind BackendKind { get; }
        string LicenseClassification { get; }
        bool IsAvailable { get; }
        SpeechResult Synthesize(SpeechRequest request, string cacheDir);
    }

    /// <summary>
    /// Pure C# thread-safe queue, bounded buffer, and generation-token state shared with
    /// <see cref="DreamMachine.UnityBridge.MentorSpeechPlayer"/> so queue eviction, staleness
    /// discard, natural completion, and explicit interruption are unit-tested without AudioSource.
    /// </summary>
    public sealed class MentorSpeechQueueState
    {
        public const int MaxQueuedRequests = 6;
        public const int MaxReadyBuffers = 4;

        readonly object _lock = new object();
        readonly Queue<SpeechRequest> _pending = new Queue<SpeechRequest>();
        readonly Queue<SpeechResult> _ready = new Queue<SpeechResult>();

        public int SessionGeneration { get; private set; } = 1;
        public bool WorkerRunning { get; private set; }
        public int PendingCount { get { lock (_lock) return _pending.Count; } }
        public int ReadyCount { get { lock (_lock) return _ready.Count; } }

        public bool EnqueueRequest(SpeechRequest req, MentorSpeechTelemetry telemetry, out bool startWorker)
        {
            startWorker = false;
            if (req == null) return false;
            lock (_lock)
            {
                req.SessionGeneration = SessionGeneration;
                while (_pending.Count >= MaxQueuedRequests)
                {
                    _pending.Dequeue();
                    if (telemetry != null) telemetry.PendingEvicted++;
                }
                _pending.Enqueue(req);
                if (telemetry != null) telemetry.SynthesisRequested++;
                if (!WorkerRunning)
                {
                    WorkerRunning = true;
                    startWorker = true;
                }
                return true;
            }
        }

        public bool TryDequeuePending(out SpeechRequest req)
        {
            lock (_lock)
            {
                if (_pending.Count == 0)
                {
                    WorkerRunning = false;
                    req = null;
                    return false;
                }
                req = _pending.Dequeue();
                return true;
            }
        }

        public void CompleteWorkerResult(SpeechResult res, MentorSpeechTelemetry telemetry)
        {
            if (res == null) return;
            lock (_lock)
            {
                if (res.SessionGeneration != SessionGeneration)
                {
                    if (telemetry != null) telemetry.StaleDiscarded++;
                    return;
                }
                while (_ready.Count >= MaxReadyBuffers)
                {
                    _ready.Dequeue();
                    if (telemetry != null) telemetry.ReadyDropped++;
                }
                _ready.Enqueue(res);
            }
        }

        public bool TryDequeueReady(out SpeechResult res, MentorSpeechTelemetry telemetry)
        {
            lock (_lock)
            {
                while (_ready.Count > 0)
                {
                    var candidate = _ready.Dequeue();
                    if (candidate != null && candidate.SessionGeneration == SessionGeneration)
                    {
                        res = candidate;
                        return true;
                    }
                    if (telemetry != null) telemetry.StaleDiscarded++;
                }
                res = null;
                return false;
            }
        }

        public int InvalidateGenerationAndClear()
        {
            lock (_lock)
            {
                _pending.Clear();
                _ready.Clear();
                SessionGeneration++;
                return SessionGeneration;
            }
        }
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

    internal static class SpeechCacheSynthesizer
    {
        internal static float BoundedCadence(float cadence)
        {
            if (float.IsNaN(cadence) || float.IsInfinity(cadence)) return 1f;
            return MathF.Round(Math.Clamp(cadence, .75f, 1.25f) * 20f) / 20f;
        }

        internal static string LocalRuntimePath(string executable) => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Dreamer", "DHVE",
            "runtime", "Scripts", executable);

        internal static bool RunWavProcess(string executable, string arguments, string text,
            string output, int timeoutMs, out string error)
        {
            string temp = output + ".tmp";
            error = "";
            try
            {
                if (File.Exists(temp)) File.Delete(temp);
                var start = new ProcessStartInfo
                {
                    FileName = executable, Arguments = arguments, UseShellExecute = false,
                    CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardError = true,
                    StandardInputEncoding = new UTF8Encoding(false)
                };
                using var process = Process.Start(start);
                if (process == null) { error = "Speech renderer did not start"; return false; }
                string diagnostic = "";
                process.ErrorDataReceived += (_, line) =>
                {
                    if (!string.IsNullOrWhiteSpace(line.Data))
                        diagnostic = line.Data.Length > 240 ? line.Data.Substring(0, 240) : line.Data;
                };
                process.BeginErrorReadLine();
                process.StandardInput.WriteLine(text ?? "");
                process.StandardInput.Close();
                if (!process.WaitForExit(timeoutMs))
                {
                    if (!process.HasExited) process.Kill();
                    process.WaitForExit(1000);
                    error = "Local speech renderer exceeded its synthesis budget";
                    return false;
                }
                if (process.ExitCode != 0 || !File.Exists(temp) || new FileInfo(temp).Length < 64)
                {
                    process.WaitForExit();
                    error = $"Local speech renderer failed (exit={process.ExitCode}) {diagnostic}".TrimEnd();
                    return false;
                }
                PublishTempWavAtomically(temp, output);
                return true;
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        public static SpeechResult ExecuteCached(
            IMentorSpeechBackend backend,
            SpeechRequest request,
            string cacheDir,
            Func<string, bool> renderToWav,
            string modelIdentity = null)
        {
            var res = new SpeechResult
            {
                SequenceId = request?.SequenceId ?? 0,
                SessionGeneration = request?.SessionGeneration ?? 1,
                SpeakerSeat = request?.SpeakerSeat ?? -1,
                BackendName = backend.BackendName,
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

                string voiceProfile = modelIdentity == null ? request.VoiceProfile : $"{request.VoiceProfile}|{modelIdentity}";
                string key = WavPcmCodec.ComputeCacheKey(backend.BackendName, request.Gender, voiceProfile, request.Text);
                string wavPath = Path.Combine(cacheDir, key + ".wav");
                res.CachedWavPath = wavPath;

                if (File.Exists(wavPath) && new FileInfo(wavPath).Length > 64)
                {
                    res.FromCache = true;
                }
                else if (!renderToWav(wavPath))
                {
                    res.Error = string.IsNullOrEmpty(res.Error) ? $"{backend.BackendName} synthesis failed" : res.Error;
                    return res;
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

        public static void PublishTempWavAtomically(string tempPath, string outWavPath)
        {
            if (File.Exists(outWavPath))
                File.Replace(tempPath, outWavPath, null, ignoreMetadataErrors: true);
            else
                File.Move(tempPath, outWavPath);
        }

        public static string FindExecutableInPath(string exeName, params string[] extraCandidates)
        {
            if (extraCandidates != null)
            {
                for (int i = 0; i < extraCandidates.Length; i++)
                    if (!string.IsNullOrWhiteSpace(extraCandidates[i]) && File.Exists(extraCandidates[i]))
                        return extraCandidates[i];
            }
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            string[] dirs = pathEnv.Split(Path.PathSeparator);
            for (int i = 0; i < dirs.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(dirs[i])) continue;
                string full = Path.Combine(dirs[i].Trim(), exeName);
                if (File.Exists(full)) return full;
            }
            return "";
        }
    }

    /// <summary>
    /// Temporary Windows SAPI platform fallback synthesizer (not open source).
    /// Retained strictly as a fallback when neither Piper (MIT) nor eSpeak NG (GPLv3) is installed locally.
    /// </summary>
    public sealed class LocalOfflineTtsBackend : IMentorSpeechBackend
    {
        public string BackendName => "LocalWindowsSapiOffline";
        public SpeechBackendKind BackendKind => SpeechBackendKind.TemporaryPlatformFallback;
        public string LicenseClassification => "Temporary Platform Fallback (Windows SAPI proprietary OS component — not open source)";
        public bool IsAvailable => Environment.OSVersion.Platform == PlatformID.Win32NT;

        public SpeechResult Synthesize(SpeechRequest request, string cacheDir)
        {
            string err = "";
            SpeechResult res = SpeechCacheSynthesizer.ExecuteCached(this, request, cacheDir,
                wavPath => RenderViaWindowsSapi(request.Text, request.Gender, wavPath, out err));
            if (!res.Success && !string.IsNullOrEmpty(err)) res.Error = err;
            return res;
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
                "if (!$v) { throw 'Requested voice gender is unavailable' }; $s.SelectVoice($v.VoiceInfo.Name); " +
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

            SpeechCacheSynthesizer.PublishTempWavAtomically(tempPath, outWavPath);
            return true;
        }
    }

    /// <summary>
    /// License-verified open-source adapter for local eSpeak NG CLI (GPL-3.0-or-later).
    /// Zero paid services; activates automatically when `espeak-ng.exe` is installed locally.
    /// </summary>
    public sealed class EspeakNgSpeechBackend : IMentorSpeechBackend
    {
        readonly string _exePath;
        public string BackendName => "EspeakNgLocalOpenSource";
        public SpeechBackendKind BackendKind => SpeechBackendKind.OpenSourceLocalBinary;
        public string LicenseClassification => "Open Source (GPL-3.0-or-later, local eSpeak NG binary)";
        public bool IsAvailable => !string.IsNullOrEmpty(_exePath) && File.Exists(_exePath);

        public EspeakNgSpeechBackend(string explicitExePath = null)
        {
            _exePath = !string.IsNullOrWhiteSpace(explicitExePath)
                ? explicitExePath
                : SpeechCacheSynthesizer.FindExecutableInPath(
                    "espeak-ng.exe",
                    Environment.GetEnvironmentVariable("DREAMER_ESPEAK_BIN"),
                    @"C:\Program Files\eSpeak NG\espeak-ng.exe",
                    @"C:\Program Files (x86)\eSpeak NG\espeak-ng.exe");
        }

        public SpeechResult Synthesize(SpeechRequest request, string cacheDir)
        {
            if (!IsAvailable)
            {
                return new SpeechResult
                {
                    SequenceId = request?.SequenceId ?? 0,
                    SessionGeneration = request?.SessionGeneration ?? 1,
                    SpeakerSeat = request?.SpeakerSeat ?? -1,
                    BackendName = BackendName,
                    Text = request?.Text ?? "",
                    Error = "eSpeak NG binary not installed on host"
                };
            }

            string err = "";
            SpeechResult res = SpeechCacheSynthesizer.ExecuteCached(this, request, cacheDir, wavPath =>
            {
                string tempPath = wavPath + ".tmp";
                string voice = request.Gender == SpeechGenderHint.Female ? "en+f3" : "en+m3";
                string safeText = (request.Text ?? "").Replace("\"", "'").Replace("\r", " ").Replace("\n", " ");
                var psi = new ProcessStartInfo
                {
                    FileName = _exePath,
                    Arguments = $"-v {voice} -s 160 -w \"{tempPath}\" \"{safeText}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true
                };
                using (var proc = Process.Start(psi))
                {
                    if (proc == null || !proc.WaitForExit(8000) || proc.ExitCode != 0 || !File.Exists(tempPath) || new FileInfo(tempPath).Length < 64)
                    {
                        err = proc == null ? "Failed to launch espeak-ng" : $"espeak-ng failed (exit={proc.ExitCode})";
                        return false;
                    }
                }
                SpeechCacheSynthesizer.PublishTempWavAtomically(tempPath, wavPath);
                return true;
            });
            if (!res.Success && !string.IsNullOrEmpty(err)) res.Error = err;
            return res;
        }
    }

    /// <summary>
    /// License-verified open-source adapter for local Piper neural TTS CLI (MIT).
    /// Zero paid services; requires local `piper.exe` and `.onnx` voice model paths.
    /// </summary>
    public sealed class PiperSpeechBackend : IMentorSpeechBackend
    {
        readonly string _exePath;
        readonly string _maleModelPath;
        readonly string _femaleModelPath;
        readonly string _license;

        public string BackendName => "PiperLocalOpenSource";
        public SpeechBackendKind BackendKind => SpeechBackendKind.OpenSourceLocalBinary;
        public string LicenseClassification => _license;
        public bool IsAvailable => !string.IsNullOrEmpty(_exePath) && File.Exists(_exePath) &&
            ((!string.IsNullOrEmpty(_maleModelPath) && File.Exists(_maleModelPath)) ||
             (!string.IsNullOrEmpty(_femaleModelPath) && File.Exists(_femaleModelPath)));

        public PiperSpeechBackend(string explicitExePath = null, string maleModelPath = null, string femaleModelPath = null)
        {
            _exePath = !string.IsNullOrWhiteSpace(explicitExePath)
                ? explicitExePath
                : SpeechCacheSynthesizer.FindExecutableInPath("piper.exe", Environment.GetEnvironmentVariable("DREAMER_PIPER_BIN"));
            _maleModelPath = !string.IsNullOrWhiteSpace(maleModelPath)
                ? maleModelPath
                : Environment.GetEnvironmentVariable("DREAMER_PIPER_MALE_MODEL") ?? "";
            _femaleModelPath = !string.IsNullOrWhiteSpace(femaleModelPath)
                ? femaleModelPath
                : Environment.GetEnvironmentVariable("DREAMER_PIPER_FEMALE_MODEL") ?? "";
            _license = Environment.GetEnvironmentVariable("DREAMER_PIPER_LICENSE") ??
                "Local Piper (original MIT distribution; check installed executable and voice model terms)";
        }

        public SpeechResult Synthesize(SpeechRequest request, string cacheDir)
        {
            if (!IsAvailable)
            {
                return new SpeechResult
                {
                    SequenceId = request?.SequenceId ?? 0,
                    SessionGeneration = request?.SessionGeneration ?? 1,
                    SpeakerSeat = request?.SpeakerSeat ?? -1,
                    BackendName = BackendName,
                    Text = request?.Text ?? "",
                    Error = "Piper binary or local ONNX voice model not installed on host"
                };
            }

            string model = request?.Gender switch
            {
                SpeechGenderHint.Male => _maleModelPath,
                SpeechGenderHint.Female => _femaleModelPath,
                _ => ""
            };
            string expected = MentorVoiceAssignments.PiperVoice(request?.Gender ?? SpeechGenderHint.Neutral);
            if (!File.Exists(model) || string.IsNullOrEmpty(expected) ||
                Path.GetFileNameWithoutExtension(model) != expected || !File.Exists(model + ".json"))
            {
                return new SpeechResult
                {
                    SequenceId = request?.SequenceId ?? 0,
                    SessionGeneration = request?.SessionGeneration ?? 1,
                    SpeakerSeat = request?.SpeakerSeat ?? -1,
                    BackendName = BackendName,
                    Text = request?.Text ?? "",
                    Error = $"Piper requires the assigned {expected} voice and adjacent configuration"
                };
            }
            float length = 1f / SpeechCacheSynthesizer.BoundedCadence(request.Cadence);
            string tempo = length.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
            string modelIdentity = VoiceFileIdentity(model) + "|" + VoiceFileIdentity(model + ".json") + "|" + tempo;
            string err = "";
            SpeechResult res = SpeechCacheSynthesizer.ExecuteCached(this, request, cacheDir, wavPath =>
                SpeechCacheSynthesizer.RunWavProcess(_exePath,
                    $"\"--model\" \"{model}\" --output_file \"{wavPath}.tmp\" --length_scale {tempo}",
                    request.Text, wavPath, 10000, out err), modelIdentity);
            if (!res.Success && !string.IsNullOrEmpty(err)) res.Error = err;
            if (res.Success) res.VoiceModel = expected;
            return res;
        }

        internal static string VoiceFileIdentity(string path)
        {
            if (!File.Exists(path)) return "";
            var file = new FileInfo(path);
            return $"{file.FullName}|{file.Length}|{file.LastWriteTimeUtc.Ticks}";
        }
    }

    public sealed class KokoroSpeechBackend : IMentorSpeechBackend
    {
        readonly string _python, _bridge, _model, _voices;
        public string BackendName => "KokoroLocalOnnx";
        public SpeechBackendKind BackendKind => SpeechBackendKind.OpenSourceLocalBinary;
        public string LicenseClassification => "Kokoro-82M Apache-2.0 (local ONNX)";
        public bool IsAvailable => File.Exists(_python) && File.Exists(_bridge) && File.Exists(_model) && File.Exists(_voices);

        public KokoroSpeechBackend(string directory)
        {
            _python = SpeechCacheSynthesizer.LocalRuntimePath("python.exe");
            _bridge = Path.Combine(directory, "kokoro_render.py");
            _model = Path.Combine(directory, "kokoro-v1.0.int8.onnx");
            _voices = Path.Combine(directory, "voices-v1.0.bin");
        }

        public SpeechResult Synthesize(SpeechRequest request, string cacheDir)
        {
            string voice = MentorVoiceAssignments.KokoroVoice(request?.Gender ?? SpeechGenderHint.Neutral);
            string cadence = SpeechCacheSynthesizer.BoundedCadence(request?.Cadence ?? 1f)
                .ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            string err = "";
            var result = SpeechCacheSynthesizer.ExecuteCached(this, request, cacheDir, output =>
            {
                if (!IsAvailable || voice.Length == 0)
                {
                    err = "Assigned Kokoro speaker or local assets are unavailable";
                    return false;
                }
                return SpeechCacheSynthesizer.RunWavProcess(_python,
                    $"\"{_bridge}\" \"{_model}\" \"{_voices}\" {voice} {cadence} \"{output}.tmp\"",
                    request.Text, output, 15000, out err);
            }, $"{voice}|{cadence}|{PiperSpeechBackend.VoiceFileIdentity(_model)}|{PiperSpeechBackend.VoiceFileIdentity(_voices)}");
            if (!result.Success && err.Length > 0) result.Error = err;
            if (result.Success) result.VoiceModel = voice;
            return result;
        }
    }

    public static class MentorSpeechBackendSelector
    {
        public static IMentorSpeechBackend SelectDefault(string localDirectory = null)
        {
            bool local = !string.IsNullOrEmpty(localDirectory);
            if (local)
            {
                var kokoro = new KokoroSpeechBackend(localDirectory);
                if (kokoro.IsAvailable && Environment.GetEnvironmentVariable("DREAMER_MENTOR_TTS") != "piper")
                    return kokoro;
            }
            string LocalFile(params string[] path) => local ? Path.Combine(localDirectory, Path.Combine(path)) : null;
            string PiperPath(string key, string file) => Environment.GetEnvironmentVariable(key) ??
                (File.Exists(LocalFile(file)) ? LocalFile(file) : null);
            string piperExecutable = Environment.GetEnvironmentVariable("DREAMER_PIPER_BIN") ??
                (local && File.Exists(SpeechCacheSynthesizer.LocalRuntimePath("piper-tts.exe"))
                    ? SpeechCacheSynthesizer.LocalRuntimePath("piper-tts.exe") : null);
            var piper = new PiperSpeechBackend(piperExecutable,
                PiperPath("DREAMER_PIPER_MALE_MODEL", "en_US-ryan-medium.onnx"),
                PiperPath("DREAMER_PIPER_FEMALE_MODEL", "en_US-ljspeech-medium.onnx"));
            if (piper.IsAvailable) return piper;
            var espeak = new EspeakNgSpeechBackend();
            if (espeak.IsAvailable) return espeak;
            return new LocalOfflineTtsBackend();
        }
    }
}
