using System;
using System.Collections.Generic;
using System.IO;
using DreamMachine.Util;

namespace DreamMachine.Vision
{
    public enum VisualQualityProfile
    {
        Economy = 0,
        Standard = 1,
        High = 2,
        Research = 3
    }

    public static class VisualQualityProfiles
    {
        public static void Dimensions(VisualQualityProfile profile, out int width, out int height)
        {
            switch (profile)
            {
                case VisualQualityProfile.Economy:
                    width = 320;
                    height = 180;
                    return;
                case VisualQualityProfile.High:
                    width = 1280;
                    height = 720;
                    return;
                case VisualQualityProfile.Research:
                    width = 1920;
                    height = 1080;
                    return;
                default:
                    width = 640;
                    height = 360;
                    return;
            }
        }

        public static string Label(VisualQualityProfile profile)
        {
            Dimensions(profile, out int w, out int h);
            return $"{profile} ({w}x{h})";
        }
    }

    public sealed class VisualPerceptionSettings
    {
        public VisualQualityProfile RequestedProfile = VisualQualityProfile.Standard;
        public float RequestedSamplingIntervalSeconds = 0.25f;
        public float MinSamplingIntervalSeconds = 0.05f;
        public float MaxSamplingIntervalSeconds = 2.0f;
        public bool AutoPerformanceProtection = true;
        public bool ReduceDuringLtxGeneration = true;
        public bool PauseEyeCaptureDuringSleep = true;
        public float FrameBudgetMs = 20.0f;
    }

    /// <summary>
    /// Independently governs visual resolution and sampling rate under GPU, frame-time, LTX, or sleep pressure.
    /// Explicitly reports every adaptive degradation (never silently downgrades sensory fidelity).
    /// </summary>
    public sealed class VisualPerformanceGovernor
    {
        public VisualQualityProfile EffectiveProfile { get; private set; } = VisualQualityProfile.Standard;
        public float EffectiveSamplingIntervalSeconds { get; private set; } = 0.25f;
        public bool AdaptiveDegraded { get; private set; }
        public string DegradationReason { get; private set; } = "Nominal";
        public double LastWallFrameMs { get; private set; }
        public double LastCameraRenderMs { get; private set; }
        public bool LtxBusy { get; private set; }
        public bool SleepReducedRendering { get; private set; }
        public int AdaptiveDegradationCount { get; private set; }

        public void Evaluate(
            VisualPerceptionSettings settings,
            double wallFrameMs,
            double cameraRenderMs,
            bool ltxBusy,
            bool allLearnersSleeping)
        {
            if (settings == null) settings = new VisualPerceptionSettings();
            LastWallFrameMs = wallFrameMs;
            LastCameraRenderMs = cameraRenderMs;
            LtxBusy = ltxBusy;

            float reqInterval = Math.Clamp(
                settings.RequestedSamplingIntervalSeconds,
                settings.MinSamplingIntervalSeconds,
                settings.MaxSamplingIntervalSeconds);

            if (allLearnersSleeping && settings.PauseEyeCaptureDuringSleep)
            {
                EffectiveProfile = settings.RequestedProfile;
                EffectiveSamplingIntervalSeconds = settings.MaxSamplingIntervalSeconds;
                SleepReducedRendering = true;
                AdaptiveDegraded = false;
                DegradationReason = "Sleep GPU conservation (learner eyes closed; night cognition remains active)";
                return;
            }

            SleepReducedRendering = false;
            if (!settings.AutoPerformanceProtection)
            {
                EffectiveProfile = settings.RequestedProfile;
                EffectiveSamplingIntervalSeconds = reqInterval;
                AdaptiveDegraded = false;
                DegradationReason = "Nominal (auto-protection disabled)";
                return;
            }

            bool ltxPressure = ltxBusy && settings.ReduceDuringLtxGeneration;
            bool framePressure = wallFrameMs > settings.FrameBudgetMs * 1.45;
            bool cameraPressure = cameraRenderMs > settings.FrameBudgetMs * 0.70;

            if (!ltxPressure && !framePressure && !cameraPressure)
            {
                EffectiveProfile = settings.RequestedProfile;
                EffectiveSamplingIntervalSeconds = reqInterval;
                AdaptiveDegraded = false;
                DegradationReason = "Nominal";
                return;
            }

            VisualQualityProfile target = settings.RequestedProfile;
            float interval = Math.Min(settings.MaxSamplingIntervalSeconds, Math.Max(reqInterval * 2.0f, 0.50f));
            var reasons = new List<string>(3);
            if (ltxPressure) reasons.Add("LTX GPU generation active");
            if (framePressure) reasons.Add($"frame {wallFrameMs:F1}ms > {settings.FrameBudgetMs * 1.45:F1}ms");
            if (cameraPressure) reasons.Add($"eye cam {cameraRenderMs:F1}ms");

            // Step down resolution tier cleanly only if running above Standard or severe frame/LTX pressure.
            if ((int)target > (int)VisualQualityProfile.Standard || (framePressure && cameraPressure))
            {
                if ((int)target > (int)VisualQualityProfile.Economy)
                    target = (VisualQualityProfile)((int)target - 1);
            }

            bool wasDegraded = AdaptiveDegraded;
            EffectiveProfile = target;
            EffectiveSamplingIntervalSeconds = interval;
            AdaptiveDegraded = target != settings.RequestedProfile || interval > reqInterval + 1e-4f;
            DegradationReason = string.Join("; ", reasons);
            if (AdaptiveDegraded && !wasDegraded)
                AdaptiveDegradationCount++;
        }
    }

