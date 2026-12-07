using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DreamMachine.Audio;
using DreamMachine.Libraries;
using DreamMachine.Util;

namespace DreamMachine.Development
{
    public enum LinguisticUnitKind : byte
    {
        AcousticSignature = 0,
        Phoneme = 1,
        Syllable = 2,
        Word = 3,
        Phrase = 4
    }

    public enum AtlasVisualizationMetric : byte
    {
        UsageFrequency = 0,
        Comprehension = 1,
        PronunciationQuality = 2,
        Confidence = 3,
        AssociativeStrength = 4,
        Recency = 5,
        DevelopmentalProgression = 6
    }

    public sealed class MeaningHypothesis
    {
        public string MeaningKey = "";
        public string ContextTag = "";
        public string MultimodalCueSummary = "";
        public float EmotionalValence;
        public float SupportWeight = 0.25f;
        public bool Contradicted;
        public bool Revised;
        public ExperienceOrigin Provenance = ExperienceOrigin.Lived;
        public long RecordedTimestampMs;

        public MeaningHypothesis Clone()
        {
            return new MeaningHypothesis
            {
                MeaningKey = MeaningKey ?? "",
                ContextTag = ContextTag ?? "",
                MultimodalCueSummary = MultimodalCueSummary ?? "",
                EmotionalValence = EmotionalValence,
                SupportWeight = SupportWeight,
                Contradicted = Contradicted,
                Revised = Revised,
                Provenance = Provenance,
                RecordedTimestampMs = RecordedTimestampMs
            };
        }

        public Dictionary<string, object> ToData()
        {
            return new Dictionary<string, object>
            {
                { "meaningKey", MeaningKey ?? "" },
                { "contextTag", ContextTag ?? "" },
                { "multimodalCues", MultimodalCueSummary ?? "" },
                { "valence", EmotionalValence },
                { "support", SupportWeight },
                { "contradicted", Contradicted },
                { "revised", Revised },
                { "provenance", (int)Provenance },
                { "timestampMs", RecordedTimestampMs }
            };
        }

        public static MeaningHypothesis FromData(Dictionary<string, object> d)
        {
            return new MeaningHypothesis
            {
                MeaningKey = d.TryGetValue("meaningKey", out object mk) ? MiniJson.AsString(mk) : "",
                ContextTag = d.TryGetValue("contextTag", out object ct) ? MiniJson.AsString(ct) : "",
                MultimodalCueSummary = d.TryGetValue("multimodalCues", out object mc) ? MiniJson.AsString(mc) : "",
                EmotionalValence = d.TryGetValue("valence", out object vl) ? MiniJson.AsFloat(vl) : 0f,
                SupportWeight = d.TryGetValue("support", out object sw) ? MiniJson.AsFloat(sw) : 0.25f,
                Contradicted = d.TryGetValue("contradicted", out object cn) && Convert.ToBoolean(cn, CultureInfo.InvariantCulture),
                Revised = d.TryGetValue("revised", out object rv) && Convert.ToBoolean(rv, CultureInfo.InvariantCulture),
                Provenance = d.TryGetValue("provenance", out object pr) ? (ExperienceOrigin)MiniJson.AsInt(pr) : ExperienceOrigin.Lived,
                RecordedTimestampMs = d.TryGetValue("timestampMs", out object ts) ? Convert.ToInt64(ts, CultureInfo.InvariantCulture) : 0L
            };
        }
    }

    public sealed class LinguisticAtlasNode
    {
        public const int EmbeddingDimensions = 8;

