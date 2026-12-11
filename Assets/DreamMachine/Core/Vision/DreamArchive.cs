using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Util;

namespace DreamMachine.Vision
{
    public enum DreamRenderStatus : byte
    {
        ProceduralOnly = 0,
        Queued = 1,
        Completed = 2,
        Failed = 3,
        StaleRejected = 4
    }

    public sealed class DreamMediaReference
    {
        public string ContentSha256 = "";
        public string RelativePath = "";
        public string MediaKind = "procedural-rgb";
        public long ByteSize;
        public string BackendName = "procedural";
        public string ModelVersion = "v1";
        public string GenerationSeed = "";
        public string ConfigSummary = "";

        public DreamMediaReference Clone()
        {
            return new DreamMediaReference
            {
                ContentSha256 = ContentSha256 ?? "",
                RelativePath = RelativePath ?? "",
                MediaKind = MediaKind ?? "procedural-rgb",
                ByteSize = ByteSize,
                BackendName = BackendName ?? "",
                ModelVersion = ModelVersion ?? "",
                GenerationSeed = GenerationSeed ?? "",
                ConfigSummary = ConfigSummary ?? ""
            };
        }

        public Dictionary<string, object> ToData()
        {
            return new Dictionary<string, object>
            {
                { "contentSha256", ContentSha256 ?? "" },
                { "relativePath", RelativePath ?? "" },
                { "mediaKind", MediaKind ?? "" },
                { "byteSize", ByteSize },
                { "backendName", BackendName ?? "" },
                { "modelVersion", ModelVersion ?? "" },
                { "generationSeed", GenerationSeed ?? "" },
                { "configSummary", ConfigSummary ?? "" }
            };
        }

        public static DreamMediaReference FromData(Dictionary<string, object> d)
        {
            return new DreamMediaReference
            {
                ContentSha256 = d.TryGetValue("contentSha256", out object cs) ? MiniJson.AsString(cs) : "",
                RelativePath = d.TryGetValue("relativePath", out object rp) ? MiniJson.AsString(rp) : "",
                MediaKind = d.TryGetValue("mediaKind", out object mk) ? MiniJson.AsString(mk) : "procedural-rgb",
                ByteSize = d.TryGetValue("byteSize", out object bs) ? Convert.ToInt64(bs, CultureInfo.InvariantCulture) : 0L,
                BackendName = d.TryGetValue("backendName", out object bn) ? MiniJson.AsString(bn) : "",
                ModelVersion = d.TryGetValue("modelVersion", out object mv) ? MiniJson.AsString(mv) : "",
                GenerationSeed = d.TryGetValue("generationSeed", out object gs) ? MiniJson.AsString(gs) : "",
                ConfigSummary = d.TryGetValue("configSummary", out object cfg) ? MiniJson.AsString(cfg) : ""
            };
        }
    }

    public sealed class DreamNeuralSummary
    {
        public bool IsMeasured;
        public long WetwareSpikes;
        public float MeanPopulationRate;
        public string BackendKind = "SiliconOnly";

        public DreamNeuralSummary Clone()
        {
            return new DreamNeuralSummary
            {
                IsMeasured = IsMeasured,
                WetwareSpikes = WetwareSpikes,
                MeanPopulationRate = MeanPopulationRate,
                BackendKind = BackendKind ?? "SiliconOnly"
            };
        }

        public Dictionary<string, object> ToData()
        {
            return new Dictionary<string, object>
            {
                { "isMeasured", IsMeasured },
                { "wetwareSpikes", WetwareSpikes },
                { "meanPopulationRate", MeanPopulationRate },
                { "backendKind", BackendKind ?? "" }
            };
        }

        public static DreamNeuralSummary FromData(Dictionary<string, object> d)
        {
            return new DreamNeuralSummary
            {
                IsMeasured = d.TryGetValue("isMeasured", out object m) && Convert.ToBoolean(m, CultureInfo.InvariantCulture),
                WetwareSpikes = d.TryGetValue("wetwareSpikes", out object s) ? Convert.ToInt64(s, CultureInfo.InvariantCulture) : 0L,
                MeanPopulationRate = d.TryGetValue("meanPopulationRate", out object r) ? MiniJson.AsFloat(r) : 0f,
                BackendKind = d.TryGetValue("backendKind", out object bk) ? MiniJson.AsString(bk) : "SiliconOnly"
            };
        }
    }