    public static class NaturalVisionExtractor
    {
        public static float[] ExtractNaturalVisualPatch(byte[] rgba, int width, int height)
        {
            var patch = new float[16];
            if (rgba == null || width <= 0 || height <= 0 || rgba.Length < width * height * 4)
                return patch;

            const int grid = 4;
            int stepX = Math.Max(1, width / 64);
            int stepY = Math.Max(1, height / 36);
            for (int gy = 0; gy < grid; gy++)
            for (int gx = 0; gx < grid; gx++)
            {
                int x0 = (gx * width) / grid;
                int x1 = Math.Max(x0 + 1, ((gx + 1) * width) / grid);
                int y0 = (gy * height) / grid;
                int y1 = Math.Max(y0 + 1, ((gy + 1) * height) / grid);

                double sum = 0.0;
                int cnt = 0;
                for (int y = y0; y < y1; y += stepY)
                for (int x = x0; x < x1; x += stepX)
                {
                    int idx = (y * width + x) * 4;
                    if (idx + 3 >= rgba.Length) continue;
                    double luma = (0.299 * rgba[idx] + 0.587 * rgba[idx + 1] + 0.114 * rgba[idx + 2]) / 255.0;
                    sum += luma;
                    cnt++;
                }
                patch[gy * grid + gx] = cnt > 0 ? (float)(sum / cnt) : 0f;
            }
            return patch;
        }

        public static void ExtractSalientColorAndContrast(
            byte[] rgba, int width, int height,
            out byte meanR, out byte meanG, out byte meanB, out float contrast)
        {
            meanR = meanG = meanB = 0;
            contrast = 0f;
            if (rgba == null || width <= 0 || height <= 0 || rgba.Length < width * height * 4)
                return;

            int stepX = Math.Max(1, width / 64);
            int stepY = Math.Max(1, height / 36);
            double sr = 0, sg = 0, sb = 0, sl = 0, sl2 = 0;
            int cnt = 0;
            for (int y = 0; y < height; y += stepY)
            for (int x = 0; x < width; x += stepX)
            {
                int idx = (y * width + x) * 4;
                if (idx + 3 >= rgba.Length) continue;
                byte r = rgba[idx];
                byte g = rgba[idx + 1];
                byte b = rgba[idx + 2];
                sr += r;
                sg += g;
                sb += b;
                double luma = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0;
                sl += luma;
                sl2 += luma * luma;
                cnt++;
            }
            if (cnt == 0) return;
            meanR = (byte)Math.Clamp((int)Math.Round(sr / cnt), 0, 255);
            meanG = (byte)Math.Clamp((int)Math.Round(sg / cnt), 0, 255);
            meanB = (byte)Math.Clamp((int)Math.Round(sb / cnt), 0, 255);
            double meanL = sl / cnt;
            double var = Math.Max(0.0, sl2 / cnt - meanL * meanL);
            contrast = (float)Math.Clamp(Math.Sqrt(var) * 2.5, 0.0, 1.0);
        }

        public static float MeanVisualDifference(float[] a, float[] b)
        {
            if (a == null || b == null || a.Length == 0 || b.Length == 0) return 1f;
            int n = Math.Min(a.Length, b.Length);
            double diff = 0.0;
            for (int i = 0; i < n; i++) diff += Math.Abs(a[i] - b[i]);
            return (float)Math.Clamp((diff / n) * 2.5, 0.0, 1.0);
        }

