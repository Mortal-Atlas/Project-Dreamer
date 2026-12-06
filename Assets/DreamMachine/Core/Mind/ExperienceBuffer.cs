using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DreamMachine.Util;

namespace DreamMachine.Mind
{
    public enum ExperienceItemKind : byte
    {
        SensoryObservation = 0,
        UnprocessedExperience = 1,
        RelevantMemory = 2,
        UnresolvedQuestion = 3,
        PredictionError = 4,
        PendingAssociation = 5,
        PartialCallosumTransmission = 6,
        DreamTask = 7,
        ConsolidationTask = 8
    }

    public sealed class ExperienceQueueItem
    {
        public string ItemId = "";
        public long TimestampMs;
        public long LastTouchedMs;
        public ExperienceItemKind Kind = ExperienceItemKind.SensoryObservation;
        public CanvasSourceKind SourceKind = CanvasSourceKind.ObservedReality;
        public string Summary = "";
        public string OriginalRecordId = "";
        public List<string> TopicTags = new List<string>();
        public float Relevance;
        public float Novelty;
        public float GoalAlignment;
        public float Uncertainty;
        public float PhysiologicalUrgency;
        public float PredictionErrorMagnitude;
        public float ProcessingProgress;
        public int ReactivationCount;
        public float PriorityScore;

        public bool IsComplete => ProcessingProgress >= 1.0f - 1e-4f;

        public ExperienceQueueItem Clone()
        {
            return new ExperienceQueueItem
            {
                ItemId = ItemId ?? "",
                TimestampMs = TimestampMs,
                LastTouchedMs = LastTouchedMs,
                Kind = Kind,
                SourceKind = SourceKind,
                Summary = Summary ?? "",
                OriginalRecordId = OriginalRecordId ?? "",
                TopicTags = new List<string>(TopicTags),
                Relevance = Relevance,
                Novelty = Novelty,
                GoalAlignment = GoalAlignment,
                Uncertainty = Uncertainty,
                PhysiologicalUrgency = PhysiologicalUrgency,
                PredictionErrorMagnitude = PredictionErrorMagnitude,
                ProcessingProgress = ProcessingProgress,
                ReactivationCount = ReactivationCount,
                PriorityScore = PriorityScore
            };
        }

        public Dictionary<string, object> ToData()
        {
            return new Dictionary<string, object>
            {
                { "id", ItemId ?? "" },
                { "tsMs", TimestampMs },
                { "touchMs", LastTouchedMs },
                { "kind", (int)Kind },
                { "src", (int)SourceKind },
                { "sum", Summary ?? "" },
                { "origId", OriginalRecordId ?? "" },
                { "tags", TopicTags.Select(t => (object)t).ToList() },
                { "rel", Relevance },
                { "nov", Novelty },
                { "goal", GoalAlignment },
                { "unc", Uncertainty },
                { "phys", PhysiologicalUrgency },
                { "perr", PredictionErrorMagnitude },
                { "prog", ProcessingProgress },
                { "react", ReactivationCount },
                { "prio", PriorityScore }
            };
        }