        public string Id = "";
        public string Label = "";
        public LinguisticUnitKind Kind = LinguisticUnitKind.Word;
        public float[] Embedding = new float[EmbeddingDimensions];
        public float ProjectedX;
        public float ProjectedY;
        public float ProjectedZ;
        public int UsageFrequency;
        public float Comprehension;
        public float PronunciationQuality;
        public float Confidence;
        public float Uncertainty = 0.85f;
        public long FirstSeenMs;
        public long LastUsedMs;
        public string LearnedArticulationKey = "";
        public ExperienceOrigin LearningProvenance = ExperienceOrigin.Lived;
        public List<MeaningHypothesis> Meanings = new List<MeaningHypothesis>();
        public List<string> PronunciationHistory = new List<string>();
        public List<string> LinkedLibraryThreeIds = new List<string>();
        public Dictionary<string, float> Associations = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        public void Recompute3DProjection()
        {
            // Project 8D linguistic embedding (semantic, acoustic, multimodal, contextual, grammatical) into 3D space.
            ProjectedX = Embedding[0] * 0.65f + Embedding[3] * 0.30f - Embedding[6] * 0.20f;
            ProjectedY = Embedding[1] * 0.65f + Embedding[4] * 0.30f + Embedding[7] * 0.20f;
            ProjectedZ = Embedding[2] * 0.65f + Embedding[5] * 0.30f - Embedding[4] * 0.15f;
        }

        public LinguisticAtlasNode Clone()
        {
            var copy = new LinguisticAtlasNode
            {
                Id = Id ?? "",
                Label = Label ?? "",
                Kind = Kind,
                ProjectedX = ProjectedX,
                ProjectedY = ProjectedY,
                ProjectedZ = ProjectedZ,
                UsageFrequency = UsageFrequency,
                Comprehension = Comprehension,
                PronunciationQuality = PronunciationQuality,
                Confidence = Confidence,
                Uncertainty = Uncertainty,
                FirstSeenMs = FirstSeenMs,
                LastUsedMs = LastUsedMs,
                LearnedArticulationKey = LearnedArticulationKey ?? "",
                LearningProvenance = LearningProvenance,
                PronunciationHistory = new List<string>(PronunciationHistory),
                LinkedLibraryThreeIds = new List<string>(LinkedLibraryThreeIds),
                Associations = new Dictionary<string, float>(Associations, StringComparer.OrdinalIgnoreCase)
            };
            Array.Copy(Embedding, copy.Embedding, EmbeddingDimensions);
            for (int i = 0; i < Meanings.Count; i++)
                copy.Meanings.Add(Meanings[i].Clone());
            return copy;
        }

        public Dictionary<string, object> ToData()
        {
            var embList = new List<object>(EmbeddingDimensions);
            for (int i = 0; i < EmbeddingDimensions; i++) embList.Add(Embedding[i]);

            var assocDict = new Dictionary<string, object>();
            foreach (KeyValuePair<string, float> kv in Associations) assocDict[kv.Key] = kv.Value;

            return new Dictionary<string, object>
            {
                { "id", Id ?? "" },
                { "label", Label ?? "" },
                { "kind", (int)Kind },
                { "embedding", embList },
                { "usageFrequency", UsageFrequency },
                { "comprehension", Comprehension },
                { "pronunciationQuality", PronunciationQuality },
                { "confidence", Confidence },
                { "uncertainty", Uncertainty },
                { "firstSeenMs", FirstSeenMs },
                { "lastUsedMs", LastUsedMs },
                { "articulationKey", LearnedArticulationKey ?? "" },
                { "provenance", (int)LearningProvenance },
                { "meanings", Meanings.Select(m => (object)m.ToData()).ToList() },
                { "pronHistory", PronunciationHistory.Select(s => (object)s).ToList() },
                { "l3Ids", LinkedLibraryThreeIds.Select(s => (object)s).ToList() },
                { "associations", assocDict }
            };
        }