    /// <summary>
    /// Persistent record for a single sleep dream episode bound to one learner and timestamp.
    /// Explicitly distinguished from firsthand waking observations.
    /// </summary>
    public sealed class DreamEpisodeRecord
    {
        public string EpisodeId = "";
        public string OwnerAgentId = "";
        public int SleepEpisodeNumber;
        public int Day;
        public long StartTimestampMs;
        public long EndTimestampMs;
        public string InputChecksumSha256 = "";
        public List<string> SourceMemoryIds = new List<string>();
        public List<string> LibraryTwoPossibilities = new List<string>();
        public string ProceduralReconstructionSummary = "";
        public string ProceduralRgbaBase64 = "";
        public List<string> AcousticOrMusicalFragments = new List<string>();
        public List<DreamSequenceFrame> ConstructedFrames = new List<DreamSequenceFrame>();
        public float EmotionalValence;
        public float EmotionalArousal;
        public float SleepPressureAtOnset;
        public DreamNeuralSummary NeuralSummary = new DreamNeuralSummary();
        public DreamRenderStatus RenderStatus = DreamRenderStatus.ProceduralOnly;
        public string RenderError = "";
        public List<DreamMediaReference> Media = new List<DreamMediaReference>();
        public bool WakingVerificationRun;
        public bool WakingVerificationAgreed;
        public string WakingInfluenceSummary = "";
        public string ImageProvenance = "";

        public DreamEpisodeRecord Clone()
        {
            var copy = new DreamEpisodeRecord
            {
                EpisodeId = EpisodeId ?? "",
                OwnerAgentId = OwnerAgentId ?? "",
                SleepEpisodeNumber = SleepEpisodeNumber,
                Day = Day,
                StartTimestampMs = StartTimestampMs,
                EndTimestampMs = EndTimestampMs,
                InputChecksumSha256 = InputChecksumSha256 ?? "",
                SourceMemoryIds = new List<string>(SourceMemoryIds),
                LibraryTwoPossibilities = new List<string>(LibraryTwoPossibilities),
                ProceduralReconstructionSummary = ProceduralReconstructionSummary ?? "",
                ProceduralRgbaBase64 = ProceduralRgbaBase64 ?? "",
                AcousticOrMusicalFragments = new List<string>(AcousticOrMusicalFragments),
                ConstructedFrames = ConstructedFrames.Select(frame => frame.Clone()).ToList(),
                EmotionalValence = EmotionalValence,
                EmotionalArousal = EmotionalArousal,
                SleepPressureAtOnset = SleepPressureAtOnset,
                NeuralSummary = (NeuralSummary ?? new DreamNeuralSummary()).Clone(),
                RenderStatus = RenderStatus,
                RenderError = RenderError ?? "",
                WakingVerificationRun = WakingVerificationRun,
                WakingVerificationAgreed = WakingVerificationAgreed,
                WakingInfluenceSummary = WakingInfluenceSummary ?? "",
                ImageProvenance = ImageProvenance ?? ""
            };
            for (int i = 0; i < Media.Count; i++)
                copy.Media.Add(Media[i].Clone());
            return copy;
        }

        public Dictionary<string, object> ToData()
        {
            var data = new Dictionary<string, object>
            {
                { "episodeId", EpisodeId ?? "" },
                { "ownerAgentId", OwnerAgentId ?? "" },
                { "sleepEpisodeNumber", SleepEpisodeNumber },
                { "day", Day },
                { "startTimestampMs", StartTimestampMs },
                { "endTimestampMs", EndTimestampMs },
                { "inputChecksumSha256", InputChecksumSha256 ?? "" },
                { "sourceMemoryIds", ToObjectList(SourceMemoryIds) },
                { "libraryTwoPossibilities", ToObjectList(LibraryTwoPossibilities) },
                { "proceduralSummary", ProceduralReconstructionSummary ?? "" },
                { "proceduralRgbaB64", ProceduralRgbaBase64 ?? "" },
                { "acousticFragments", ToObjectList(AcousticOrMusicalFragments) },
                { "valence", EmotionalValence },
                { "arousal", EmotionalArousal },
                { "sleepPressureAtOnset", SleepPressureAtOnset },
                { "neuralSummary", (NeuralSummary ?? new DreamNeuralSummary()).ToData() },
                { "renderStatus", (int)RenderStatus },
                { "renderError", RenderError ?? "" },
                { "media", Media.Select(m => (object)m.ToData()).ToList() },
                { "wakingVerificationRun", WakingVerificationRun },
                { "wakingVerificationAgreed", WakingVerificationAgreed },
                { "wakingInfluenceSummary", WakingInfluenceSummary ?? "" }
            };
            if (!string.IsNullOrEmpty(ImageProvenance)) data["imageProvenance"] = ImageProvenance;
            if (ConstructedFrames.Count > 0)
                data["constructedFrames"] = ConstructedFrames.Select(frame => (object)frame.ToData()).ToList();
            return data;
        }

