using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using DreamMachine.Development;
using DreamMachine.Interfaces;
using DreamMachine.Util;

namespace DreamMachine.Vision
{
    public sealed class ComfyHttpResponse
    {
        public int Status;
        public byte[] Body = Array.Empty<byte>();
        public string Error = "";
        public bool Ok => Status >= 200 && Status < 300 && Body != null && Body.Length > 0 && string.IsNullOrEmpty(Error);
    }

    public sealed class ComfyHttpCall
    {
        public string Method = "GET";
        public string Path = "/";
        public byte[] Body;
        public string ContentType = "application/json";
        public int TimeoutMs = 4000;
    }

    public interface IComfyTransport
    {
        ComfyHttpResponse Send(string baseUrl, ComfyHttpCall call);
    }

    public sealed class HttpComfyTransport : IComfyTransport
    {
        public ComfyHttpResponse Send(string baseUrl, ComfyHttpCall call)
        {
            string url = (baseUrl ?? "").TrimEnd('/') + call.Path;
            try
            {
#pragma warning disable SYSLIB0014
                var req = (HttpWebRequest)WebRequest.Create(url);
#pragma warning restore SYSLIB0014
                req.Method = call.Method ?? "GET";
                req.Timeout = Math.Clamp(call.TimeoutMs, 200, 15000);
                req.ReadWriteTimeout = req.Timeout;
                if (call.Body != null && call.Body.Length > 0)
                {
                    req.ContentType = call.ContentType ?? "application/octet-stream";
                    req.ContentLength = call.Body.Length;
                    using (Stream stream = req.GetRequestStream())
                        stream.Write(call.Body, 0, call.Body.Length);
                }
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var source = resp.GetResponseStream())
                using (var buffer = new MemoryStream())
                {
                    if (source != null) source.CopyTo(buffer);
                    return new ComfyHttpResponse { Status = (int)resp.StatusCode, Body = buffer.ToArray() };
                }
            }
            catch (WebException wex)
            {
                int code = wex.Response is HttpWebResponse hr ? (int)hr.StatusCode : 0;
                return new ComfyHttpResponse { Status = code, Error = wex.Status + " " + wex.Message };
            }
            catch (Exception ex)
            {
                return new ComfyHttpResponse { Status = 0, Error = ex.Message };
            }
        }
    }

    public sealed class DreamRenderJob
    {
        public string EpisodeId = "";
        public string OwnerId = "";
        public string InputSha = "";
        public bool Diagnostic;
        public string Phase = "queued";
        public float Progress;
        public int Retries;
        public string Error = "";
        public string PromptId = "";
        public string ArchivePath = "";
        public string Preset = "lightweight";
        public string Checkpoint = "";
        public string Encoder = "";
        public int Width;
        public int Height;
        public int Frames;
        public float Fps;
        public string Stage = "stats";
        public long NextAttemptUnixMs;
        public byte[] ConditioningRgba = Array.Empty<byte>();
        public int ConditionWidth;
        public int ConditionHeight;
        public string Prompt = "";
        public string OutputSubfolder = "";
        public string OutputType = "output";
        public string UploadedName = "";
    }

    public static class Mp4Check
    {
        public static bool TryRead(byte[] data, out int frames, out float durationSeconds, out string error)
        {
            frames = 0;
            durationSeconds = 0f;
            error = "";
            if (data == null || data.Length < 32)
            {
                error = "empty or truncated media";
                return false;
            }
            bool ftyp = false;
            int framesFromSamples = 0;
            float duration = 0f;
            int offset = 0;
            while (offset + 8 <= data.Length)
            {
                uint size = ReadU32(data, offset);
                string kind = ReadType(data, offset + 4);
                if (size < 8 || offset + size > data.Length) break;
                if (kind == "ftyp") ftyp = true;
                if (kind == "moov" || kind == "trak" || kind == "mdia" || kind == "minf" || kind == "stbl")
                {
                    Walk(data, offset + 8, offset + (int)size, ref framesFromSamples, ref duration);
                }
                offset += (int)size;
            }
            if (!ftyp)
            {
                error = "missing ftyp; not a decodable mp4";
                return false;
            }
            if (framesFromSamples <= 0 || duration <= 0f)
            {
                error = "mp4 has no sample duration";
                return false;
            }
            frames = framesFromSamples;
            durationSeconds = duration;
            return true;
        }

        static void Walk(byte[] data, int start, int end, ref int frames, ref float duration)
        {
            int offset = start;
            while (offset + 8 <= end)
            {
                uint size = ReadU32(data, offset);
                if (size < 8 || offset + size > end) return;
                string kind = ReadType(data, offset + 4);
                int payload = offset + 8;
                if (kind == "mvhd" && payload + 20 <= offset + size)
                {
                    int version = data[payload];
                    int timescaleAt = payload + (version == 0 ? 12 : 20);
                    int durationAt = timescaleAt + 4;
                    if (durationAt + 4 <= offset + size)
                    {
                        uint timescale = ReadU32(data, timescaleAt);
                        uint dur = ReadU32(data, durationAt);
                        if (timescale > 0) duration = dur / (float)timescale;
                    }
                }
                else if (kind == "stts" && payload + 8 <= offset + size)
                {
                    uint count = ReadU32(data, payload + 4);
                    int row = payload + 8;
                    int sum = 0;
                    for (uint i = 0; i < count && row + 8 <= offset + size; i++)
                    {
                        sum += (int)ReadU32(data, row);
                        row += 8;
                    }
                    if (sum > frames) frames = sum;
                }
                else if (kind == "moov" || kind == "trak" || kind == "mdia" || kind == "minf" || kind == "stbl")
                    Walk(data, payload, offset + (int)size, ref frames, ref duration);
                offset += (int)size;
            }
        }

        static uint ReadU32(byte[] data, int offset) =>
            ((uint)data[offset] << 24) | ((uint)data[offset + 1] << 16) | ((uint)data[offset + 2] << 8) | data[offset + 3];

        static string ReadType(byte[] data, int offset) =>
            Encoding.ASCII.GetString(data, offset, 4);
    }

    public static class LtxWorkflow
    {
        public const string KnownCheckpoint = "ltxv-2b-0.9.8-distilled-fp8.safetensors";
        public const string KnownEncoder = "t5xxl_fp8_e4m3fn_scaled.safetensors";

        public static bool TryChooseModel(string jsonList, string preferred, string hint, out string chosen, out string error)
        {
            chosen = "";
            error = "";
            var names = new List<string>();
            object parsed = string.IsNullOrEmpty(jsonList) ? null : MiniJson.Parse(jsonList);
            if (parsed is List<object> list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    string name = MiniJson.AsString(list[i]);
                    if (!string.IsNullOrEmpty(name)) names.Add(name);
                }
            }
            if (names.Count == 0)
            {
                error = "backend reported no model names";
                return false;
            }
            for (int i = 0; i < names.Count; i++)
                if (string.Equals(names[i], preferred, StringComparison.Ordinal))
                {
                    chosen = names[i];
                    return true;
                }
            for (int i = 0; i < names.Count; i++)
                if (names[i].IndexOf(hint, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    chosen = names[i];
                    return true;
                }
            error = "backend models do not include " + preferred;
            return false;
        }

        public static int FrameCount(DreamRenderQualityConfig config)
        {
            int raw = Math.Max(1, (int)Math.Round(config.DurationSeconds * Math.Clamp(config.Fps, 1, 60)));
            int snapped = ((raw + 7) / 8) * 8 + 1;
            return Math.Max(9, snapped);
        }

        public static string BuildPromptJson(DreamRenderJob job)
        {
            var prompt = new Dictionary<string, object>
            {
                ["1"] = Node("CheckpointLoaderSimple", new Dictionary<string, object> { ["ckpt_name"] = job.Checkpoint }),
                ["2"] = Node("CLIPLoader", new Dictionary<string, object> { ["clip_name"] = job.Encoder, ["type"] = "ltxv", ["device"] = "cpu" }),
                ["3"] = Node("CLIPTextEncode", new Dictionary<string, object> { ["clip"] = Link("2", 0), ["text"] = job.Prompt ?? "" }),
                ["4"] = Node("CLIPTextEncode", new Dictionary<string, object> { ["clip"] = Link("2", 0), ["text"] = "text, sharp cuts" }),
                ["5"] = Node("LTXVConditioning", new Dictionary<string, object> { ["positive"] = Link("3", 0), ["negative"] = Link("4", 0), ["frame_rate"] = job.Fps }),
                ["6"] = Node("LoadImage", new Dictionary<string, object> { ["image"] = job.UploadedName ?? "" }),
                ["7"] = Node("LTXVImgToVideo", new Dictionary<string, object>
                {
                    ["positive"] = Link("5", 0), ["negative"] = Link("5", 1), ["vae"] = Link("1", 2),
                    ["image"] = Link("6", 0), ["width"] = job.Width, ["height"] = job.Height,
                    ["length"] = job.Frames, ["batch_size"] = 1, ["strength"] = 0.8f
                }),
                ["8"] = Node("KSamplerSelect", new Dictionary<string, object> { ["sampler_name"] = "euler" }),
                ["9"] = Node("LTXVScheduler", new Dictionary<string, object>
                {
                    ["steps"] = 8, ["max_shift"] = 2.05f, ["base_shift"] = 0.95f, ["stretch"] = true,
                    ["terminal"] = 0.1f, ["latent"] = Link("7", 2)
                }),
                ["10"] = Node("SamplerCustom", new Dictionary<string, object>
                {
                    ["model"] = Link("1", 0), ["add_noise"] = true, ["noise_seed"] = 613,
                    ["cfg"] = 1.0f, ["positive"] = Link("7", 0), ["negative"] = Link("7", 1),
                    ["sampler"] = Link("8", 0), ["sigmas"] = Link("9", 0), ["latent_image"] = Link("7", 2)
                }),
                ["11"] = Node("VAEDecode", new Dictionary<string, object> { ["samples"] = Link("10", 0), ["vae"] = Link("1", 2) }),
                ["12"] = Node("CreateVideo", new Dictionary<string, object>
                {
                    ["images"] = Link("11", 0),
                    ["fps"] = job.Fps > 0f ? job.Fps : 8f
                }),
                ["13"] = Node("SaveVideo", new Dictionary<string, object>
                {
                    ["video"] = Link("12", 0),
                    ["filename_prefix"] = "dreamer/" + Safe(job.EpisodeId),
                    ["format"] = "mp4",
                    ["codec"] = "h264"
                })
            };
            return MiniJson.Stringify(new Dictionary<string, object> { ["prompt"] = prompt });
        }

        public static string ResourceBlock(long vramFree, long ramFree)
        {
            const long vramNeed = 1536L * 1024L * 1024L;
            const long ramNeed = 2L * 1024L * 1024L * 1024L;
            if (vramFree > 0 && vramFree < vramNeed) return "deferred: vram free below 1.5GB on an 8GB GPU";
            if (ramFree > 0 && ramFree < ramNeed) return "deferred: system ram free below 2GB";
            return "";
        }

        static Dictionary<string, object> Node(string kind, Dictionary<string, object> inputs) =>
            new Dictionary<string, object> { ["class_type"] = kind, ["inputs"] = inputs };

        static List<object> Link(string id, int slot) => new List<object> { id, slot };

        public static string Safe(string value)
        {
            if (string.IsNullOrEmpty(value)) return "episode";
            var chars = value.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (!char.IsLetterOrDigit(chars[i]) && chars[i] != '-' && chars[i] != '_') chars[i] = '_';
            return new string(chars);
        }
    }

    /// <summary>
    /// One ComfyUI/LTX job at a time. Each Advance performs a single HTTP call.
    /// </summary>
    public sealed class DreamRenderQueue
    {
        public const int MaxConcurrent = 1;
        public const int MaxDepth = 4;
        public const int MaxRetries = 6;
        public readonly List<DreamRenderJob> Jobs = new List<DreamRenderJob>();
        public readonly List<string> Log = new List<string>();
        public string Preset = "lightweight";
        public Func<string, DreamArchive> FindArchive;
        DreamRenderJob _ioJob;
        ComfyHttpCall _ioCall;

        public static string UnavailableCause(bool backendReachable, int queuedJobs, int playableMedia)
        {
            if (playableMedia > 0) return "";
            if (!backendReachable)
                return "Render status is unavailable because no playable file is archived. The backend has not been shown to accept a job.";
            if (queuedJobs == 0)
                return "HTTP 200 only means the port answers. No imagined frame was built from retained eye keyframes, so nothing was submitted and the archive stays unavailable.";
            return "A job is queued. Video status stays unavailable until the mp4 is validated and archived.";
        }

        public int ActiveDepth
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Jobs.Count; i++)
                    if (Jobs[i].Phase != "complete" && Jobs[i].Phase != "dropped" && Jobs[i].Phase != "failed") n++;
                return n;
            }
        }

        public void Collect(AgentPersistentState state, IndividualMindView mind, string archiveRoot, bool diagnostic)
        {
            if (state?.Dreams == null || mind == null) return;
            GroundedDreamSequence grounded = MemoryGroundedDream.Build(state.VisualKeyframes, mind, null);
            GroundedDreamFrame conditioning = null;
            for (int f = 0; f < grounded.Imagined.Count; f++)
                if (grounded.Imagined[f].Provenance == ImageProvenance.Imagined) { conditioning = grounded.Imagined[f]; break; }
            for (int i = 0; i < state.Dreams.Episodes.Count; i++)
            {
                DreamEpisodeRecord episode = state.Dreams.Episodes[i];
                if (episode == null || HasPlayable(episode) || Find(episode.EpisodeId) != null) continue;
                if (!diagnostic && episode.RenderStatus == DreamRenderStatus.Failed) continue;
                bool sources = episode.SourceMemoryIds != null && episode.SourceMemoryIds.Count > 0;
                if (conditioning == null || !sources)
                {
                    if (diagnostic)
                        FailNew(episode, grounded.Diagnosis.Length > 0 ? grounded.Diagnosis : "no imagined frame from retained keyframes");
                    continue;
                }
                episode.ImageProvenance = conditioning.Provenance.ToString().ToUpperInvariant();
                if (episode.ImageProvenance == "IMAGINED")
                    MemoryGroundedDream.Project(grounded, state.MentalCanvas);
                var config = DreamRenderPresets.Create(string.IsNullOrEmpty(Preset) ? "lightweight" : Preset);
                var job = new DreamRenderJob
                {
                    EpisodeId = episode.EpisodeId ?? "",
                    OwnerId = episode.OwnerAgentId ?? state.AgentId ?? "",
                    InputSha = episode.InputChecksumSha256 ?? "",
                    Diagnostic = diagnostic,
                    Phase = "queued",
                    Preset = config.QualityPreset,
                    Width = config.Width,
                    Height = config.Height,
                    Fps = config.Fps,
                    Frames = LtxWorkflow.FrameCount(config),
                    ConditioningRgba = conditioning.Rgba,
                    ConditionWidth = conditioning.Width,
                    ConditionHeight = conditioning.Height,
                    Prompt = PromptFor(mind, episode, diagnostic)
                };
                Trim();
                Jobs.Add(job);
                episode.RenderStatus = DreamRenderStatus.Queued;
                episode.RenderError = "";
                Log.Add("queued " + job.EpisodeId + (diagnostic ? " diagnostic" : " auto"));
            }
        }

        public void AdvanceSync(IComfyTransport transport, string baseUrl, string archiveRoot, long nowMs, DreamArchive archive)
        {
            if (_ioJob != null) return;
            ComfyHttpCall call = Plan(baseUrl, nowMs);
            if (call == null || _ioJob == null) return;
            ComfyHttpResponse response = transport.Send(baseUrl, call);
            Apply(_ioJob, call, response, archiveRoot, nowMs, archive);
            _ioJob = null;
            _ioCall = null;
        }

        public void BeginStep(IComfyTransport transport, string baseUrl, long nowMs)
        {
            if (_ioJob != null) return;
            ComfyHttpCall call = Plan(baseUrl, nowMs);
            if (call == null || _ioJob == null) return;
            DreamRenderJob job = _ioJob;
            ComfyHttpCall planned = call;
            _ioCall = planned;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                ComfyHttpResponse response;
                try { response = transport.Send(baseUrl, planned); }
                catch (Exception ex) { response = new ComfyHttpResponse { Error = ex.Message }; }
                lock (Jobs)
                {
                    _ioCall = planned;
                    _pending = response;
                    _pendingJob = job;
                }
            });
        }

        ComfyHttpResponse _pending;
        DreamRenderJob _pendingJob;

        public void Pump(string archiveRoot, long nowMs, DreamArchive archive)
        {
            DreamRenderJob job;
            ComfyHttpCall call;
            ComfyHttpResponse response;
            lock (Jobs)
            {
                if (_pendingJob == null || _pending == null) return;
                job = _pendingJob;
                call = _ioCall;
                response = _pending;
                _pendingJob = null;
                _pending = null;
                _ioJob = null;
                _ioCall = null;
            }
            Apply(job, call, response, archiveRoot, nowMs, archive);
        }

        ComfyHttpCall Plan(string baseUrl, long nowMs)
        {
            DreamRenderJob job = null;
            for (int i = 0; i < Jobs.Count; i++)
            {
                DreamRenderJob candidate = Jobs[i];
                if (candidate.Phase == "complete" || candidate.Phase == "dropped" || candidate.Phase == "failed") continue;
                if (candidate.Phase == "retry-wait" && nowMs < candidate.NextAttemptUnixMs) continue;
                job = candidate;
                break;
            }
            if (job == null) return null;
            if (job.Phase == "retry-wait") job.Phase = string.IsNullOrEmpty(job.PromptId) ? "queued" : "submitted";
            _ioJob = job;
            switch (job.Stage)
            {
                case "checkpoints": return Get("/models/checkpoints");
                case "encoders": return Get("/models/text_encoders");
                case "upload": return Post("/upload/image", Multipart(job), "multipart/form-data; boundary=dreamer");
                case "prompt": return Post("/prompt", Encoding.UTF8.GetBytes(LtxWorkflow.BuildPromptJson(job)), "application/json");
                case "history": return Get("/history/" + job.PromptId);
                case "download":
                {
                    string dl = "/view?filename=" + Uri.EscapeDataString(job.UploadedName);
                    if (!string.IsNullOrEmpty(job.OutputSubfolder))
                        dl += "&subfolder=" + Uri.EscapeDataString(job.OutputSubfolder);
                    if (!string.IsNullOrEmpty(job.OutputType))
                        dl += "&type=" + Uri.EscapeDataString(job.OutputType);
                    return new ComfyHttpCall { Method = "GET", Path = dl, TimeoutMs = 15000 };
                }
                default: return Get("/system_stats");
            }
        }

        void Apply(DreamRenderJob job, ComfyHttpCall call, ComfyHttpResponse response, string archiveRoot, long nowMs, DreamArchive archive)
        {
            if (archive == null && FindArchive != null) archive = FindArchive(job.OwnerId);
            if (response == null || !response.Ok)
            {
                Retry(job, nowMs, response == null ? "no response" : (response.Error.Length > 0 ? response.Error : "HTTP " + response.Status));
                return;
            }
            string text = Encoding.UTF8.GetString(response.Body);
            if (job.Stage == "stats")
            {
                long vram = FindLong(text, "vram_free");
                long ram = FindLong(text, "ram_free");
                string block = LtxWorkflow.ResourceBlock(vram, ram);
                if (block.Length > 0)
                {
                    job.Error = block;
                    job.Phase = "retry-wait";
                    job.NextAttemptUnixMs = nowMs + 2000;
                    Log.Add(block + " " + job.EpisodeId);
                    job.Stage = "stats";
                    return;
                }
                job.Stage = "checkpoints";
                job.Progress = 0.1f;
                job.Phase = "submitted";
                return;
            }
            if (job.Stage == "checkpoints")
            {
                if (!LtxWorkflow.TryChooseModel(text, LtxWorkflow.KnownCheckpoint, "ltx", out string ckpt, out string error))
                {
                    Fail(job, error);
                    return;
                }
                job.Checkpoint = ckpt;
                job.Stage = "encoders";
                return;
            }
            if (job.Stage == "encoders")
            {
                if (!LtxWorkflow.TryChooseModel(text, LtxWorkflow.KnownEncoder, "t5", out string enc, out string error))
                {
                    Fail(job, error);
                    return;
                }
                job.Encoder = enc;
                job.Stage = "upload";
                job.Progress = 0.2f;
                return;
            }
            if (job.Stage == "upload")
            {
                object parsed = MiniJson.Parse(text);
                string name = parsed is Dictionary<string, object> map && map.TryGetValue("name", out object value) ? MiniJson.AsString(value) : "";
                if (name.Length == 0)
                {
                    Fail(job, "upload did not return an image name");
                    return;
                }
                job.UploadedName = name;
                job.Stage = "prompt";
                return;
            }
            if (job.Stage == "prompt")
            {
                object parsed = MiniJson.Parse(text);
                string id = parsed is Dictionary<string, object> map && map.TryGetValue("prompt_id", out object value) ? MiniJson.AsString(value) : "";
                if (id.Length == 0)
                {
                    Fail(job, "prompt did not return prompt_id");
                    return;
                }
                job.PromptId = id;
                job.UploadedName = "";
                job.Stage = "history";
                job.Phase = "progress";
                job.Progress = 0.45f;
                job.NextAttemptUnixMs = nowMs;
                return;
            }
            if (job.Stage == "history")
            {
                if (!TryReadHistoryResult(text, job.PromptId, out bool completed, out bool failedInBackend, out string file, out string subfolder, out string outType, out string backendError))
                {
                    job.Progress = Math.Min(0.8f, job.Progress + 0.05f);
                    job.Phase = "progress";
                    if (nowMs - job.NextAttemptUnixMs > 240000 && job.NextAttemptUnixMs > 0)
                        Fail(job, "timed out after 240s");
                    else if (job.NextAttemptUnixMs == 0) job.NextAttemptUnixMs = nowMs;
                    return;
                }
                if (failedInBackend)
                {
                    Fail(job, string.IsNullOrEmpty(backendError) ? "backend execution failed" : backendError);
                    return;
                }
                if (!completed)
                {
                    job.Progress = Math.Min(0.8f, job.Progress + 0.05f);
                    job.Phase = "progress";
                    if (nowMs - job.NextAttemptUnixMs > 240000 && job.NextAttemptUnixMs > 0)
                        Fail(job, "timed out after 240s");
                    else if (job.NextAttemptUnixMs == 0) job.NextAttemptUnixMs = nowMs;
                    return;
                }
                if (file.Length == 0)
                {
                    Fail(job, "history had no output filename");
                    return;
                }
                job.UploadedName = file;
                job.OutputSubfolder = subfolder;
                job.OutputType = outType;
                job.Stage = "download";
                job.Progress = 0.9f;
                return;
            }
            if (!Mp4Check.TryRead(response.Body, out int frames, out float duration, out string mediaError))
            {
                Fail(job, mediaError);
                return;
            }
            string sha = Sha(response.Body);
            string dir = Path.Combine(archiveRoot ?? "", LtxWorkflow.Safe(job.OwnerId));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, LtxWorkflow.Safe(job.EpisodeId) + ".mp4");
            try
            {
                File.WriteAllBytes(path, response.Body);
            }
            catch (IOException)
            {
                string shortSha = sha.Length >= 8 ? sha.Substring(0, 8) : sha;
                path = Path.Combine(dir, LtxWorkflow.Safe(job.EpisodeId) + "_" + shortSha + ".mp4");
                File.WriteAllBytes(path, response.Body);
            }
            var media = new DreamMediaReference
            {
                ContentSha256 = sha,
                RelativePath = path,
                MediaKind = "ltx-video",
                ByteSize = response.Body.Length,
                BackendName = "ComfyUI-LTX",
                ModelVersion = job.Checkpoint ?? "",
                ConfigSummary = job.Preset + " " + job.Width + "x" + job.Height + " frames=" + frames + " duration=" + duration.ToString("0.00", CultureInfo.InvariantCulture)
            };
            if (archive != null && !archive.TryAttachLateRenderResult(job.OwnerId, job.EpisodeId, job.InputSha, media, out string reason))
            {
                Fail(job, reason ?? "archive refused the file");
                return;
            }
            job.ArchivePath = path;
            job.Phase = "complete";
            job.Progress = 1f;
            job.Error = "";
            Log.Add("archived " + job.EpisodeId + " " + sha + " frames=" + frames);
        }

        static string PromptFor(IndividualMindView mind, DreamEpisodeRecord episode, bool diagnostic)
        {
            var sb = new StringBuilder();
            if (diagnostic) sb.Append("diagnostic ");
            sb.Append("dream");
            for (int i = 0; i < mind.PerceivedPatches.Count && i < 4; i++)
            {
                if (mind.PerceivedPatches[i] == null || mind.PerceivedPatches[i].ObjectId.Length == 0) continue;
                sb.Append(' ');
                sb.Append(mind.PerceivedPatches[i].ObjectId);
            }
            for (int i = 0; i < mind.Entities.Count && i < 4; i++)
            {
                sb.Append(' ');
                sb.Append(mind.Entities[i].EntityId);
            }
            if (episode.SourceMemoryIds != null)
                for (int i = 0; i < episode.SourceMemoryIds.Count && i < 3; i++)
                {
                    sb.Append(' ');
                    sb.Append(episode.SourceMemoryIds[i]);
                }
            return sb.ToString();
        }

        void Retry(DreamRenderJob job, long nowMs, string error)
        {
            job.Retries++;
            job.Error = error ?? "";
            if (job.Retries > MaxRetries)
            {
                Fail(job, error);
                return;
            }
            int delay = 1000 << Math.Min(5, job.Retries - 1);
            job.Phase = "retry-wait";
            job.NextAttemptUnixMs = nowMs + delay;
            Log.Add("retry " + job.Retries + " " + job.EpisodeId + " in " + delay + "ms: " + error);
        }

        void Fail(DreamRenderJob job, string error)
        {
            job.Phase = "failed";
            job.Error = error ?? "";
            Log.Add("failed " + job.EpisodeId + ": " + job.Error);
        }

        void FailNew(DreamEpisodeRecord episode, string error)
        {
            var job = new DreamRenderJob
            {
                EpisodeId = episode.EpisodeId ?? "",
                OwnerId = episode.OwnerAgentId ?? "",
                Diagnostic = true,
                Phase = "failed",
                Error = error
            };
            Jobs.Add(job);
            episode.RenderStatus = DreamRenderStatus.Failed;
            episode.RenderError = error;
            Log.Add("failed " + job.EpisodeId + ": " + error);
        }

        void Trim()
        {
            while (ActiveDepth >= MaxDepth)
            {
                DreamRenderJob oldest = null;
                for (int i = 0; i < Jobs.Count; i++)
                    if (Jobs[i].Phase == "queued" || Jobs[i].Phase == "retry-wait")
                    {
                        oldest = Jobs[i];
                        break;
                    }
                if (oldest == null) break;
                oldest.Phase = "dropped";
                oldest.Error = "dropped oldest past the queue limit of " + MaxDepth;
                Log.Add(oldest.Error + " " + oldest.EpisodeId);
            }
        }

        DreamRenderJob Find(string episodeId)
        {
            for (int i = 0; i < Jobs.Count; i++)
                if (string.Equals(Jobs[i].EpisodeId, episodeId, StringComparison.Ordinal) && Jobs[i].Phase != "dropped")
                    return Jobs[i];
            return null;
        }

        static bool HasPlayable(DreamEpisodeRecord episode)
        {
            for (int i = 0; i < episode.Media.Count; i++)
            {
                string kind = episode.Media[i].MediaKind ?? "";
                if (kind.IndexOf("video", StringComparison.OrdinalIgnoreCase) >= 0 && episode.RenderStatus == DreamRenderStatus.Completed)
                    return true;
            }
            return false;
        }

        static bool TryReadHistoryResult(
            string json, string promptId,
            out bool completed, out bool failedInBackend,
            out string filename, out string subfolder, out string outputType, out string backendError)
        {
            completed = false;
            failedInBackend = false;
            filename = "";
            subfolder = "";
            outputType = "output";
            backendError = "";
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(promptId)) return false;

            object parsed = MiniJson.Parse(json);
            if (!(parsed is Dictionary<string, object> root)) return false;
            if (!root.TryGetValue(promptId, out object entryObj) || !(entryObj is Dictionary<string, object> entry))
                return false;

            if (entry.TryGetValue("status", out object statusObj) && statusObj is Dictionary<string, object> statusMap)
            {
                string statusStr = statusMap.TryGetValue("status_str", out object ss) ? MiniJson.AsString(ss) : "";
                if (string.Equals(statusStr, "error", StringComparison.OrdinalIgnoreCase))
                {
                    failedInBackend = true;
                    backendError = "comfyui status_str=error";
                    return true;
                }
                bool isCompletedFlag = statusMap.TryGetValue("completed", out object compObj) && compObj is bool cb && cb;
                if (!string.Equals(statusStr, "success", StringComparison.OrdinalIgnoreCase) && !isCompletedFlag)
                    return false;
            }
            else if (json.IndexOf("success", StringComparison.Ordinal) < 0)
            {
                return false;
            }

            completed = true;
            if (!entry.TryGetValue("outputs", out object outputsObj) || !(outputsObj is Dictionary<string, object> outputs))
                return true;

            string fallbackFile = "", fallbackSub = "", fallbackType = "output";
            foreach (var nodeKv in outputs)
            {
                if (!(nodeKv.Value is Dictionary<string, object> nodeMap)) continue;
                foreach (string bucket in new[] { "videos", "gifs", "images" })
                {
                    if (!nodeMap.TryGetValue(bucket, out object listObj) || !(listObj is List<object> items)) continue;
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (!(items[i] is Dictionary<string, object> itemMap)) continue;
                        string f = itemMap.TryGetValue("filename", out object fo) ? MiniJson.AsString(fo) : "";
                        if (string.IsNullOrEmpty(f)) continue;
                        string sub = itemMap.TryGetValue("subfolder", out object so) ? MiniJson.AsString(so) : "";
                        string tp = itemMap.TryGetValue("type", out object to) ? MiniJson.AsString(to) : "";
                        if (string.IsNullOrEmpty(tp)) tp = "output";
                        if (f.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
                        {
                            filename = f;
                            subfolder = sub ?? "";
                            outputType = tp;
                            return true;
                        }
                        if (string.IsNullOrEmpty(fallbackFile))
                        {
                            fallbackFile = f;
                            fallbackSub = sub ?? "";
                            fallbackType = tp;
                        }
                    }
                }
            }
            filename = fallbackFile;
            subfolder = fallbackSub;
            outputType = fallbackType;
            return true;
        }

        static ComfyHttpCall Get(string path) => new ComfyHttpCall { Method = "GET", Path = path, TimeoutMs = 4000 };

        static ComfyHttpCall Post(string path, byte[] body, string type) =>
            new ComfyHttpCall { Method = "POST", Path = path, Body = body, ContentType = type, TimeoutMs = 4000 };

        static byte[] Multipart(DreamRenderJob job)
        {
            byte[] png = DreamMediaVerifier.EncodeValidRgbaPng(job.ConditionWidth, job.ConditionHeight, job.ConditioningRgba);
            string head = "--dreamer\r\nContent-Disposition: form-data; name=\"image\"; filename=\"dream.png\"\r\nContent-Type: image/png\r\n\r\n";
            byte[] headBytes = Encoding.UTF8.GetBytes(head);
            byte[] tail = Encoding.UTF8.GetBytes("\r\n--dreamer--\r\n");
            var all = new byte[headBytes.Length + png.Length + tail.Length];
            Buffer.BlockCopy(headBytes, 0, all, 0, headBytes.Length);
            Buffer.BlockCopy(png, 0, all, headBytes.Length, png.Length);
            Buffer.BlockCopy(tail, 0, all, headBytes.Length + png.Length, tail.Length);
            return all;
        }

        static string Sha(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        static long FindLong(string json, string key)
        {
            int at = json.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
            if (at < 0) return 0;
            int colon = json.IndexOf(':', at);
            if (colon < 0) return 0;
            int i = colon + 1;
            while (i < json.Length && (json[i] == ' ' || json[i] == '\n')) i++;
            int start = i;
            while (i < json.Length && char.IsDigit(json[i])) i++;
            if (i == start) return 0;
            return long.Parse(json.Substring(start, i - start), CultureInfo.InvariantCulture);
        }

        static string ReadJsonStringAfter(string json, int keyAt)
        {
            int colon = json.IndexOf(':', keyAt);
            int quote = colon < 0 ? -1 : json.IndexOf('"', colon + 1);
            if (quote < 0) return "";
            int end = json.IndexOf('"', quote + 1);
            if (end < 0) return "";
            return json.Substring(quote + 1, end - quote - 1);
        }
    }

    public static class DreamPlaybackCatalog
    {
        public static bool TryLoad(string path, out int frames, out float durationSeconds, out string error)
        {
            frames = 0;
            durationSeconds = 0f;
            error = "";
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                error = "playback file is missing";
                return false;
            }
            byte[] data = File.ReadAllBytes(path);
            return Mp4Check.TryRead(data, out frames, out durationSeconds, out error);
        }
    }
}
