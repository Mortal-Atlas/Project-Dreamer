using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DreamMachine.Development;
using DreamMachine.Libraries;
using DreamMachine.Mind;

namespace DreamMachine.Universe
{
    public sealed class HistoryRecontextualizationSpec
    {
        public string TargetAgentId = "";
        public string TargetDisplayName = "";
        public double TargetAgeYears = 18.0;
        public string SourceLocationToken = "home";
        public string TargetLocationToken = "university-workshop";
        public List<string> Relationships = new List<string>();
        public List<string> Mentors = new List<string>();
        public List<string> EducationTopics = new List<string>();
        public List<string> CultureTags = new List<string>();
        public List<string> KeyIdeals = new List<string>();
        public List<string> Interests = new List<string>();
    }

    public sealed class ComposedEpisodeProvenance
    {
        public string ComposedEpisodeId = "";
        public string SourceAgentId = "";
        public string SourceEpisodeId = "";
        public double OriginalAgeYears;
        public string RecontextualizedEvent = "";
        public string RecontextualizedLocation = "";
        public List<string> Prerequisites = new List<string>();
    }

    public sealed class ComposedHistoryReport
    {
        public string TargetAgentId = "";
        public double ComposedAgeYears;
        public bool ChronologyVerified;
        public bool PreArrivalCompetenciesVerified;
        public int PreExistingLivedRecords;
        public int PostComposeLivedRecords;
        public List<ComposedEpisodeProvenance> Provenances = new List<ComposedEpisodeProvenance>();
        public List<string> TransferredArtifactIds = new List<string>();
        public List<string> RejectedArtifactNotes = new List<string>();
    }

    /// <summary>
    /// Frankenstein-style Life History Composer assembling validated developmental competencies
    /// and recontextualized chronological episodes from prior iterations without repeating infancy.
    /// Keeps ComposedHistory distinct on SharedMentalCanvas and ExperienceOrigin.Reconstructed in Library III,
    /// never overwriting or falsifying existing ExperienceOrigin.Lived records.
    /// </summary>
    public static class LifeHistoryComposer
    {
        public static ComposedHistoryReport ComposeAndApply(
            AgentPersistentState target,
            DevelopmentalFoundation sourceFoundation,
            DevelopmentalArtifactRegistry registry,
            HistoryRecontextualizationSpec spec,
            LegacyArchive optionalLegacy = null,
            int currentTick = 0)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (sourceFoundation == null) throw new ArgumentNullException(nameof(sourceFoundation));
            if (spec == null) throw new ArgumentNullException(nameof(spec));

            int initialLivedCount = target.Library.All().Count(r => r.Origin == ExperienceOrigin.Lived);
            var report = new ComposedHistoryReport
            {
                TargetAgentId = target.AgentId ?? spec.TargetAgentId,
                ComposedAgeYears = Math.Max(3.0, spec.TargetAgeYears),
                ChronologyVerified = true,
                PreExistingLivedRecords = initialLivedCount
            };

            // 1. Validate chronological order and causal prerequisite chains from sourceFoundation.
            var ordered = sourceFoundation.Episodes.OrderBy(e => e.AgeYears).ToList();
            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            var episodeTimeById = new Dictionary<string, double>(StringComparer.Ordinal);
            for (int i = 0; i < ordered.Count; i++)
            {
                FoundationEpisode ep = ordered[i];
                if (ep.AgeYears > report.ComposedAgeYears)
                    throw new InvalidOperationException($"Source episode '{ep.Id}' occurs after composed target age {report.ComposedAgeYears:0.0}y.");
                for (int r = 0; r < ep.Requires.Count; r++)
                {
                    string req = ep.Requires[r];
                    if (!seenIds.Contains(req) || episodeTimeById[req] >= ep.AgeYears)
                        throw new InvalidOperationException($"Causal prerequisite '{req}' violated for episode '{ep.Id}'.");
                }
                seenIds.Add(ep.Id);
                episodeTimeById[ep.Id] = ep.AgeYears;
            }

            // Advance physiological age & day to mature arrival age without clearing prior Lived state.
            float targetDays = (float)(report.ComposedAgeYears * 365.0);
            if (target.Physiology != null && target.Physiology.AgeDays < targetDays)
                target.Physiology.AgeDays = targetDays;
            if (target.Day < (int)Math.Round(targetDays))
                target.Day = (int)Math.Round(targetDays);

            SharedMentalCanvas canvas = target.EnsureMentalCanvas();
            ExperienceBuffer buffer = target.EnsureExperienceQueue();