        public static DreamEpisodeRecord FromData(Dictionary<string, object> d)
        {
            var ep = new DreamEpisodeRecord
            {
                EpisodeId = d.TryGetValue("episodeId", out object eid) ? MiniJson.AsString(eid) : "",
                OwnerAgentId = d.TryGetValue("ownerAgentId", out object oid) ? MiniJson.AsString(oid) : "",
                SleepEpisodeNumber = d.TryGetValue("sleepEpisodeNumber", out object sen) ? MiniJson.AsInt(sen) : 0,
                Day = d.TryGetValue("day", out object day) ? MiniJson.AsInt(day) : 0,
                StartTimestampMs = d.TryGetValue("startTimestampMs", out object st) ? Convert.ToInt64(st, CultureInfo.InvariantCulture) : 0L,
                EndTimestampMs = d.TryGetValue("endTimestampMs", out object et) ? Convert.ToInt64(et, CultureInfo.InvariantCulture) : 0L,
                InputChecksumSha256 = d.TryGetValue("inputChecksumSha256", out object ic) ? MiniJson.AsString(ic) : "",
                ProceduralReconstructionSummary = d.TryGetValue("proceduralSummary", out object ps) ? MiniJson.AsString(ps) : "",
                ProceduralRgbaBase64 = d.TryGetValue("proceduralRgbaB64", out object pb) ? MiniJson.AsString(pb) : "",
                EmotionalValence = d.TryGetValue("valence", out object ev) ? MiniJson.AsFloat(ev) : 0f,
                EmotionalArousal = d.TryGetValue("arousal", out object ea) ? MiniJson.AsFloat(ea) : 0f,
                SleepPressureAtOnset = d.TryGetValue("sleepPressureAtOnset", out object sp) ? MiniJson.AsFloat(sp) : 0f,
                RenderStatus = d.TryGetValue("renderStatus", out object rs) ? (DreamRenderStatus)MiniJson.AsInt(rs) : DreamRenderStatus.ProceduralOnly,
                RenderError = d.TryGetValue("renderError", out object re) ? MiniJson.AsString(re) : "",
                WakingVerificationRun = d.TryGetValue("wakingVerificationRun", out object wr) && Convert.ToBoolean(wr, CultureInfo.InvariantCulture),
                WakingVerificationAgreed = d.TryGetValue("wakingVerificationAgreed", out object wa) && Convert.ToBoolean(wa, CultureInfo.InvariantCulture),
                WakingInfluenceSummary = d.TryGetValue("wakingInfluenceSummary", out object wi) ? MiniJson.AsString(wi) : "",
                ImageProvenance = d.TryGetValue("imageProvenance", out object ipv) ? MiniJson.AsString(ipv) : ""
            };

            if (d.TryGetValue("sourceMemoryIds", out object sm) && sm != null)
                ep.SourceMemoryIds = ReadStringArray(sm);
            if (d.TryGetValue("libraryTwoPossibilities", out object l2) && l2 != null)
                ep.LibraryTwoPossibilities = ReadStringArray(l2);
            if (d.TryGetValue("acousticFragments", out object af) && af != null)
                ep.AcousticOrMusicalFragments = ReadStringArray(af);
            if (d.TryGetValue("constructedFrames", out object frames) && frames != null)
                foreach (object frame in MiniJson.AsArray(frames))
                    ep.ConstructedFrames.Add(DreamSequenceFrame.FromData(MiniJson.AsObject(frame)));
            if (d.TryGetValue("neuralSummary", out object ns) && ns != null)
                ep.NeuralSummary = DreamNeuralSummary.FromData(MiniJson.AsObject(ns));
            if (d.TryGetValue("media", out object med) && med != null)
            {
                List<object> rows = MiniJson.AsArray(med);
                for (int i = 0; i < rows.Count; i++)
                    ep.Media.Add(DreamMediaReference.FromData(MiniJson.AsObject(rows[i])));
            }
            return ep;
        }

