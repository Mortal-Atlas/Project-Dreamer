using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DreamMachine.Body;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Mind;
using DreamMachine.Util;
using DreamMachine.Wetware;

namespace DreamMachine.Vision
{
    public enum DreamContactReplay { Relevant, Shuffled, Disabled }

    public sealed class DreamApproach
    {
        public string EntityId = "";
        public string SourceRecordId = "";
        public float ObjectX, ObjectY, ObjectZ;
        public float ActorX, ActorZ;
        public bool Inspected;

        public DreamApproach Clone() => (DreamApproach)MemberwiseClone();

        internal static DreamApproach Begin(SharedMentalCanvas canvas)
        {
            CanvasEntityNode target = canvas.Entities
                .Where(entity => entity.SourceKind == CanvasSourceKind.ObservedReality &&
                    !string.IsNullOrEmpty(entity.OriginalRecordId) && float.IsFinite(entity.X) &&
                    float.IsFinite(entity.Y) && float.IsFinite(entity.Z))
                .OrderByDescending(entity => entity.Salience).FirstOrDefault();
            if (target == null) return null;
            return new DreamApproach
            {
                EntityId = target.EntityId, SourceRecordId = target.OriginalRecordId,
                ObjectX = target.X, ObjectY = target.Y, ObjectZ = target.Z,
                ActorX = target.X - .75f, ActorZ = target.Z
            };
        }

        internal void Advance(float seconds)
        {
            if (Inspected) return;
            const float inspectionRange = .22f;
            float gap = Math.Max(0f, ObjectX - ActorX);
            ActorX += Math.Min(Math.Max(0f, gap - inspectionRange), seconds * 1.30f);
            Inspected = ObjectX - ActorX <= inspectionRange + .0001f;
        }