        public static LinguisticAtlasNode FromData(Dictionary<string, object> d)
        {
            var node = new LinguisticAtlasNode
            {
                Id = d.TryGetValue("id", out object id) ? MiniJson.AsString(id) : "",
                Label = d.TryGetValue("label", out object lb) ? MiniJson.AsString(lb) : "",
                Kind = d.TryGetValue("kind", out object kd) ? (LinguisticUnitKind)MiniJson.AsInt(kd) : LinguisticUnitKind.Word,
                UsageFrequency = d.TryGetValue("usageFrequency", out object uf) ? MiniJson.AsInt(uf) : 0,
                Comprehension = d.TryGetValue("comprehension", out object cm) ? MiniJson.AsFloat(cm) : 0f,
                PronunciationQuality = d.TryGetValue("pronunciationQuality", out object pq) ? MiniJson.AsFloat(pq) : 0f,
                Confidence = d.TryGetValue("confidence", out object cf) ? MiniJson.AsFloat(cf) : 0f,
                Uncertainty = d.TryGetValue("uncertainty", out object un) ? MiniJson.AsFloat(un) : 0.85f,
                FirstSeenMs = d.TryGetValue("firstSeenMs", out object fs) ? Convert.ToInt64(fs, CultureInfo.InvariantCulture) : 0L,
                LastUsedMs = d.TryGetValue("lastUsedMs", out object lu) ? Convert.ToInt64(lu, CultureInfo.InvariantCulture) : 0L,
                LearnedArticulationKey = d.TryGetValue("articulationKey", out object ak) ? MiniJson.AsString(ak) : "",
                LearningProvenance = d.TryGetValue("provenance", out object pr) ? (ExperienceOrigin)MiniJson.AsInt(pr) : ExperienceOrigin.Lived
            };

            if (d.TryGetValue("embedding", out object embObj) && embObj != null)
            {
                List<object> rows = MiniJson.AsArray(embObj);
                for (int i = 0; i < Math.Min(EmbeddingDimensions, rows.Count); i++)
                    node.Embedding[i] = MiniJson.AsFloat(rows[i]);
            }
            node.Recompute3DProjection();

            if (d.TryGetValue("meanings", out object mObj) && mObj != null)
            {
                foreach (object r in MiniJson.AsArray(mObj))
                    node.Meanings.Add(MeaningHypothesis.FromData(MiniJson.AsObject(r)));
            }
            if (d.TryGetValue("pronHistory", out object phObj) && phObj != null)
            {
                foreach (object r in MiniJson.AsArray(phObj))
                    node.PronunciationHistory.Add(MiniJson.AsString(r));
            }
            if (d.TryGetValue("l3Ids", out object l3Obj) && l3Obj != null)
            {
                foreach (object r in MiniJson.AsArray(l3Obj))
                    node.LinkedLibraryThreeIds.Add(MiniJson.AsString(r));
            }
            if (d.TryGetValue("associations", out object asObj) && asObj != null)
            {
                foreach (KeyValuePair<string, object> kv in MiniJson.AsObject(asObj))
                    node.Associations[kv.Key] = MiniJson.AsFloat(kv.Value);
            }
            return node;
        }
    }

    /// <summary>
    /// Individual developing Personal Linguistic Atlas (multidimensional graph + 3D projection),
    /// strictly separate from the three cognitive libraries while integrating with Library I/II/III,
    /// MindCloud, reciprocal wetware, vocal articulation, and dreaming.
    /// Never equates raw usage frequency with grounded comprehension.
    /// </summary>
    public sealed class PersonalLinguisticAtlas
    {
        public string OwnerAgentId { get; }
        public int OwnerBirthSeed { get; }
        public Dictionary<string, LinguisticAtlasNode> Nodes { get; } =
            new Dictionary<string, LinguisticAtlasNode>(StringComparer.OrdinalIgnoreCase);
        public List<string> DevelopmentalSnapshots { get; } = new List<string>();

        public PersonalLinguisticAtlas(string ownerAgentId, int ownerBirthSeed)
        {
            OwnerAgentId = ownerAgentId ?? "";
            OwnerBirthSeed = ownerBirthSeed;
        }