        public static byte[] DownsampleRgba(byte[] src, int srcW, int srcH, int dstW, int dstH)
        {
            if (src == null || srcW <= 0 || srcH <= 0 || dstW <= 0 || dstH <= 0 || src.Length < srcW * srcH * 4)
                return Array.Empty<byte>();
            if (srcW == dstW && srcH == dstH)
            {
                var exact = new byte[src.Length];
                Buffer.BlockCopy(src, 0, exact, 0, src.Length);
                return exact;
            }
            var dst = new byte[dstW * dstH * 4];
            for (int y = 0; y < dstH; y++)
            {
                int sy = Math.Clamp((int)((y + 0.5f) * srcH / dstH), 0, srcH - 1);
                for (int x = 0; x < dstW; x++)
                {
                    int sx = Math.Clamp((int)((x + 0.5f) * srcW / dstW), 0, srcW - 1);
                    int sIdx = (sy * srcW + sx) * 4;
                    int dIdx = (y * dstW + x) * 4;
                    dst[dIdx] = src[sIdx];
                    dst[dIdx + 1] = src[sIdx + 1];
                    dst[dIdx + 2] = src[sIdx + 2];
                    dst[dIdx + 3] = 255;
                }
            }
            return dst;
        }
    }

    public sealed class VisualKeyframeRecord
    {
        public string KeyframeId = "";
        public long SimMs;
        public int Day;
        public string ProfileUsed = "Standard";
        public int SourceWidth;
        public int SourceHeight;
        public int StoredWidth;
        public int StoredHeight;
        public float NoveltyScore;
        public float AttentionSalience;
        public float EmotionalRelevance;
        public float EpisodicSignificance;
        public float RetentionScore;
        public string LinkedMemoryId = "";
        public string PngBase64 = "";
        public string DiskPath = "";
        public float[] VisualFeatures = new float[16];

        public Dictionary<string, object> ToData()
        {
            var featList = new List<object>(VisualFeatures.Length);
            for (int i = 0; i < VisualFeatures.Length; i++) featList.Add(VisualFeatures[i]);
            var data = new Dictionary<string, object>
            {
                { "id", KeyframeId ?? "" },
                { "simMs", SimMs },
                { "day", Day },
                { "profile", ProfileUsed ?? "Standard" },
                { "srcW", SourceWidth },
                { "srcH", SourceHeight },
                { "stW", StoredWidth },
                { "stH", StoredHeight },
                { "nov", NoveltyScore },
                { "att", AttentionSalience },
                { "emo", EmotionalRelevance },
                { "epi", EpisodicSignificance },
                { "ret", RetentionScore },
                { "memId", LinkedMemoryId ?? "" },
                { "png", PngBase64 ?? "" },
                { "feat", featList }
            };
            if (!string.IsNullOrEmpty(DiskPath)) data["disk"] = DiskPath;
            return data;
        }

        public static VisualKeyframeRecord FromData(Dictionary<string, object> d)
        {
            if (d == null) return null;
            var rec = new VisualKeyframeRecord
            {
                KeyframeId = d.TryGetValue("id", out object id) ? MiniJson.AsString(id) : "",
                SimMs = d.TryGetValue("simMs", out object sm) ? Convert.ToInt64(sm) : 0L,
                Day = d.TryGetValue("day", out object dy) ? MiniJson.AsInt(dy) : 0,
                ProfileUsed = d.TryGetValue("profile", out object pr) ? MiniJson.AsString(pr) : "Standard",
                SourceWidth = d.TryGetValue("srcW", out object sw) ? MiniJson.AsInt(sw) : 0,
                SourceHeight = d.TryGetValue("srcH", out object sh) ? MiniJson.AsInt(sh) : 0,
                StoredWidth = d.TryGetValue("stW", out object stw) ? MiniJson.AsInt(stw) : 0,
                StoredHeight = d.TryGetValue("stH", out object sth) ? MiniJson.AsInt(sth) : 0,
                NoveltyScore = d.TryGetValue("nov", out object nv) ? MiniJson.AsFloat(nv) : 0f,
                AttentionSalience = d.TryGetValue("att", out object at) ? MiniJson.AsFloat(at) : 0f,
                EmotionalRelevance = d.TryGetValue("emo", out object em) ? MiniJson.AsFloat(em) : 0f,
                EpisodicSignificance = d.TryGetValue("epi", out object ep) ? MiniJson.AsFloat(ep) : 0f,
                RetentionScore = d.TryGetValue("ret", out object rt) ? MiniJson.AsFloat(rt) : 0f,
                LinkedMemoryId = d.TryGetValue("memId", out object mid) ? MiniJson.AsString(mid) : "",
                PngBase64 = d.TryGetValue("png", out object pn) ? MiniJson.AsString(pn) : "",
                DiskPath = d.TryGetValue("disk", out object dk) ? MiniJson.AsString(dk) : ""
            };
            if (d.TryGetValue("feat", out object fo) && fo is List<object> fl)
            {
                for (int i = 0; i < Math.Min(rec.VisualFeatures.Length, fl.Count); i++)
                    rec.VisualFeatures[i] = MiniJson.AsFloat(fl[i]);
            }
            return rec;
        }
    }