        internal Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "entity", EntityId }, { "source", SourceRecordId }, { "objectX", ObjectX }, { "objectY", ObjectY },
            { "objectZ", ObjectZ }, { "actorX", ActorX }, { "actorZ", ActorZ }, { "inspected", Inspected }
        };

        internal static DreamApproach FromData(Dictionary<string, object> data) => new DreamApproach
        {
            EntityId = MiniJson.AsString(data["entity"]), SourceRecordId = MiniJson.AsString(data["source"]),
            ObjectX = MiniJson.AsFloat(data["objectX"]), ObjectY = MiniJson.AsFloat(data["objectY"]),
            ObjectZ = MiniJson.AsFloat(data["objectZ"]), ActorX = MiniJson.AsFloat(data["actorX"]),
            ActorZ = MiniJson.AsFloat(data["actorZ"]), Inspected = Convert.ToBoolean(data["inspected"], CultureInfo.InvariantCulture)
        };
    }

    public sealed class DreamRenderQualityConfig
    {
        public int Width = 512;
        public int Height = 320;
        public float DurationSeconds = 4.0f;
        public int Fps = 12;
        public string QualityPreset = "balanced";

        public int ExpectedFrameCount => Math.Max(1, (int)Math.Round(DurationSeconds * Math.Clamp(Fps, 1, 60)));

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "width", Math.Clamp(Width, 64, 1920) },
            { "height", Math.Clamp(Height, 64, 1080) },
            { "durationSec", Math.Clamp(DurationSeconds, 0.5f, 30f) },
            { "fps", Math.Clamp(Fps, 1, 60) },
            { "quality", QualityPreset ?? "balanced" }
        };

        public static DreamRenderQualityConfig FromData(Dictionary<string, object> d)
        {
            if (d == null) return new DreamRenderQualityConfig();
            return new DreamRenderQualityConfig
            {
                Width = d.TryGetValue("width", out var w) ? MiniJson.AsInt(w) : 512,
                Height = d.TryGetValue("height", out var h) ? MiniJson.AsInt(h) : 320,
                DurationSeconds = d.TryGetValue("durationSec", out var ds) ? MiniJson.AsFloat(ds) : 4.0f,
                Fps = d.TryGetValue("fps", out var f) ? MiniJson.AsInt(f) : 12,
                QualityPreset = d.TryGetValue("quality", out var q) ? MiniJson.AsString(q) : "balanced"
            };
        }
    }

    public sealed class DreamSequenceFrame
    {
        public int FrameIndex;
        public long TimestampMs;
        public long AvailableAtMs;
        public string NarrativeSummary = "";
        public List<string> VisualEntities = new List<string>();
        public string SpatialLayout = "";
        public string AudioCue = "";
        public string MusicalMotif = "";
        public string TactileSensation = "";
        public string ProprioceptiveRehearsal = "";
        public float EmotionalValence;
        public float EmotionalArousal;
        public List<string> SourceMemoryIds = new List<string>();
        public bool IsFragmented;
        public DreamApproach Approach;
        public uint ImaginedVocalForm;
        public byte[] ImaginedAcousticTokens = Array.Empty<byte>();
        public SensoryFeatureCue? ImaginedSketch;

        public DreamSequenceFrame Clone()
        {
            var copy = (DreamSequenceFrame)MemberwiseClone();
            copy.VisualEntities = new List<string>(VisualEntities);
            copy.SourceMemoryIds = new List<string>(SourceMemoryIds);
            copy.Approach = Approach?.Clone();
            copy.ImaginedAcousticTokens = (byte[])ImaginedAcousticTokens.Clone();
            return copy;
        }

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "idx", FrameIndex },
            { "tsMs", TimestampMs },
            { "availMs", AvailableAtMs },
            { "sum", NarrativeSummary ?? "" },
            { "ents", VisualEntities.Select(e => (object)e).ToList() },
            { "layout", SpatialLayout ?? "" },
            { "aud", AudioCue ?? "" },
            { "mus", MusicalMotif ?? "" },
            { "tac", TactileSensation ?? "" },
            { "prop", ProprioceptiveRehearsal ?? "" },
            { "val", EmotionalValence },
            { "aro", EmotionalArousal },
            { "mems", SourceMemoryIds.Select(m => (object)m).ToList() },
            { "frag", IsFragmented },
            { "approach", Approach?.ToData() },
            { "imaginedVocalForm", ImaginedVocalForm.ToString(CultureInfo.InvariantCulture) },
            { "imaginedAcousticTokens", Convert.ToBase64String(ImaginedAcousticTokens) },
            { "imaginedSketch", ImaginedSketch.HasValue ? ExpressiveDevelopment.CueData(ImaginedSketch.Value) : null }
        };

        public static DreamSequenceFrame FromData(Dictionary<string, object> d)
        {
            var f = new DreamSequenceFrame
            {
                FrameIndex = d.TryGetValue("idx", out var idx) ? MiniJson.AsInt(idx) : 0,
                TimestampMs = d.TryGetValue("tsMs", out var ts) ? Convert.ToInt64(ts, CultureInfo.InvariantCulture) : 0L,
                AvailableAtMs = d.TryGetValue("availMs", out var av) ? Convert.ToInt64(av, CultureInfo.InvariantCulture) : 0L,
                NarrativeSummary = d.TryGetValue("sum", out var sm) ? MiniJson.AsString(sm) : "",
                SpatialLayout = d.TryGetValue("layout", out var ly) ? MiniJson.AsString(ly) : "",
                AudioCue = d.TryGetValue("aud", out var au) ? MiniJson.AsString(au) : "",
                MusicalMotif = d.TryGetValue("mus", out var mu) ? MiniJson.AsString(mu) : "",
                TactileSensation = d.TryGetValue("tac", out var tc) ? MiniJson.AsString(tc) : "",
                ProprioceptiveRehearsal = d.TryGetValue("prop", out var pr) ? MiniJson.AsString(pr) : "",
                EmotionalValence = d.TryGetValue("val", out var vl) ? MiniJson.AsFloat(vl) : 0f,
                EmotionalArousal = d.TryGetValue("aro", out var ar) ? MiniJson.AsFloat(ar) : 0f,
                IsFragmented = d.TryGetValue("frag", out var fg) && Convert.ToBoolean(fg, CultureInfo.InvariantCulture)
            };
            if (d.TryGetValue("ents", out var ents) && ents != null)
                foreach (var row in MiniJson.AsArray(ents)) f.VisualEntities.Add(MiniJson.AsString(row));
            if (d.TryGetValue("mems", out var mems) && mems != null)
                foreach (var row in MiniJson.AsArray(mems)) f.SourceMemoryIds.Add(MiniJson.AsString(row));
            if (d.TryGetValue("approach", out var approach) && approach != null)
                f.Approach = DreamApproach.FromData(MiniJson.AsObject(approach));
            if (d.TryGetValue("imaginedVocalForm", out var vocal))
                uint.TryParse(MiniJson.AsString(vocal), out f.ImaginedVocalForm);
            if (d.TryGetValue("imaginedAcousticTokens", out var sounds))
                f.ImaginedAcousticTokens = Convert.FromBase64String(MiniJson.AsString(sounds));
            if (d.TryGetValue("imaginedSketch", out var sketch) && sketch != null)
                f.ImaginedSketch = ExpressiveDevelopment.ReadCue(sketch);
            return f;
        }
    }

    public sealed class MultimodalDreamSequence
    {
        public string SequenceId = "";
        public string OwnerAgentId = "";
        public int Day;
        public bool IsFragmented;
        public float CognitiveFidelityScore;
        public string RenderedVisualFidelityNote = "";
        public DreamRenderQualityConfig RenderConfig = new DreamRenderQualityConfig();
        public List<DreamSequenceFrame> Frames = new List<DreamSequenceFrame>();

        public string BuildLtxComfyUiJobManifestJson(string promptPrefix = "Dream sequence")
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(promptPrefix).Append(": ");
            for (int i = 0; i < Math.Min(Frames.Count, 4); i++)
            {
                if (i > 0) sb.Append(" -> ");
                sb.Append(Frames[i].NarrativeSummary);
            }
            var manifest = new Dictionary<string, object>
            {
                { "sequenceId", SequenceId ?? "" },
                { "ownerAgentId", OwnerAgentId ?? "" },
                { "day", Day },
                { "fragmented", IsFragmented },
                { "cognitiveFidelityScore", CognitiveFidelityScore },
                { "prompt", sb.ToString() },
                { "renderConfig", RenderConfig.ToData() },
                { "frameCount", Frames.Count }
            };
            return MiniJson.Stringify(manifest);
        }

        public ComfyUiProbeResult ProbeRendererBackend(string baseUrl = "http://127.0.0.1:8188", int timeoutMs = 200)
            => DreamMediaVerifier.ProbeLocalComfyUiStatus(baseUrl, timeoutMs);
    }

    /// <summary>
    /// Persistent causal dream construction session. Never pre-builds or exposes future dream frames
    /// before their simulated availability horizon (NextFrameAvailableAtMs <= currentSimMs).
    /// </summary>
    public sealed class ProgressiveDreamSession
    {
        public string SequenceId = "";
        public string OwnerAgentId = "";
        public int Day;
        public long StartSimMs;
        public long FrameIntervalMs = 250;
        public long NextFrameAvailableAtMs;
        public int TargetFrameCount = 4;
        public bool IsFragmented;
        public bool IsComplete;
        public float CognitiveFidelityScore;
        public DreamRenderQualityConfig RenderConfig = new DreamRenderQualityConfig();
        public List<DreamSequenceFrame> ConstructedFrames = new List<DreamSequenceFrame>();

        public MultimodalDreamSequence ToMultimodalSequence() => new MultimodalDreamSequence
        {
            SequenceId = SequenceId ?? "",
            OwnerAgentId = OwnerAgentId ?? "",
            Day = Day,
            IsFragmented = IsFragmented,
            CognitiveFidelityScore = CognitiveFidelityScore,
            RenderedVisualFidelityNote = string.Format(
                CultureInfo.InvariantCulture,
                "External render target {0}x{1} @ {2}fps ({3:0.0}s, preset={4}); video playback requires live ComfyUI/LTX worker output.",
                RenderConfig.Width, RenderConfig.Height, RenderConfig.Fps, RenderConfig.DurationSeconds, RenderConfig.QualityPreset),
            RenderConfig = RenderConfig,
            Frames = new List<DreamSequenceFrame>(ConstructedFrames)
        };

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "seqId", SequenceId ?? "" },
            { "owner", OwnerAgentId ?? "" },
            { "day", Day },
            { "startMs", StartSimMs },
            { "intervalMs", FrameIntervalMs },
            { "nextAvailMs", NextFrameAvailableAtMs },
            { "targetFrames", TargetFrameCount },
            { "frag", IsFragmented },
            { "done", IsComplete },
            { "fidelity", CognitiveFidelityScore },
            { "cfg", (RenderConfig ?? new DreamRenderQualityConfig()).ToData() },
            { "frames", ConstructedFrames.Select(f => (object)f.ToData()).ToList() }
        };

        public static ProgressiveDreamSession FromData(Dictionary<string, object> d)
        {
            var s = new ProgressiveDreamSession
            {
                SequenceId = d.TryGetValue("seqId", out var id) ? MiniJson.AsString(id) : "",
                OwnerAgentId = d.TryGetValue("owner", out var ow) ? MiniJson.AsString(ow) : "",
                Day = d.TryGetValue("day", out var dy) ? MiniJson.AsInt(dy) : 1,
                StartSimMs = d.TryGetValue("startMs", out var st) ? Convert.ToInt64(st, CultureInfo.InvariantCulture) : 0L,
                FrameIntervalMs = d.TryGetValue("intervalMs", out var iv) ? Convert.ToInt64(iv, CultureInfo.InvariantCulture) : 250L,
                NextFrameAvailableAtMs = d.TryGetValue("nextAvailMs", out var nx) ? Convert.ToInt64(nx, CultureInfo.InvariantCulture) : 250L,
                TargetFrameCount = d.TryGetValue("targetFrames", out var tf) ? MiniJson.AsInt(tf) : 4,
                IsFragmented = d.TryGetValue("frag", out var fg) && Convert.ToBoolean(fg, CultureInfo.InvariantCulture),
                IsComplete = d.TryGetValue("done", out var dn) && Convert.ToBoolean(dn, CultureInfo.InvariantCulture),
                CognitiveFidelityScore = d.TryGetValue("fidelity", out var fi) ? MiniJson.AsFloat(fi) : 0f,
                RenderConfig = d.TryGetValue("cfg", out var cfgObj) && cfgObj != null ? DreamRenderQualityConfig.FromData(MiniJson.AsObject(cfgObj)) : new DreamRenderQualityConfig()
            };
            if (d.TryGetValue("frames", out var frms) && frms != null)
                foreach (var row in MiniJson.AsArray(frms)) s.ConstructedFrames.Add(DreamSequenceFrame.FromData(MiniJson.AsObject(row)));
            return s;
        }
    }

    /// <summary>
    /// Constructs multimodal temporal dream sequences directly from the SharedMentalCanvas,
    /// ExperienceBuffer, and ArtificialCorpusCallosum wetware reconstruction feedback.
    /// Maintains strict boundary between internal cognitive fidelity and external ComfyUI/LTX video rendering.
    /// </summary>
    public static class MultimodalDreamBuilder
    {
        public static ProgressiveDreamSession BeginProgressiveDreamSession(
            AgentPersistentState individual,
            int day,
            long startSimMs,
            bool allowFragmentation = false,
            DreamRenderQualityConfig renderConfig = null,
            long frameIntervalMs = 250L)
        {
            if (individual == null) throw new ArgumentNullException(nameof(individual));
            DreamRenderQualityConfig cfg = renderConfig ?? new DreamRenderQualityConfig();
            SharedMentalCanvas canvas = individual.EnsureMentalCanvas();
            ExperienceBuffer buffer = individual.EnsureExperienceQueue();

            float callosumComp = individual.Callosum != null ? individual.Callosum.LastWetwareCompleteness : 0f;
            bool fragmented = allowFragmentation || (individual.Callosum != null && callosumComp < 0.5f && callosumComp > 0f);
            int targetCount = fragmented
                ? Math.Min(3, Math.Max(2, buffer.PendingQueue.Count + canvas.Entities.Count))
                : Math.Max(3, Math.Min(6, Math.Max(buffer.PendingQueue.Count + buffer.ChronologicalTimeline.Count, canvas.Entities.Count)));

            long interval = Math.Max(50L, frameIntervalMs);
            var session = new ProgressiveDreamSession
            {
                SequenceId = FormattableString.Invariant($"mmdream:{individual.AgentId}:d{day}:{startSimMs}"),
                OwnerAgentId = individual.AgentId ?? "",
                Day = day,
                StartSimMs = startSimMs,
                FrameIntervalMs = interval,
                NextFrameAvailableAtMs = startSimMs + interval,
                TargetFrameCount = targetCount,
                IsFragmented = fragmented,
                IsComplete = false,
                CognitiveFidelityScore = ComputeCognitiveFidelity(canvas, buffer, callosumComp, fragmented),
                RenderConfig = cfg
            };
            individual.ActiveDreamSession = session;
            return session;
        }

        /// <summary>
        /// Advances at most ONE causally due dream frame when currentSimMs >= session.NextFrameAvailableAtMs.
        /// Keeps cognitive construction independent of optional ComfyUI/LTX video generation.
        /// </summary>
        public static bool AdvanceProgressiveDreamSession(
            AgentPersistentState individual,
            ProgressiveDreamSession session,
            long currentSimMs,
            bool archiveOnComplete = true)
        {
            if (individual == null || session == null || session.IsComplete)
                return false;
            if (currentSimMs < session.NextFrameAvailableAtMs)
                return false;

            SharedMentalCanvas canvas = individual.EnsureMentalCanvas();
            ExperienceBuffer buffer = individual.EnsureExperienceQueue();
            float callosumComp = individual.Callosum != null ? individual.Callosum.LastWetwareCompleteness : 0f;
            float[] wetDecoded = individual.Callosum != null ? individual.Callosum.ReadActiveWetwareToSiliconCopy() : Array.Empty<float>();

            var candidates = new List<ExperienceQueueItem>(buffer.PendingQueue);
            for (int i = buffer.ChronologicalTimeline.Count - 1; i >= 0 && candidates.Count < 4; i--)
            {
                var item = buffer.ChronologicalTimeline[i];
                if (!candidates.Any(c => c.ItemId == item.ItemId)) candidates.Add(item);
            }

            int f = session.ConstructedFrames.Count;
            DreamSequenceFrame frame = BuildSingleDreamFrame(individual, canvas, candidates, wetDecoded, session.SequenceId, f, currentSimMs, session.IsFragmented);
            frame.AvailableAtMs = session.NextFrameAvailableAtMs;
            if (f == 1 && individual.Sketch.ProposalTick >= 0)
            {
                frame.ImaginedSketch = individual.Sketch.Possibility;
                if (!frame.SourceMemoryIds.Contains(individual.Sketch.FirstSource))
                    frame.SourceMemoryIds.Add(individual.Sketch.FirstSource);
                if (!frame.SourceMemoryIds.Contains(individual.Sketch.SecondSource))
                    frame.SourceMemoryIds.Add(individual.Sketch.SecondSource);
                frame.ProprioceptiveRehearsal = "Rehearsed a remembered drawing possibility";
            }
            if (f == 0)
                frame.Approach = DreamApproach.Begin(canvas);
            else if (session.ConstructedFrames[f - 1].Approach is DreamApproach previous)
            {
                frame.Approach = previous.Clone();
                long availableDelta = frame.AvailableAtMs - session.ConstructedFrames[f - 1].AvailableAtMs;
                frame.Approach.Advance(Math.Max(0L, availableDelta) / 1000f);
            }
            if (frame.Approach is DreamApproach approach)
            {
                if (!frame.SourceMemoryIds.Contains(approach.SourceRecordId)) frame.SourceMemoryIds.Add(approach.SourceRecordId);
                if (!frame.VisualEntities.Contains(approach.EntityId)) frame.VisualEntities.Add(approach.EntityId);
                if (approach.Inspected && (f == 0 || session.ConstructedFrames[f - 1].Approach?.Inspected != true) &&
                    individual.Expression.SourceMemoryId == approach.SourceRecordId &&
                    individual.Expression.Plan(individual.Lexicon, 0f, out uint imagined, out byte[] sounds, out _) ==
                        ExpressionDisposition.Articulated)
                {
                    frame.ImaginedVocalForm = imagined;
                    frame.ImaginedAcousticTokens = (byte[])sounds.Clone();
                    frame.AudioCue = FormattableString.Invariant($"imagined-vocal-form:{imagined}");
                }
            }
            session.ConstructedFrames.Add(frame);
            session.NextFrameAvailableAtMs = currentSimMs + session.FrameIntervalMs;
            session.CognitiveFidelityScore = ComputeCognitiveFidelity(canvas, buffer, callosumComp, session.IsFragmented);

            if (session.ConstructedFrames.Count >= session.TargetFrameCount)
            {
                session.IsComplete = true;
                if (archiveOnComplete)
                {
                    var possibilities = session.ConstructedFrames.Select(fr => fr.NarrativeSummary).ToList();
                    var acFragments = session.ConstructedFrames.Select(fr => string.IsNullOrEmpty(fr.MusicalMotif) ? fr.AudioCue : fr.MusicalMotif).Distinct().ToList();
                    float sp = individual.Physiology != null ? individual.Physiology.Melatonin : 0.65f;
                    individual.EnsureDreams().RecordSleepDreamEpisode(
                        individual, session.Day, session.StartSimMs, currentSimMs, sp, possibilities, acFragments,
                        constructedFrames: session.ConstructedFrames);
                }
            }
            return true;
        }

        public static MultimodalDreamSequence ConstructDreamSequence(
            AgentPersistentState individual,
            int day,
            long simMs,
            bool allowFragmentation = false,
            DreamRenderQualityConfig renderConfig = null,
            bool recordIntoArchive = true,
            DreamContactReplay contactReplay = DreamContactReplay.Relevant)
        {
            if (individual == null) throw new ArgumentNullException(nameof(individual));
            DreamRenderQualityConfig cfg = renderConfig ?? new DreamRenderQualityConfig();
            SharedMentalCanvas canvas = individual.EnsureMentalCanvas();
            ExperienceBuffer buffer = individual.EnsureExperienceQueue();

            float callosumComp = individual.Callosum != null ? individual.Callosum.LastWetwareCompleteness : 0f;
            float[] wetDecoded = individual.Callosum != null ? individual.Callosum.ReadActiveWetwareToSiliconCopy() : Array.Empty<float>();
            bool fragmented = allowFragmentation || (individual.Callosum != null && callosumComp < 0.5f && callosumComp > 0f);

            var seq = new MultimodalDreamSequence
            {
                SequenceId = FormattableString.Invariant($"mmdream:{individual.AgentId}:d{day}:{simMs}"),
                OwnerAgentId = individual.AgentId ?? "",
                Day = day,
                IsFragmented = fragmented,
                CognitiveFidelityScore = ComputeCognitiveFidelity(canvas, buffer, callosumComp, fragmented),
                RenderedVisualFidelityNote = string.Format(
                    CultureInfo.InvariantCulture,
                    "External render target {0}x{1} @ {2}fps ({3:0.0}s, preset={4}); video playback requires live ComfyUI/LTX worker output (PNG tests do not imply video generation).",
                    cfg.Width, cfg.Height, cfg.Fps, cfg.DurationSeconds, cfg.QualityPreset),
                RenderConfig = cfg
            };

            var candidates = new List<ExperienceQueueItem>(buffer.PendingQueue);
            for (int i = buffer.ChronologicalTimeline.Count - 1; i >= 0 && candidates.Count < 4; i--)
            {
                var item = buffer.ChronologicalTimeline[i];
                if (!candidates.Any(c => c.ItemId == item.ItemId)) candidates.Add(item);
            }

            int frameTotal = fragmented ? Math.Min(3, Math.Max(2, candidates.Count)) : Math.Max(3, Math.Min(6, Math.Max(candidates.Count, canvas.Entities.Count)));
            for (int f = 0; f < frameTotal; f++)
            {
                DreamSequenceFrame frame = BuildSingleDreamFrame(individual, canvas, candidates, wetDecoded, seq.SequenceId,
                    f, simMs + f * 250L, fragmented, contactReplay);
                frame.AvailableAtMs = frame.TimestampMs;
                seq.Frames.Add(frame);
            }

            if (recordIntoArchive)
            {
                var possibilities = seq.Frames.Select(fr => fr.NarrativeSummary).ToList();
                var acFragments = seq.Frames.Select(fr => string.IsNullOrEmpty(fr.MusicalMotif) ? fr.AudioCue : fr.MusicalMotif).Distinct().ToList();
                float sp = individual.Physiology != null ? individual.Physiology.Melatonin : 0.65f;
                individual.EnsureDreams().RecordSleepDreamEpisode(
                    individual, day, simMs, simMs + frameTotal * 250L, sp, possibilities, acFragments,
                    constructedFrames: seq.Frames);
            }

            return seq;
        }

        static DreamSequenceFrame BuildSingleDreamFrame(
            AgentPersistentState individual,
            SharedMentalCanvas canvas,
            List<ExperienceQueueItem> candidates,
            float[] wetDecoded,
            string seqId,
            int f,
            long frameMs,
            bool fragmented, DreamContactReplay contactReplay = DreamContactReplay.Relevant)
        {
            float baseValence = individual.Emotions != null ? individual.Emotions.Valence : 0f;
            float baseArousal = individual.Emotions != null ? individual.Emotions.Arousal : 0.35f;
            var exp = candidates.Count > 0 ? candidates[f % candidates.Count] : null;
            var ent = canvas.Entities.Count > 0 ? canvas.Entities[f % canvas.Entities.Count] : null;
            var priorFrame = canvas.Frames.Count > 0 ? canvas.Frames[f % canvas.Frames.Count] : null;

            string audio = priorFrame != null && !string.IsNullOrEmpty(priorFrame.AudioCue) ? priorFrame.AudioCue : (f % 2 == 0 ? "ambient-footsteps" : "soft-voice");
            string music = priorFrame != null && !string.IsNullOrEmpty(priorFrame.MusicalCue) ? priorFrame.MusicalCue : (individual.LinguisticAtlas != null && individual.LinguisticAtlas.Nodes.Count > 0 ? "rehearsed-motif" : "");
            string tactile = exp != null ? $"touch:{exp.Kind}" : "ground-contact";
            string prop = $"rehearsal:gait_d{f}";

            string summary = fragmented && f % 2 == 1
                ? $"Fragmented dream splice ({ent?.Label ?? "trace"} / {(exp != null ? exp.Summary : "unresolved")})"
                : $"Dream sequence {f + 1}: {(ent != null ? ent.Label : "scene")} integrating {(exp != null ? exp.Summary : "recent experience")}";

            float wetMod = wetDecoded.Length > 0 ? wetDecoded[f % wetDecoded.Length] : 0f;
            var frame = new DreamSequenceFrame
            {
                FrameIndex = f,
                TimestampMs = frameMs,
                AvailableAtMs = frameMs,
                NarrativeSummary = summary,
                VisualEntities = ent != null ? new List<string> { ent.EntityId } : new List<string>(),
                SpatialLayout = ent != null ? FormattableString.Invariant($"({ent.X:F1},{ent.Y:F1},{ent.Z:F1})") : "(0,0,0)",
                AudioCue = audio,
                MusicalMotif = music,
                TactileSensation = tactile,
                ProprioceptiveRehearsal = prop,
                EmotionalValence = Math.Clamp(baseValence + wetMod * 0.25f, -1f, 1f),
                EmotionalArousal = Math.Clamp(baseArousal + (fragmented ? 0.2f : 0f), 0f, 1f),
                SourceMemoryIds = exp != null && !string.IsNullOrEmpty(exp.OriginalRecordId) ? new List<string> { exp.OriginalRecordId } : new List<string>(),
                IsFragmented = fragmented
            };
            SensoryCanvasPayload bodilyReplay = null;
            if (contactReplay != DreamContactReplay.Disabled && individual.SomaticFeedbackEnabled && individual.Somatic != null &&
                (individual.LibraryMasks & LibraryAblationMask.MaskLibraryThree) == 0 &&
                TryReadContact(individual, ent, out var contact, out int site))
            {
                var touch = ent;
                if (contactReplay == DreamContactReplay.Shuffled)
                {
                    var alternatives = canvas.Entities.Where(node => node.OriginalRecordId != contact.Id &&
                        TryReadContact(individual, node, out _, out _)).ToArray();
                    touch = alternatives.Length > 0 ? alternatives[f % alternatives.Length] : null;
                }
                float force = touch != null ? Math.Clamp(touch.Sensory.TactileForces[0] * .25f, 0f, 1.2f) : 0f;
                if (touch != null && touch != ent) TryReadContact(individual, touch, out contact, out site);
                if (force > 0f && individual.Somatic.Record(site, SomaticChannel.NormalForce, frameMs,
                    force, 0f, .20f, .35f, SomaticSource.Dream))
                {
                    bodilyReplay = touch.Sensory.Clone();
                    bodilyReplay.TactileForces[0] = force;
                    frame.TactileSensation = FormattableString.Invariant($"{SomaticSite.Describe(site)} · reconstructed contact {force:F2} N");
                    if (!frame.SourceMemoryIds.Contains(contact.Id)) frame.SourceMemoryIds.Add(contact.Id);
                }
            }

            canvas.ProjectInternalExperience(
                CanvasSourceKind.Dream,
                $"dream_f{f}",
                ent != null ? ent.Label : $"Dream_{f}",
                summary,
                ent != null ? ent.X : 0f,
                ent != null ? ent.Y : 0.6f,
                ent != null ? ent.Z : 0f,
                salience: 0.72f,
                uncertainty: fragmented ? 0.75f : 0.40f,
                valence: frame.EmotionalValence,
                simMs: frameMs,
                originalRecordId: seqId,
                provenanceNote: fragmented ? "multimodal-fragmented-dream" : "multimodal-coherent-dream",
                audioCue: audio,
                musicalCue: music,
                tactileCue: frame.TactileSensation,
                proprioceptiveCue: prop,
                sensory: bodilyReplay);

            return frame;
        }

        static bool TryReadContact(AgentPersistentState individual, CanvasEntityNode entity, out BeliefRecord contact, out int site)
        {
            site = 0;
            contact = entity?.Sensory != null && entity.SourceKind != CanvasSourceKind.Dream
                ? individual.Library.GetOrNull(entity.OriginalRecordId) : null;
            return contact != null && contact.Source == "native-palm-contact" && int.TryParse(contact.ContextTag, out site);
        }

        static float ComputeCognitiveFidelity(SharedMentalCanvas canvas, ExperienceBuffer buffer, float callosumComp, bool fragmented)
        {
            float cEntities = Math.Min(1f, canvas.Entities.Count / 6f) * 0.30f;
            float bMem = Math.Min(1f, buffer.ChronologicalTimeline.Count / 4f) * 0.25f;
            float callosum = callosumComp * 0.45f;
            float penalty = fragmented ? 0.18f : 0f;
            return Math.Clamp(cEntities + bMem + callosum - penalty, 0.05f, 1f);
        }
    }
}
