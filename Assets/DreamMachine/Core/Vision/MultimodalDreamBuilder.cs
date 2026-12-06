using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DreamMachine.Development;
using DreamMachine.Mind;
using DreamMachine.Util;
using DreamMachine.Wetware;

namespace DreamMachine.Vision
{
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
    }

    public sealed class DreamSequenceFrame
    {
        public int FrameIndex;
        public long TimestampMs;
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
    /// Constructs multimodal temporal dream sequences directly from the SharedMentalCanvas,
    /// ExperienceBuffer, and ArtificialCorpusCallosum wetware reconstruction feedback.
    /// Maintains strict boundary between internal cognitive fidelity and external ComfyUI/LTX video rendering.
    /// </summary>
    public static class MultimodalDreamBuilder
    {
        public static MultimodalDreamSequence ConstructDreamSequence(
            AgentPersistentState individual,
            int day,
            long simMs,
            bool allowFragmentation = false,
            DreamRenderQualityConfig renderConfig = null,
            bool recordIntoArchive = true)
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

            // Combine active SharedMentalCanvas entities + ExperienceBuffer candidates across multi-frame sequence.
            var candidates = new List<ExperienceQueueItem>(buffer.PendingQueue);
            for (int i = buffer.ChronologicalTimeline.Count - 1; i >= 0 && candidates.Count < 4; i--)
            {
                var item = buffer.ChronologicalTimeline[i];
                if (!candidates.Any(c => c.ItemId == item.ItemId)) candidates.Add(item);
            }

            int frameTotal = fragmented ? Math.Min(3, Math.Max(2, candidates.Count)) : Math.Max(3, Math.Min(6, Math.Max(candidates.Count, canvas.Entities.Count)));
            float baseValence = individual.Emotions != null ? individual.Emotions.Valence : 0f;
            float baseArousal = individual.Emotions != null ? individual.Emotions.Arousal : 0.35f;

            for (int f = 0; f < frameTotal; f++)
            {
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
                    TimestampMs = simMs + f * 250L,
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
                seq.Frames.Add(frame);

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
                    simMs: frame.TimestampMs,
                    originalRecordId: seq.SequenceId,
                    provenanceNote: fragmented ? "multimodal-fragmented-dream" : "multimodal-coherent-dream",
                    audioCue: audio,
                    musicalCue: music,
                    tactileCue: tactile,
                    proprioceptiveCue: prop);
            }

            if (recordIntoArchive)
            {
                var possibilities = seq.Frames.Select(fr => fr.NarrativeSummary).ToList();
                var acFragments = seq.Frames.Select(fr => string.IsNullOrEmpty(fr.MusicalMotif) ? fr.AudioCue : fr.MusicalMotif).Distinct().ToList();
                float sp = individual.Physiology != null ? individual.Physiology.Melatonin : 0.65f;
                individual.EnsureDreams().RecordSleepDreamEpisode(
                    individual, day, simMs, simMs + frameTotal * 250L, sp, possibilities, acFragments, queueExternalRender: false);
            }

            return seq;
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