    /// <summary>
    /// Bounded working sensory cache selectively retaining compressed actual eye keyframes
    /// by novelty, attention, emotional relevance, and episodic significance.
    /// Not a fourth cognitive library — retains compressed visuals bound to Library III memory IDs.
    /// </summary>
    public sealed class VisualKeyframeMemory
    {
        public const int MaxCapacity = 24;
        public const int StoredThumbWidth = 160;
        public const int StoredThumbHeight = 90;
        public const int SalientWidth = 320;
        public const int SalientHeight = 180;
        public const int DefaultByteBudget = 8 * 1024 * 1024;
        public const float MinRetentionScore = 0.28f;

        public readonly List<VisualKeyframeRecord> Keyframes = new List<VisualKeyframeRecord>();
        public int TotalEvaluatedFrames { get; private set; }
        public int TotalRetainedCount { get; private set; }
        public int TotalSkippedRedundant { get; private set; }

        public VisualKeyframeRecord LatestKeyframe => Keyframes.Count > 0 ? Keyframes[Keyframes.Count - 1] : null;

        public bool TryRetainKeyframe(
            byte[] naturalRgba,
            int srcWidth,
            int srcHeight,
            long simMs,
            int day,
            VisualQualityProfile profile,
            float attentionSalience,
            float emotionalRelevance,
            float episodicSignificance,
            string linkedMemoryId,
            out VisualKeyframeRecord retained)
        {
            retained = null;
            TotalEvaluatedFrames++;
            if (naturalRgba == null || srcWidth <= 0 || srcHeight <= 0 || naturalRgba.Length < srcWidth * srcHeight * 4)
            {
                TotalSkippedRedundant++;
                return false;
            }

            float[] features = NaturalVisionExtractor.ExtractNaturalVisualPatch(naturalRgba, srcWidth, srcHeight);
            float novelty = Keyframes.Count == 0
                ? 1.0f
                : NaturalVisionExtractor.MeanVisualDifference(features, Keyframes[Keyframes.Count - 1].VisualFeatures);

            float att = Math.Clamp(attentionSalience, 0f, 1f);
            float emo = Math.Clamp(emotionalRelevance, 0f, 1f);
            float epi = Math.Clamp(episodicSignificance, 0f, 1f);
            float score = novelty * 0.42f + att * 0.23f + emo * 0.18f + epi * 0.17f;

            // Always retain first keyframe or high-salience/novel moments; skip redundant idle duplicates.
            if (Keyframes.Count > 0 && novelty < 0.08f && score < 0.55f)
            {
                TotalSkippedRedundant++;
                return false;
            }
            if (Keyframes.Count > 0 && score < MinRetentionScore)
            {
                TotalSkippedRedundant++;
                return false;
            }

            byte[] thumbRgba = NaturalVisionExtractor.DownsampleRgba(
                naturalRgba, srcWidth, srcHeight, StoredThumbWidth, StoredThumbHeight);
            byte[] png = DreamMediaVerifier.EncodeValidRgbaPng(StoredThumbWidth, StoredThumbHeight, thumbRgba);

            retained = new VisualKeyframeRecord
            {
                KeyframeId = $"vkf:{day}:{simMs}:{TotalRetainedCount + 1}",
                SimMs = simMs,
                Day = day,
                ProfileUsed = profile.ToString(),
                SourceWidth = srcWidth,
                SourceHeight = srcHeight,
                StoredWidth = StoredThumbWidth,
                StoredHeight = StoredThumbHeight,
                NoveltyScore = novelty,
                AttentionSalience = att,
                EmotionalRelevance = emo,
                EpisodicSignificance = epi,
                RetentionScore = score,
                LinkedMemoryId = linkedMemoryId ?? "",
                PngBase64 = Convert.ToBase64String(png),
                VisualFeatures = features
            };

            if (Keyframes.Count >= MaxCapacity)
            {
                int evictIdx = 0;
                float lowest = float.MaxValue;
                for (int i = 0; i < Keyframes.Count - 1; i++)
                {
                    if (Keyframes[i].RetentionScore < lowest)
                    {
                        lowest = Keyframes[i].RetentionScore;
                        evictIdx = i;
                    }
                }
                Keyframes.RemoveAt(evictIdx);
            }

            Keyframes.Add(retained);
            TotalRetainedCount++;
            return true;
        }