        static List<object> ToObjectList(List<string> src)
        {
            var list = new List<object>(src.Count);
            for (int i = 0; i < src.Count; i++) list.Add(src[i]);
            return list;
        }

        static List<string> ReadStringArray(object obj)
        {
            List<object> raw = MiniJson.AsArray(obj);
            var list = new List<string>(raw.Count);
            for (int i = 0; i < raw.Count; i++) list.Add(MiniJson.AsString(raw[i]));
            return list;
        }
    }

    /// <summary>
    /// Append-only per-individual chronological dream archive and bounded media/provenance tracker.
    /// Safe late-render intake attaches completed outputs to existing episodes without overwriting live simulation state.
    /// </summary>
    public sealed class DreamArchive
    {
        public int MaxPendingRenderRequests = 4;
        public long StorageBudgetBytes = 256L * 1024L * 1024L;
        public List<DreamEpisodeRecord> Episodes { get; } = new List<DreamEpisodeRecord>();

        public long TotalStoredMediaBytes
        {
            get
            {
                var seenSha = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                long total = 0L;
                for (int i = 0; i < Episodes.Count; i++)
                {
                    for (int m = 0; m < Episodes[i].Media.Count; m++)
                    {
                        DreamMediaReference media = Episodes[i].Media[m];
                        if (string.IsNullOrEmpty(media.ContentSha256) || seenSha.Add(media.ContentSha256))
                            total += Math.Max(0L, media.ByteSize);
                    }
                }
                return total;
            }
        }