        public static ExperienceQueueItem FromData(Dictionary<string, object> d)
        {
            var item = new ExperienceQueueItem
            {
                ItemId = d.TryGetValue("id", out var id) ? MiniJson.AsString(id) : "",
                TimestampMs = d.TryGetValue("tsMs", out var ts) ? Convert.ToInt64(ts, CultureInfo.InvariantCulture) : 0L,
                LastTouchedMs = d.TryGetValue("touchMs", out var tc) ? Convert.ToInt64(tc, CultureInfo.InvariantCulture) : 0L,
                Kind = d.TryGetValue("kind", out var k) ? (ExperienceItemKind)MiniJson.AsInt(k) : ExperienceItemKind.SensoryObservation,
                SourceKind = d.TryGetValue("src", out var sr) ? (CanvasSourceKind)MiniJson.AsInt(sr) : CanvasSourceKind.ObservedReality,
                Summary = d.TryGetValue("sum", out var sm) ? MiniJson.AsString(sm) : "",
                OriginalRecordId = d.TryGetValue("origId", out var oid) ? MiniJson.AsString(oid) : "",
                Relevance = d.TryGetValue("rel", out var rl) ? MiniJson.AsFloat(rl) : 0f,
                Novelty = d.TryGetValue("nov", out var nv) ? MiniJson.AsFloat(nv) : 0f,
                GoalAlignment = d.TryGetValue("goal", out var gl) ? MiniJson.AsFloat(gl) : 0f,
                Uncertainty = d.TryGetValue("unc", out var un) ? MiniJson.AsFloat(un) : 0f,
                PhysiologicalUrgency = d.TryGetValue("phys", out var ph) ? MiniJson.AsFloat(ph) : 0f,
                PredictionErrorMagnitude = d.TryGetValue("perr", out var pe) ? MiniJson.AsFloat(pe) : 0f,
                ProcessingProgress = d.TryGetValue("prog", out var pg) ? MiniJson.AsFloat(pg) : 0f,
                ReactivationCount = d.TryGetValue("react", out var rc) ? MiniJson.AsInt(rc) : 0,
                PriorityScore = d.TryGetValue("prio", out var pr) ? MiniJson.AsFloat(pr) : 0f
            };
            if (d.TryGetValue("tags", out var tg) && tg != null)
                foreach (var r in MiniJson.AsArray(tg)) item.TopicTags.Add(MiniJson.AsString(r));
            return item;
        }
    }

    public sealed class ExperienceBufferReadOnlySnapshot
    {
        public int TimelineCount;
        public int PendingCount;
        public int TotalCompleted;
        public int TotalReactivated;
        public List<ExperienceQueueItem> ChronologicalTimeline = new List<ExperienceQueueItem>();
        public List<ExperienceQueueItem> RankedPendingQueue = new List<ExperienceQueueItem>();
    }

    /// <summary>
    /// Persistent per-individual experience buffer maintaining BOTH an immutable chronological life timeline
    /// and a dynamically priority-ranked processing queue supporting partial progress and reactivation of older memories.
    /// </summary>
    public sealed class ExperienceBuffer
    {
        public const int MaxTimelineItems = 256;
        public const int MaxPendingItems = 48;

        readonly List<ExperienceQueueItem> _timeline = new List<ExperienceQueueItem>();
        readonly List<ExperienceQueueItem> _pending = new List<ExperienceQueueItem>();
        int _nextId = 1;
        public int TotalCompleted { get; private set; }
        public int TotalReactivated { get; private set; }

        public IReadOnlyList<ExperienceQueueItem> ChronologicalTimeline => _timeline;
        public IReadOnlyList<ExperienceQueueItem> PendingQueue => _pending;

        public ExperienceQueueItem Enqueue(
            long timestampMs,
            ExperienceItemKind kind,
            CanvasSourceKind sourceKind,
            string summary,
            string originalRecordId,
            float relevance,
            float novelty,
            float goalAlignment,
            float uncertainty,
            float physiologicalUrgency,
            float predictionError = 0f,
            params string[] topicTags)
        {
            string id = $"exp:{_nextId++}:{timestampMs}";
            var item = new ExperienceQueueItem
            {
                ItemId = id,
                TimestampMs = timestampMs,
                LastTouchedMs = timestampMs,
                Kind = kind,
                SourceKind = sourceKind,
                Summary = summary ?? "",
                OriginalRecordId = originalRecordId ?? "",
                Relevance = Math.Clamp(relevance, 0f, 1f),
                Novelty = Math.Clamp(novelty, 0f, 1f),
                GoalAlignment = Math.Clamp(goalAlignment, 0f, 1f),
                Uncertainty = Math.Clamp(uncertainty, 0f, 1f),
                PhysiologicalUrgency = Math.Clamp(physiologicalUrgency, 0f, 1f),
                PredictionErrorMagnitude = Math.Clamp(predictionError, 0f, 1f),
                ProcessingProgress = 0f
            };
            if (topicTags != null)
            {
                for (int i = 0; i < topicTags.Length; i++)
                {
                    if (!string.IsNullOrWhiteSpace(topicTags[i]))
                        item.TopicTags.Add(topicTags[i].Trim());
                }
            }
            item.PriorityScore = ComputePriority(item, "", 0f, 0f);

            if (_timeline.Count >= MaxTimelineItems) _timeline.RemoveAt(0);
            _timeline.Add(item);

            AddOrUpdatePending(item);
            SortPending();
            return item;
        }