        public bool TryRetainSalientKeyframe(
            byte[] naturalRgba, int srcWidth, int srcHeight, long simMs, int day,
            VisualQualityProfile profile, float attentionSalience, float emotionalRelevance,
            float episodicSignificance, string linkedMemoryId, out VisualKeyframeRecord retained)
        {
            retained = null;
            int before = Keyframes.Count;
            if (!TryRetainKeyframe(naturalRgba, srcWidth, srcHeight, simMs, day, profile,
                attentionSalience, emotionalRelevance, episodicSignificance, linkedMemoryId, out retained))
                return false;
            if (retained == null || retained.RetentionScore < 0.75f) return true;
            byte[] wide = NaturalVisionExtractor.DownsampleRgba(naturalRgba, srcWidth, srcHeight, SalientWidth, SalientHeight);
            byte[] png = DreamMediaVerifier.EncodeValidRgbaPng(SalientWidth, SalientHeight, wide);
            retained.StoredWidth = SalientWidth;
            retained.StoredHeight = SalientHeight;
            retained.PngBase64 = Convert.ToBase64String(png);
            retained.ProfileUsed = profile + "+salient";
            return Keyframes.Count >= before;
        }

        public int EstimatedBytes()
        {
            int bytes = 0;
            for (int i = 0; i < Keyframes.Count; i++)
            {
                string png = Keyframes[i].PngBase64;
                if (!string.IsNullOrEmpty(png)) bytes += (png.Length * 3) / 4;
            }
            return bytes;
        }

        public int EvictForByteBudget(int maxBytes)
        {
            int removed = 0;
            while (Keyframes.Count > 1 && EstimatedBytes() > maxBytes)
            {
                int evict = 0;
                float lowest = float.MaxValue;
                for (int i = 0; i < Keyframes.Count - 1; i++)
                {
                    if (Keyframes[i].RetentionScore < lowest)
                    {
                        lowest = Keyframes[i].RetentionScore;
                        evict = i;
                    }
                }
                Keyframes.RemoveAt(evict);
                removed++;
            }
            return removed;
        }

        public void SpillToDirectoryAsync(string directory, Action<int> onDone)
        {
            var copies = new List<KeyValuePair<string, byte[]>>();
            for (int i = 0; i < Keyframes.Count; i++)
            {
                VisualKeyframeRecord rec = Keyframes[i];
                if (string.IsNullOrEmpty(rec.PngBase64)) continue;
                try { copies.Add(new KeyValuePair<string, byte[]>(rec.KeyframeId, Convert.FromBase64String(rec.PngBase64))); }
                catch (FormatException) { }
            }
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                int written = 0;
                try
                {
                    if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                    for (int i = 0; i < copies.Count; i++)
                    {
                        string path = Path.Combine(directory, SafeFile(copies[i].Key) + ".png");
                        File.WriteAllBytes(path, copies[i].Value);
                        written++;
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                onDone?.Invoke(written);
            });
        }

        static string SafeFile(string value)
        {
            if (string.IsNullOrEmpty(value)) return "frame";
            var chars = value.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (!char.IsLetterOrDigit(chars[i]) && chars[i] != '-' && chars[i] != '_') chars[i] = '_';
            return new string(chars);
        }

        public Dictionary<string, object> ToData()
        {
            var list = new List<object>(Keyframes.Count);
            for (int i = 0; i < Keyframes.Count; i++) list.Add(Keyframes[i].ToData());
            return new Dictionary<string, object>
            {
                { "evaluated", TotalEvaluatedFrames },
                { "retained", TotalRetainedCount },
                { "skipped", TotalSkippedRedundant },
                { "frames", list }
            };
        }

        public static VisualKeyframeMemory FromData(Dictionary<string, object> d)
        {
            var mem = new VisualKeyframeMemory();
            if (d == null) return mem;
            if (d.TryGetValue("evaluated", out object ev)) mem.TotalEvaluatedFrames = MiniJson.AsInt(ev);
            if (d.TryGetValue("retained", out object rt)) mem.TotalRetainedCount = MiniJson.AsInt(rt);
            if (d.TryGetValue("skipped", out object sk)) mem.TotalSkippedRedundant = MiniJson.AsInt(sk);
            if (d.TryGetValue("frames", out object fr) && fr is List<object> rows)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    var rec = VisualKeyframeRecord.FromData(MiniJson.AsObject(rows[i]));
                    if (rec != null) mem.Keyframes.Add(rec);
                }
            }
            return mem;
        }
    }
}