        public int PendingRequestCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < Episodes.Count; i++)
                {
                    if (Episodes[i].RenderStatus == DreamRenderStatus.Queued) count++;
                }
                return count;
            }
        }

        public DreamEpisodeRecord RecordSleepDreamEpisode(
            AgentPersistentState owner,
            int day,
            long startMs,
            long endMs,
            float sleepPressureAtOnset,
            IList<string> possibilities,
            IList<string> acousticFragments,
            bool queueExternalRender = false,
            IReadOnlyList<DreamSequenceFrame> constructedFrames = null)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));

            int seq = Episodes.Count + 1;
            string episodeId = $"{owner.AgentId ?? "squire"}:dream:{day}:{seq}";

            var sourceIds = new List<string>();
            if (constructedFrames != null)
            {
                sourceIds.AddRange(constructedFrames.SelectMany(frame => frame.SourceMemoryIds)
                    .Distinct(StringComparer.Ordinal));
            }
            else if (owner.Library != null)
            {
                foreach (BeliefRecord rec in owner.Library.All())
                {
                    if (rec.Origin == ExperienceOrigin.Lived || rec.Origin == ExperienceOrigin.Observed)
                        sourceIds.Add(rec.Id);
                    if (sourceIds.Count >= 6) break;
                }
            }

            // Reuse existing procedural camera dream reconstruction when available, otherwise generate deterministic 16x12 synthesis.
            byte[] rgba = null;
            BeliefRecord cameraDream = owner.Library != null ? owner.Library.GetOrNull("dream:camera:day" + day) : null;
            if (cameraDream != null)
                rgba = DreamRecombinator.RenderCameraDream(cameraDream);

            if (rgba == null)
                rgba = SynthesizeProceduralDreamGrid(owner.BirthSeed, seq, owner.Emotions != null ? owner.Emotions.Valence : 0f, sourceIds.Count);

            string rgbaB64 = Convert.ToBase64String(rgba);
            string procSha = ComputeSha256Hex(episodeId + "|" + rgbaB64);
            string inputSha = constructedFrames == null ? procSha : ComputeSha256Hex(
                procSha + "|" + MiniJson.Stringify(constructedFrames.Select(frame => (object)frame.ToData()).ToList()));

            var neural = new DreamNeuralSummary
            {
                IsMeasured = owner.HybridWetware != null && owner.HybridWetware.ElapsedMilliseconds > 0,
                WetwareSpikes = owner.HybridWetware != null ? owner.HybridWetware.TotalSpikes : 0L,
                MeanPopulationRate = owner.HybridWetware != null ? owner.HybridWetware.LastReadout.MeanRate : 0f,
                BackendKind = owner.HybridWetware != null ? owner.HybridWetware.BackendKind.ToString() : "SiliconOnly"
            };

            DreamRenderStatus initialStatus = queueExternalRender && PendingRequestCount < MaxPendingRenderRequests
                ? DreamRenderStatus.Queued
                : DreamRenderStatus.ProceduralOnly;

            var ep = new DreamEpisodeRecord
            {
                EpisodeId = episodeId,
                OwnerAgentId = owner.AgentId ?? "",
                SleepEpisodeNumber = seq,
                Day = day,
                StartTimestampMs = startMs,
                EndTimestampMs = Math.Max(startMs, endMs),
                InputChecksumSha256 = inputSha,
                SourceMemoryIds = sourceIds,
                LibraryTwoPossibilities = possibilities != null ? new List<string>(possibilities) : new List<string>(),
                ProceduralReconstructionSummary = $"16x12 procedural reconstruction ({sourceIds.Count} sources, sleepPressure={sleepPressureAtOnset:F2})",
                ProceduralRgbaBase64 = rgbaB64,
                AcousticOrMusicalFragments = acousticFragments != null ? new List<string>(acousticFragments) : new List<string>(),
                ConstructedFrames = constructedFrames?.Select(frame => frame.Clone()).ToList() ?? new List<DreamSequenceFrame>(),
                EmotionalValence = owner.Emotions != null ? owner.Emotions.Valence : 0f,
                EmotionalArousal = owner.Emotions != null ? owner.Emotions.Arousal : 0f,
                SleepPressureAtOnset = sleepPressureAtOnset,
                NeuralSummary = neural,
                RenderStatus = initialStatus
            };
            ep.Media.Add(new DreamMediaReference
            {
                ContentSha256 = procSha,
                RelativePath = "memory://procedural/" + episodeId + ".rgba",
                MediaKind = "procedural-rgb",
                ByteSize = rgba.Length,
                BackendName = "DreamRecombinator",
                ModelVersion = "16x12-v1",
                GenerationSeed = owner.BirthSeed.ToString(CultureInfo.InvariantCulture),
                ConfigSummary = "offline-procedural-baseline"
            });

            Episodes.Add(ep);
            return ep;
        }

        /// <summary>
        /// Safely attaches late neural-video or image render outputs to an existing dream episode
        /// WITHOUT rolling back or overwriting the live world checkpoint.
        /// </summary>
        public bool TryAttachLateRenderResult(
            string ownerAgentId,
            string episodeId,
            string expectedInputSha256,
            DreamMediaReference generatedMedia,
            out string reason)
        {
            reason = null;
            if (string.IsNullOrWhiteSpace(episodeId) || generatedMedia == null || string.IsNullOrWhiteSpace(generatedMedia.ContentSha256))
            {
                reason = "Generated dream intake requires episodeId and valid content SHA-256.";
                return false;
            }

            DreamEpisodeRecord target = null;
            for (int i = 0; i < Episodes.Count; i++)
            {
                if (Episodes[i].EpisodeId == episodeId)
                {
                    target = Episodes[i];
                    break;
                }
            }
            if (target == null)
            {
                reason = "No matching dream episode exists for late attachment.";
                return false;
            }

            if (!string.Equals(target.OwnerAgentId, ownerAgentId ?? "", StringComparison.Ordinal))
            {
                reason = "Owner mismatch: dream artifact belongs to a different individual.";
                return false;
            }

            if (!string.IsNullOrEmpty(expectedInputSha256) &&
                !string.Equals(target.InputChecksumSha256, expectedInputSha256, StringComparison.OrdinalIgnoreCase))
            {
                target.RenderStatus = DreamRenderStatus.StaleRejected;
                target.RenderError = "Input checksum mismatch; late artifact rejected without altering live state.";
                reason = target.RenderError;
                return false;
            }

            for (int i = 0; i < Episodes.Count; i++)
            {
                for (int m = 0; m < Episodes[i].Media.Count; m++)
                {
                    if (string.Equals(Episodes[i].Media[m].ContentSha256, generatedMedia.ContentSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        reason = "Content-addressed artifact SHA-256 already attached.";
                        return false;
                    }
                }
            }

            if (TotalStoredMediaBytes + Math.Max(0L, generatedMedia.ByteSize) > StorageBudgetBytes)
            {
                reason = "Dream storage budget exceeded; refusing unbudgeted media attachment.";
                return false;
            }

            target.Media.Add(generatedMedia.Clone());
            target.RenderStatus = DreamRenderStatus.Completed;
            target.RenderError = "";
            return true;
        }

        public void RecordRenderFailure(string episodeId, string errorReason)
        {
            for (int i = 0; i < Episodes.Count; i++)
            {
                if (Episodes[i].EpisodeId == episodeId)
                {
                    Episodes[i].RenderStatus = DreamRenderStatus.Failed;
                    Episodes[i].RenderError = errorReason ?? "Unknown render failure";
                    break;
                }
            }
        }

        public bool RecordWakingVerification(string episodeId, bool agreed, string influenceSummary)
        {
            for (int i = 0; i < Episodes.Count; i++)
            {
                if (Episodes[i].EpisodeId == episodeId)
                {
                    Episodes[i].WakingVerificationRun = true;
                    Episodes[i].WakingVerificationAgreed = agreed;
                    Episodes[i].WakingInfluenceSummary = influenceSummary ?? (agreed ? "waking-check-agreed" : "waking-check-null-or-diverged");
                    return true;
                }
            }
            return false;
        }

        /// <summary>Deep-copied read-only snapshot guaranteeing observatory inspection cannot mutate learner state.</summary>
        public DreamArchive CaptureReadOnlySnapshot()
        {
            var copy = new DreamArchive
            {
                MaxPendingRenderRequests = MaxPendingRenderRequests,
                StorageBudgetBytes = StorageBudgetBytes
            };
            for (int i = 0; i < Episodes.Count; i++)
                copy.Episodes.Add(Episodes[i].Clone());
            return copy;
        }

        public Dictionary<string, object> ToData()
        {
            return new Dictionary<string, object>
            {
                { "maxPending", MaxPendingRenderRequests },
                { "storageBudgetBytes", StorageBudgetBytes },
                { "episodes", Episodes.Select(e => (object)e.ToData()).ToList() }
            };
        }

        public static DreamArchive FromData(Dictionary<string, object> d)
        {
            var archive = new DreamArchive();
            if (d == null) return archive;
            if (d.TryGetValue("maxPending", out object mp)) archive.MaxPendingRenderRequests = MiniJson.AsInt(mp);
            if (d.TryGetValue("storageBudgetBytes", out object sb)) archive.StorageBudgetBytes = Convert.ToInt64(sb, CultureInfo.InvariantCulture);
            if (d.TryGetValue("episodes", out object eps) && eps != null)
            {
                List<object> rows = MiniJson.AsArray(eps);
                for (int i = 0; i < rows.Count; i++)
                    archive.Episodes.Add(DreamEpisodeRecord.FromData(MiniJson.AsObject(rows[i])));
            }
            return archive;
        }

        static byte[] SynthesizeProceduralDreamGrid(int birthSeed, int seq, float valence, int sourceCount)
        {
            var rgba = new byte[DreamRecombinator.DreamWidth * DreamRecombinator.DreamHeight * 4];
            var rng = new SeededRandom(birthSeed ^ (seq * 7919));
            byte baseR = (byte)Math.Clamp((int)(110 + valence * 70 + rng.NextInt(40)), 25, 240);
            byte baseG = (byte)Math.Clamp((int)(105 + sourceCount * 12 + rng.NextInt(40)), 25, 240);
            byte baseB = (byte)Math.Clamp((int)(135 - valence * 40 + rng.NextInt(40)), 25, 240);

            for (int cy = 0; cy < 3; cy++)
            {
                for (int cx = 0; cx < 4; cx++)
                {
                    byte r = (byte)Math.Clamp(baseR + rng.NextInt(55) - 25, 15, 250);
                    byte g = (byte)Math.Clamp(baseG + rng.NextInt(55) - 25, 15, 250);
                    byte b = (byte)Math.Clamp(baseB + rng.NextInt(55) - 25, 15, 250);
                    for (int py = cy * 4; py < (cy + 1) * 4; py++)
                    {
                        for (int px = cx * 4; px < (cx + 1) * 4; px++)
                        {
                            int o = 4 * (py * DreamRecombinator.DreamWidth + px);
                            rgba[o] = r;
                            rgba[o + 1] = g;
                            rgba[o + 2] = b;
                            rgba[o + 3] = 255;
                        }
                    }
                }
            }
            return rgba;
        }

        public static string ComputeFileSha256Hex(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !System.IO.File.Exists(filePath))
                return "";
            using (SHA256 sha = SHA256.Create())
            using (System.IO.FileStream stream = System.IO.File.OpenRead(filePath))
            {
                byte[] hash = sha.ComputeHash(stream);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        static string ComputeSha256Hex(string input)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(input ?? "");
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(bytes);
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }
    }
}