        public void RecomputePriorities(string activeGoalTag = "", float currentHunger = 0f, float currentFatigue = 0f)
        {
            for (int i = 0; i < _pending.Count; i++)
                _pending[i].PriorityScore = ComputePriority(_pending[i], activeGoalTag, currentHunger, currentFatigue);
            SortPending();
        }

        public bool ProcessNext(float workUnits, long currentSimMs, out ExperienceQueueItem processed)
        {
            processed = null;
            if (_pending.Count == 0 || workUnits <= 0f) return false;

            ExperienceQueueItem head = _pending[0];
            head.ProcessingProgress = Math.Clamp(head.ProcessingProgress + workUnits, 0f, 1f);
            head.LastTouchedMs = Math.Max(head.LastTouchedMs, currentSimMs);
            processed = head;

            if (head.IsComplete)
            {
                _pending.RemoveAt(0);
                TotalCompleted++;
            }
            else
            {
                head.PriorityScore = ComputePriority(head, "", 0f, 0f);
                SortPending();
            }
            return true;
        }

        /// <summary>
        /// Searches chronological timeline for relevant historical records and brings them back into
        /// active pending processing while keeping original TimestampMs strictly untouched.
        /// </summary>
        public int ReactivateRelevantMemories(string queryToken, long currentSimMs, int maxItems = 2)
        {
            if (string.IsNullOrWhiteSpace(queryToken) || maxItems <= 0) return 0;
            int reactivated = 0;

            for (int i = _timeline.Count - 1; i >= 0 && reactivated < maxItems; i--)
            {
                ExperienceQueueItem hist = _timeline[i];
                if (!MatchesToken(hist, queryToken)) continue;
                if (_pending.Any(p => p.ItemId == hist.ItemId)) continue;

                hist.ReactivationCount++;
                hist.LastTouchedMs = currentSimMs;
                hist.Relevance = Math.Clamp(Math.Max(hist.Relevance, 0.78f), 0f, 1f);
                hist.ProcessingProgress = 0.25f;
                hist.Kind = ExperienceItemKind.RelevantMemory;
                hist.PriorityScore = ComputePriority(hist, queryToken, 0f, 0f) + 0.15f;
                AddOrUpdatePending(hist);
                TotalReactivated++;
                reactivated++;
            }
            if (reactivated > 0) SortPending();
            return reactivated;
        }