        public LinguisticAtlasNode ObserveWordOrUnit(
            string unitId,
            string label,
            LinguisticUnitKind kind,
            string contextTag,
            string meaningKey,
            string multimodalCueSummary,
            bool verifiedGroundedOutcome,
            float emotionalValence,
            ExperienceOrigin provenance,
            long timestampMs,
            string linkedL3Id = null,
            string articulationKey = null)
        {
            if (string.IsNullOrWhiteSpace(unitId))
                throw new ArgumentException("Linguistic unit ID is required.", nameof(unitId));

            if (!Nodes.TryGetValue(unitId, out LinguisticAtlasNode node))
            {
                node = new LinguisticAtlasNode
                {
                    Id = unitId,
                    Label = string.IsNullOrWhiteSpace(label) ? unitId : label,
                    Kind = kind,
                    FirstSeenMs = timestampMs,
                    LastUsedMs = timestampMs,
                    LearningProvenance = provenance,
                    LearnedArticulationKey = articulationKey ?? ""
                };
                SeedInitialEmbedding(node, OwnerBirthSeed ^ unitId.GetHashCode());
                Nodes[unitId] = node;
            }

            node.UsageFrequency++;
            node.LastUsedMs = Math.Max(node.LastUsedMs, timestampMs);
            if (!string.IsNullOrEmpty(articulationKey))
                node.LearnedArticulationKey = articulationKey;
            if (!string.IsNullOrEmpty(linkedL3Id) && !node.LinkedLibraryThreeIds.Contains(linkedL3Id))
                node.LinkedLibraryThreeIds.Add(linkedL3Id);

            // Meaning tracking: support polysemy & multimodal cues without equating count to understanding.
            if (!string.IsNullOrEmpty(meaningKey))
            {
                MeaningHypothesis existing = null;
                for (int i = 0; i < node.Meanings.Count; i++)
                {
                    if (string.Equals(node.Meanings[i].MeaningKey, meaningKey, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(node.Meanings[i].ContextTag, contextTag ?? "", StringComparison.OrdinalIgnoreCase))
                    {
                        existing = node.Meanings[i];
                        break;
                    }
                }
                if (existing == null)
                {
                    node.Meanings.Add(new MeaningHypothesis
                    {
                        MeaningKey = meaningKey,
                        ContextTag = contextTag ?? "",
                        MultimodalCueSummary = multimodalCueSummary ?? "",
                        EmotionalValence = emotionalValence,
                        SupportWeight = verifiedGroundedOutcome ? 0.55f : 0.15f,
                        Provenance = provenance,
                        RecordedTimestampMs = timestampMs
                    });
                }
                else
                {
                    float delta = verifiedGroundedOutcome ? 0.14f : 0.02f;
                    existing.SupportWeight = Math.Clamp(existing.SupportWeight + delta, 0.05f, 1f);
                    if (!string.IsNullOrEmpty(multimodalCueSummary))
                        existing.MultimodalCueSummary = multimodalCueSummary;
                    existing.EmotionalValence = existing.EmotionalValence * 0.7f + emotionalValence * 0.3f;
                    existing.RecordedTimestampMs = timestampMs;
                }
            }

            // Critically: repetition WITHOUT verified multimodal grounding barely moves comprehension.
            if (verifiedGroundedOutcome)
            {
                node.Comprehension = Math.Clamp(node.Comprehension + (1f - node.Comprehension) * 0.28f, 0f, 1f);
                node.Confidence = Math.Clamp(node.Confidence + (1f - node.Confidence) * 0.22f, 0f, 1f);
                node.Uncertainty = Math.Clamp(1f - node.Comprehension * 0.75f - node.Confidence * 0.20f, 0.05f, 1f);
            }
            else
            {
                node.Uncertainty = Math.Clamp(node.Uncertainty + 0.01f, 0.05f, 1f);
            }

            UpdateEmbedding(node, contextTag, meaningKey, emotionalValence, verifiedGroundedOutcome);
            return node;
        }

        public void LinkAssociation(string unitA, string unitB, float deltaStrength = 0.25f)
        {
            if (string.IsNullOrEmpty(unitA) || string.IsNullOrEmpty(unitB) || string.Equals(unitA, unitB, StringComparison.OrdinalIgnoreCase))
                return;
            if (!Nodes.TryGetValue(unitA, out LinguisticAtlasNode nodeA) ||
                !Nodes.TryGetValue(unitB, out LinguisticAtlasNode nodeB))
                return;

            nodeA.Associations.TryGetValue(unitB, out float curA);
            nodeA.Associations[unitB] = Math.Clamp(curA + deltaStrength, 0f, 1f);

            nodeB.Associations.TryGetValue(unitA, out float curB);
            nodeB.Associations[unitA] = Math.Clamp(curB + deltaStrength, 0f, 1f);

            // Gently pull embeddings closer in multidimensional semantic/contextual subspace.
            for (int d = 0; d < 4; d++)
            {
                float mid = (nodeA.Embedding[d] + nodeB.Embedding[d]) * 0.5f;
                nodeA.Embedding[d] += (mid - nodeA.Embedding[d]) * 0.12f;
                nodeB.Embedding[d] += (mid - nodeB.Embedding[d]) * 0.12f;
            }
            nodeA.Recompute3DProjection();
            nodeB.Recompute3DProjection();
        }

        public bool ReviseMeaning(string unitId, string contradictedMeaningKey, string revisedMeaningKey, string evidence, long timestampMs)
        {
            if (!Nodes.TryGetValue(unitId, out LinguisticAtlasNode node)) return false;

            bool markedAny = false;
            for (int i = 0; i < node.Meanings.Count; i++)
            {
                if (string.Equals(node.Meanings[i].MeaningKey, contradictedMeaningKey, StringComparison.OrdinalIgnoreCase))
                {
                    node.Meanings[i].Contradicted = true;
                    node.Meanings[i].Revised = true;
                    node.Meanings[i].SupportWeight = Math.Max(0.05f, node.Meanings[i].SupportWeight * 0.35f);
                    markedAny = true;
                }
            }

            node.Meanings.Add(new MeaningHypothesis
            {
                MeaningKey = revisedMeaningKey ?? "",
                ContextTag = "revision",
                MultimodalCueSummary = evidence ?? "",
                SupportWeight = 0.65f,
                Contradicted = false,
                Revised = true,
                Provenance = ExperienceOrigin.Lived,
                RecordedTimestampMs = timestampMs
            });

            node.Confidence = Math.Max(0.10f, node.Confidence * 0.80f);
            node.Uncertainty = Math.Clamp(node.Uncertainty + 0.15f, 0.05f, 1f);
            node.LastUsedMs = Math.Max(node.LastUsedMs, timestampMs);
            return markedAny || !string.IsNullOrEmpty(revisedMeaningKey);
        }

        public void RecordPronunciationAttempt(string unitId, float acousticSimilarity, string summary, long timestampMs)
        {
            if (!Nodes.TryGetValue(unitId, out LinguisticAtlasNode node)) return;
            float clamped = Math.Clamp(acousticSimilarity, 0f, 1f);
            node.PronunciationQuality = Math.Max(node.PronunciationQuality, clamped);
            node.LastUsedMs = Math.Max(node.LastUsedMs, timestampMs);
            node.PronunciationHistory.Add($"t={timestampMs} sim={clamped:F3} {summary}");
            if (node.PronunciationHistory.Count > 24)
                node.PronunciationHistory.RemoveAt(0);
        }

        public void RecordDevelopmentalSnapshot(long timestampMs, VocalStage vocalStage)
        {
            float meanComp = Nodes.Count == 0 ? 0f : Nodes.Values.Average(n => n.Comprehension);
            float meanPron = Nodes.Count == 0 ? 0f : Nodes.Values.Average(n => n.PronunciationQuality);
            DevelopmentalSnapshots.Add(
                $"t={timestampMs} nodes={Nodes.Count} stage={vocalStage} meanComp={meanComp:F3} meanPron={meanPron:F3}");
        }

        public static float MetricValue(LinguisticAtlasNode node, AtlasVisualizationMetric metric, long nowMs)
        {
            if (node == null) return 0f;
            switch (metric)
            {
                case AtlasVisualizationMetric.UsageFrequency:
                    return Math.Clamp(node.UsageFrequency / 20f, 0.05f, 1f);
                case AtlasVisualizationMetric.Comprehension:
                    return Math.Clamp(node.Comprehension, 0.05f, 1f);
                case AtlasVisualizationMetric.PronunciationQuality:
                    return Math.Clamp(node.PronunciationQuality, 0.05f, 1f);
                case AtlasVisualizationMetric.Confidence:
                    return Math.Clamp(node.Confidence, 0.05f, 1f);
                case AtlasVisualizationMetric.AssociativeStrength:
                    return node.Associations.Count == 0
                        ? 0.05f
                        : Math.Clamp(node.Associations.Values.Average(), 0.05f, 1f);
                case AtlasVisualizationMetric.Recency:
                    long ageMs = Math.Max(0L, nowMs - node.LastUsedMs);
                    return (float)Math.Clamp(Math.Exp(-ageMs / 60000.0), 0.05, 1.0);
                case AtlasVisualizationMetric.DevelopmentalProgression:
                    return Math.Clamp((node.Comprehension + node.PronunciationQuality + (node.Meanings.Count > 1 ? 0.4f : 0.1f)) / 2.4f, 0.05f, 1f);
                default:
                    return 0.5f;
            }
        }

        public PersonalLinguisticAtlas CaptureReadOnlySnapshot()
        {
            var copy = new PersonalLinguisticAtlas(OwnerAgentId, OwnerBirthSeed);
            foreach (KeyValuePair<string, LinguisticAtlasNode> kv in Nodes)
                copy.Nodes[kv.Key] = kv.Value.Clone();
            copy.DevelopmentalSnapshots.AddRange(DevelopmentalSnapshots);
            return copy;
        }

        public Dictionary<string, object> ToData()
        {
            return new Dictionary<string, object>
            {
                { "ownerAgentId", OwnerAgentId ?? "" },
                { "ownerBirthSeed", OwnerBirthSeed },
                { "nodes", Nodes.Values.Select(n => (object)n.ToData()).ToList() },
                { "snapshots", DevelopmentalSnapshots.Select(s => (object)s).ToList() }
            };
        }

        public static PersonalLinguisticAtlas FromData(Dictionary<string, object> d)
        {
            if (d == null) return new PersonalLinguisticAtlas("", 1);
            string ownerId = d.TryGetValue("ownerAgentId", out object oi) ? MiniJson.AsString(oi) : "";
            int seed = d.TryGetValue("ownerBirthSeed", out object bs) ? MiniJson.AsInt(bs) : 1;
            var atlas = new PersonalLinguisticAtlas(ownerId, seed);
            if (d.TryGetValue("nodes", out object nObj) && nObj != null)
            {
                foreach (object row in MiniJson.AsArray(nObj))
                {
                    LinguisticAtlasNode node = LinguisticAtlasNode.FromData(MiniJson.AsObject(row));
                    if (!string.IsNullOrEmpty(node.Id))
                        atlas.Nodes[node.Id] = node;
                }
            }
            if (d.TryGetValue("snapshots", out object sObj) && sObj != null)
            {
                foreach (object row in MiniJson.AsArray(sObj))
                    atlas.DevelopmentalSnapshots.Add(MiniJson.AsString(row));
            }
            return atlas;
        }

        static void SeedInitialEmbedding(LinguisticAtlasNode node, int seed)
        {
            var rng = new SeededRandom(seed);
            for (int i = 0; i < LinguisticAtlasNode.EmbeddingDimensions; i++)
                node.Embedding[i] = rng.Range(-1f, 1f);
            node.Recompute3DProjection();
        }

        static void UpdateEmbedding(LinguisticAtlasNode node, string contextTag, string meaningKey, float valence, bool grounded)
        {
            int cHash = string.IsNullOrEmpty(contextTag) ? 17 : contextTag.GetHashCode();
            int mHash = string.IsNullOrEmpty(meaningKey) ? 31 : meaningKey.GetHashCode();
            float targetC = ((cHash & 255) / 127.5f) - 1f;
            float targetM = ((mHash & 255) / 127.5f) - 1f;
            float rate = grounded ? 0.22f : 0.05f;
            node.Embedding[0] += (targetM - node.Embedding[0]) * rate;
            node.Embedding[1] += (targetC - node.Embedding[1]) * rate;
            node.Embedding[2] += (valence - node.Embedding[2]) * 0.20f;
            node.Embedding[5] = node.Comprehension * 2f - 1f;
            node.Embedding[6] = node.PronunciationQuality * 2f - 1f;
            node.Recompute3DProjection();
        }
    }
}