            // 2. Recontextualize episodes -> SharedMentalCanvas (ComposedHistory) + Library III (Reconstructed) + ExperienceBuffer.
            string mentorHint = spec.Mentors.Count > 0 ? string.Join(", ", spec.Mentors) : "mentor";
            string relHint = spec.Relationships.Count > 0 ? string.Join(", ", spec.Relationships) : "peer";
            for (int i = 0; i < ordered.Count; i++)
            {
                FoundationEpisode ep = ordered[i];
                string reEvent = string.IsNullOrEmpty(spec.SourceLocationToken)
                    ? ep.Event
                    : ep.Event.Replace(spec.SourceLocationToken, spec.TargetLocationToken);
                reEvent = $"{reEvent} [ctx: location={spec.TargetLocationToken}; mentor={mentorHint}; peers={relHint}]";

                string compEpId = $"comp:{sourceFoundation.CharacterId}:{ep.Id}";
                long histMs = (long)(ep.AgeYears * 1000.0);

                target.Library.AppendExperience(
                    compEpId,
                    reEvent,
                    FormattableString.Invariant($"recontextualized from {sourceFoundation.CharacterId}/{ep.Id} @ age {ep.AgeYears:0.0}y; origin=ComposedHistory"),
                    0.78f,
                    currentTick,
                    "life-history-composer",
                    ExperienceOrigin.Reconstructed,
                    "composed-history|" + string.Join(",", spec.CultureTags));

                canvas.ProjectInternalExperience(
                    CanvasSourceKind.ComposedHistory,
                    compEpId,
                    $"Composed Memory: {ep.Id}",
                    $"I recall at age {ep.AgeYears:0.0}y in {spec.TargetLocationToken}: {reEvent} -> {ep.Outcome}",
                    x: 0.5f * i,
                    y: 0.9f,
                    z: 0.25f * i,
                    salience: 0.75f,
                    uncertainty: 0.22f,
                    valence: 0.35f,
                    simMs: histMs,
                    originalRecordId: compEpId,
                    provenanceNote: $"Composed from {sourceFoundation.CharacterId}/{ep.Id}");

                buffer.Enqueue(
                    timestampMs: histMs,
                    kind: ExperienceItemKind.RelevantMemory,
                    sourceKind: CanvasSourceKind.ComposedHistory,
                    summary: reEvent,
                    originalRecordId: compEpId,
                    relevance: 0.72f,
                    novelty: 0.25f,
                    goalAlignment: 0.70f,
                    uncertainty: 0.22f,
                    physiologicalUrgency: 0.1f,
                    predictionError: 0f,
                    topicTags: new[] { spec.TargetLocationToken }.Concat(spec.Interests).Concat(spec.KeyIdeals).ToArray());

                report.Provenances.Add(new ComposedEpisodeProvenance
                {
                    ComposedEpisodeId = compEpId,
                    SourceAgentId = sourceFoundation.CharacterId,
                    SourceEpisodeId = ep.Id,
                    OriginalAgeYears = ep.AgeYears,
                    RecontextualizedEvent = reEvent,
                    RecontextualizedLocation = spec.TargetLocationToken,
                    Prerequisites = new List<string>(ep.Requires)
                });
            }

            // 3. Inject education, ideals & interests into Library I & III (attributed cleanly).
            for (int t = 0; t < spec.EducationTopics.Count; t++)
            {
                string topic = spec.EducationTopics[t];
                target.EnsureHumanExpression().RegisterExpression(new Libraries.ExpressionKnowledgeItem
                {
                    Id = $"expr:composed:{t}:{topic}",
                    Topic = topic,
                    ClaimKind = Libraries.MediaClaim.EstablishedKnowledge,
                    Attribution = "composed-education:" + mentorHint,
                    Provenance = Libraries.ExpressionProvenance.EducationalShelfText,
                    PriorProbability = 0.72f,
                    Statement = $"Formal foundation in {topic}.",
                    Confidence = 0.70f,
                    LearnerVerified = false
                });
            }
            for (int k = 0; k < spec.KeyIdeals.Count; k++)
            {
                string ideal = spec.KeyIdeals[k];
                target.Library.AppendExperience(
                    $"ideal:composed:{k}",
                    $"Valued principle: {ideal}",
                    "composed-ideals",
                    0.75f,
                    currentTick,
                    "life-history-composer",
                    ExperienceOrigin.Reconstructed,
                    "ideal|" + ideal);
            }

            // 4. Optional legacy archive tags remain Inherited external context (<= MaxTinyFragments).
            if (optionalLegacy != null && optionalLegacy.Records.Count > 0)
            {
                var entry = optionalLegacy.Records.Values.First();
                target.Library.AppendExperience(
                    $"legacy:composed:{entry.AgentId}",
                    $"Legacy cultural lineage from {entry.AgentId}",
                    $"legacy-source={entry.AgentId}",
                    0.50f,
                    currentTick,
                    "legacy-archive",
                    ExperienceOrigin.Inherited,
                    "legacy");
            }

            // 5. Transfer ONLY validated operational developmental artifacts (never incomplete/failed/memory-only).
            if (registry != null)
            {
                foreach (var art in registry.Artifacts.Values.OrderBy(a => a.ArtifactId, StringComparer.Ordinal))
                {
                    if (art.TryApplyToIndividual(target, currentTick, out string reason))
                        report.TransferredArtifactIds.Add(art.ArtifactId);
                    else
                        report.RejectedArtifactNotes.Add($"{art.ArtifactId}: {reason}");
                }
            }

            report.PostComposeLivedRecords = target.Library.All().Count(r => r.Origin == ExperienceOrigin.Lived);
            report.PreArrivalCompetenciesVerified =
                target.Walker != null &&
                target.Walker.BestDistance >= 0.25f &&
                canvas.QueryBySourceKind(CanvasSourceKind.ComposedHistory).Count > 0;
            return report;
        }
    }
}