        static bool MatchesToken(ExperienceQueueItem item, string token)
        {
            if (!string.IsNullOrEmpty(item.Summary) && item.Summary.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (!string.IsNullOrEmpty(item.OriginalRecordId) && item.OriginalRecordId.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            for (int i = 0; i < item.TopicTags.Count; i++)
            {
                if (item.TopicTags[i].IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        void AddOrUpdatePending(ExperienceQueueItem item)
        {
            for (int i = 0; i < _pending.Count; i++)
            {
                if (_pending[i].ItemId == item.ItemId)
                {
                    _pending[i] = item;
                    return;
                }
            }
            if (_pending.Count >= MaxPendingItems)
            {
                SortPending();
                _pending.RemoveAt(_pending.Count - 1);
            }
            _pending.Add(item);
        }

        void SortPending()
        {
            _pending.Sort((a, b) =>
            {
                int p = b.PriorityScore.CompareTo(a.PriorityScore);
                if (p != 0) return p;
                int t = a.TimestampMs.CompareTo(b.TimestampMs);
                if (t != 0) return t;
                return string.CompareOrdinal(a.ItemId, b.ItemId);
            });
        }

        static float ComputePriority(ExperienceQueueItem item, string goalTag, float hunger, float fatigue)
        {
            float goalBoost = !string.IsNullOrEmpty(goalTag) && MatchesToken(item, goalTag) ? 0.22f : 0f;
            float physScale = Math.Clamp(1f + hunger * 0.4f + fatigue * 0.3f, 1f, 1.7f);
            float partialContinuity = item.ProcessingProgress > 0f && !item.IsComplete ? 0.08f : 0f;
            return item.Relevance * 0.28f
                 + item.Novelty * 0.16f
                 + item.GoalAlignment * 0.20f
                 + item.Uncertainty * 0.18f
                 + item.PredictionErrorMagnitude * 0.14f
                 + item.PhysiologicalUrgency * 0.22f * physScale
                 + goalBoost
                 + partialContinuity;
        }

        public ExperienceBufferReadOnlySnapshot CaptureReadOnlySnapshot()
        {
            return new ExperienceBufferReadOnlySnapshot
            {
                TimelineCount = _timeline.Count,
                PendingCount = _pending.Count,
                TotalCompleted = TotalCompleted,
                TotalReactivated = TotalReactivated,
                ChronologicalTimeline = _timeline.Select(x => x.Clone()).ToList(),
                RankedPendingQueue = _pending.Select(x => x.Clone()).ToList()
            };
        }

        public Dictionary<string, object> ToData()
        {
            return new Dictionary<string, object>
            {
                { "nextId", _nextId },
                { "completed", TotalCompleted },
                { "reactivated", TotalReactivated },
                { "timeline", _timeline.Select(x => (object)x.ToData()).ToList() },
                { "pendingIds", _pending.Select(x => (object)x.ItemId).ToList() },
                { "pendingExtras", _pending.Select(x => (object)x.ToData()).ToList() }
            };
        }

        public static ExperienceBuffer FromData(Dictionary<string, object> d)
        {
            var buf = new ExperienceBuffer
            {
                _nextId = d.TryGetValue("nextId", out var ni) ? MiniJson.AsInt(ni) : 1,
                TotalCompleted = d.TryGetValue("completed", out var cp) ? MiniJson.AsInt(cp) : 0,
                TotalReactivated = d.TryGetValue("reactivated", out var rc) ? MiniJson.AsInt(rc) : 0
            };
            var byId = new Dictionary<string, ExperienceQueueItem>(StringComparer.Ordinal);
            if (d.TryGetValue("timeline", out var tl) && tl != null)
            {
                foreach (var row in MiniJson.AsArray(tl))
                {
                    var item = ExperienceQueueItem.FromData(MiniJson.AsObject(row));
                    buf._timeline.Add(item);
                    byId[item.ItemId] = item;
                }
            }
            if (d.TryGetValue("pendingExtras", out var pe) && pe != null)
            {
                foreach (var row in MiniJson.AsArray(pe))
                {
                    var item = ExperienceQueueItem.FromData(MiniJson.AsObject(row));
                    if (byId.TryGetValue(item.ItemId, out var existing))
                    {
                        existing.ProcessingProgress = item.ProcessingProgress;
                        existing.PriorityScore = item.PriorityScore;
                        existing.Relevance = item.Relevance;
                        existing.ReactivationCount = item.ReactivationCount;
                        existing.LastTouchedMs = item.LastTouchedMs;
                        buf._pending.Add(existing);
                    }
                    else
                    {
                        buf._pending.Add(item);
                    }
                }
            }
            else if (d.TryGetValue("pendingIds", out var pids) && pids != null)
            {
                foreach (var pid in MiniJson.AsArray(pids))
                {
                    if (byId.TryGetValue(MiniJson.AsString(pid), out var item))
                        buf._pending.Add(item);
                }
            }
            buf.SortPending();
            return buf;
        }
    }
}
