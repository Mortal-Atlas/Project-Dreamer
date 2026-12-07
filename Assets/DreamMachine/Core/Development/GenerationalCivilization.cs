using System;
using System.Collections.Generic;
using System.Linq;
using DreamMachine.Libraries;
using DreamMachine.Social;

namespace DreamMachine.Development
{
    public enum ReproductionConsolidationKind : byte
    {
        SingleParent = 0,
        DualParent = 1,
        Trinity = 2,
        Plural = 3
    }

    public enum BranchOriginKind : byte
    {
        Reproduction = 0,
        CounterfactualPermutation = 1,
        ResearcherIntervention = 2,
        Consolidation = 3,
        VoluntaryRebirth = 4
    }

    public sealed class InheritedFragment
    {
        public string FragmentId = "";
        public string AncestorAgentId = "";
        public string ShortSummary = "";
        public string ProceduralTag = "";
    }

    /// <summary>
    /// Bounded Artificial Inheritance Genome stored outside the three cognitive libraries.
    /// Permits at most a few tiny disconnected fragments and structural/procedural predispositions
    /// while NEVER copying full autobiographical memories, worldviews, or mature minds.
    /// </summary>
    public sealed class ArtificialInheritanceGenome
    {
        public const int MaxTinyFragments = 3;

        public string GenomeId = "";
        public int Generation;
        public ReproductionConsolidationKind ConsolidationKind;
        public List<string> ParentAgentIds = new List<string>();
        public float[] ProceduralMotorResidue = new float[6];
        public int StructuralPredispositionSeed;
        public float ConnectomePlasticityBias;
        public List<InheritedFragment> TinyFragments = new List<InheritedFragment>();
    }

    public sealed class LegacyRecord
    {
        public string AgentId = "";
        public string DisplayName = "";
        public int Generation;
        public int BirthSeed;
        public long ArchivedTimestampMs;
        public List<string> ParentIds = new List<string>();
        public List<string> CulturalArtifactIds = new List<string>();
        public List<string> DiscoverySummaries = new List<string>();
        public string NeuralBackendProvenance = "SiliconOnly";
        public List<string> SignificantEvents = new List<string>();
    }

    /// <summary>
    /// External civilization Legacy Archive distinct from Libraries I, II, and III.
    /// Records ancestral history, cultural contributions, discoveries, neural provenance, and genomes.
    /// </summary>
    public sealed class LegacyArchive
    {
        public Dictionary<string, LegacyRecord> Records { get; } =
            new Dictionary<string, LegacyRecord>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, ArtificialInheritanceGenome> Genomes { get; } =
            new Dictionary<string, ArtificialInheritanceGenome>(StringComparer.OrdinalIgnoreCase);

        public void RegisterRecord(LegacyRecord record)
        {
            if (record == null || string.IsNullOrWhiteSpace(record.AgentId))
                throw new ArgumentException("Legacy record requires an AgentId.");
            Records[record.AgentId] = record;
        }

        public void RegisterGenome(string agentId, ArtificialInheritanceGenome genome)
        {
            if (string.IsNullOrWhiteSpace(agentId) || genome == null)
                throw new ArgumentException("AgentId and Genome are required.");
            Genomes[agentId] = genome;
        }

        public List<string> TraceAncestors(string agentId)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ordered = new List<string>();
            var queue = new Queue<string>();
            queue.Enqueue(agentId);

            while (queue.Count > 0)
            {
                string cur = queue.Dequeue();
                if (!Records.TryGetValue(cur, out LegacyRecord rec)) continue;
                for (int i = 0; i < rec.ParentIds.Count; i++)
                {
                    string p = rec.ParentIds[i];
                    if (!string.IsNullOrEmpty(p) && seen.Add(p))
                    {
                        ordered.Add(p);
                        queue.Enqueue(p);
                    }
                }
            }
            return ordered;
        }
    }

    /// <summary>
    /// Adam & Eve Principle reproduction engine supporting SingleParent, DualParent, Trinity,
    /// and Plural consolidation. Natural newborns always begin with fresh autobiographical
    /// Library III, MindCloud, and Linguistic Atlas, receiving only explicitly bounded inheritance.
    /// </summary>
    public static class GenerationalReproductionEngine
    {
        public static AgentPersistentState CreateNaturalNewborn(
            string newAgentId,
            string displayName,
            int newBirthSeed,
            IReadOnlyList<AgentPersistentState> parents,
            LegacyArchive legacy,
            long timestampMs,
            bool permitBoundedInheritance = true)
        {
            if (string.IsNullOrWhiteSpace(newAgentId))
                throw new ArgumentException("Newborn agent id is required.", nameof(newAgentId));
            if (parents == null || parents.Count == 0)
                throw new ArgumentException("At least one parent is required.", nameof(parents));

            ReproductionConsolidationKind kind = parents.Count == 1 ? ReproductionConsolidationKind.SingleParent
                : parents.Count == 2 ? ReproductionConsolidationKind.DualParent
                : parents.Count == 3 ? ReproductionConsolidationKind.Trinity
                : ReproductionConsolidationKind.Plural;

            int maxGen = 0;
            var parentIds = new List<string>(parents.Count);
            for (int i = 0; i < parents.Count; i++)
            {
                if (parents[i].Generation > maxGen) maxGen = parents[i].Generation;
                parentIds.Add(parents[i].AgentId ?? ("parent_" + i));
            }

            var spec = new PersonSpec
            {
                Id = newAgentId,
                DisplayName = string.IsNullOrWhiteSpace(displayName) ? newAgentId : displayName,
                BirthSeed = newBirthSeed,
                Role = MemberRole.Baby,
                Sex = (newBirthSeed % 2 == 0) ? Sex.Female : Sex.Male,
                Group = (newBirthSeed % 2 == 0) ? GroupId.Girls : GroupId.Boys
            };

            AgentPersistentState newborn = AgentPersistentState.CreateNew(spec);
            newborn.Generation = maxGen + 1;
            newborn.Day = 0;

            ArtificialInheritanceGenome genome = new ArtificialInheritanceGenome
            {
                GenomeId = "genome:" + newAgentId + ":g" + newborn.Generation,
                Generation = newborn.Generation,
                ConsolidationKind = kind,
                ParentAgentIds = parentIds,
                StructuralPredispositionSeed = newBirthSeed ^ 0x47454E31,
                ConnectomePlasticityBias = permitBoundedInheritance ? 0.55f : 0.50f
            };

            if (permitBoundedInheritance)
            {
                // Average small bounded motor predisposition from parents (no autobiographical copy).
                int dim = genome.ProceduralMotorResidue.Length;
                for (int d = 0; d < dim; d++)
                {
                    float sum = 0f;
                    for (int p = 0; p < parents.Count; p++)
                        sum += ((Math.Abs(parents[p].BirthSeed) + d * 17) % 100) / 100f;
                    genome.ProceduralMotorResidue[d] = sum / parents.Count;
                }

                // Extract up to MaxTinyFragments (<= 3) disconnected fragments labeled ExperienceOrigin.Inherited.
                for (int p = 0; p < parents.Count && genome.TinyFragments.Count < ArtificialInheritanceGenome.MaxTinyFragments; p++)
                {
                    AgentPersistentState par = parents[p];
                    BeliefRecord sample = par.Library.All().FirstOrDefault(r => r.Origin == ExperienceOrigin.Lived);
                    if (sample == null) continue;

                    string fragId = "inherited:" + par.AgentId + ":" + genome.TinyFragments.Count;
                    string summary = "Ancestral fragment echo from " + par.DisplayName;
                    genome.TinyFragments.Add(new InheritedFragment
                    {
                        FragmentId = fragId,
                        AncestorAgentId = par.AgentId ?? "",
                        ShortSummary = summary,
                        ProceduralTag = "gait-predisposition"
                    });

                    // Stored in LibraryThree strictly with ExperienceOrigin.Inherited (NEVER Lived!).
                    newborn.Library.AppendExperience(
                        id: fragId,
                        statement: summary,
                        evidence: "bounded-inheritance; parent=" + par.AgentId,
                        confidence: 0.25f,
                        timestamp: (int)(timestampMs / 50L),
                        source: "artificial-inheritance-genome",
                        origin: ExperienceOrigin.Inherited);
                }
            }

            if (legacy != null)
            {
                legacy.RegisterGenome(newAgentId, genome);
                legacy.RegisterRecord(new LegacyRecord
                {
                    AgentId = newAgentId,
                    DisplayName = newborn.DisplayName,
                    Generation = newborn.Generation,
                    BirthSeed = newborn.BirthSeed,
                    ArchivedTimestampMs = timestampMs,
                    ParentIds = new List<string>(parentIds),
                    NeuralBackendProvenance = parents[0].HybridWetware != null ? parents[0].HybridWetware.BackendKind.ToString() : "SiliconOnly",
                    SignificantEvents = new List<string> { $"Born via {kind} consolidation (boundedInheritance={permitBoundedInheritance})" }
                });
            }

            return newborn;
        }
    }

    public sealed class CanonEventRecord
    {
        public string EventId = "";
        public string BranchId = "";
        public string ParentBranchId = "";
        public BranchOriginKind OriginKind;
        public long TimestampMs;
        public string Description = "";
        public string CheckpointJson = "";
    }

    /// <summary>
    /// Tracks canon developmental junctions and isolates counterfactual permutations cleanly
    /// via full serialized checkpoints without overwriting the original individual's history.
    /// </summary>
    public sealed class CanonEventManager
    {
        public List<CanonEventRecord> Events { get; } = new List<CanonEventRecord>();

        public CanonEventRecord RecordCanonEvent(
            string eventId,
            string branchId,
            string parentBranchId,
            BranchOriginKind originKind,
            long timestampMs,
            string description,
            AgentPersistentState checkpointTarget)
        {
            var rec = new CanonEventRecord
            {
                EventId = eventId ?? ("canon:" + (Events.Count + 1)),
                BranchId = branchId ?? "main",
                ParentBranchId = parentBranchId ?? "",
                OriginKind = originKind,
                TimestampMs = timestampMs,
                Description = description ?? "",
                CheckpointJson = checkpointTarget != null ? checkpointTarget.ToJson() : ""
            };
            Events.Add(rec);
            return rec;
        }

        public AgentPersistentState ForkCounterfactualBranch(
            AgentPersistentState original,
            string parentBranchId,
            string newBranchId,
            string description,
            long timestampMs)
        {
            if (original == null) throw new ArgumentNullException(nameof(original));
            RecordCanonEvent(
                "canon:fork:" + newBranchId + ":" + Events.Count,
                newBranchId,
                parentBranchId,
                BranchOriginKind.CounterfactualPermutation,
                timestampMs,
                description,
                original);

            string json = original.ToJson();
            return AgentPersistentState.FromJson(json, beginNewSession: false);
        }
    }

    public sealed class ConsolidationReport
    {
        public AgentPersistentState ConsolidatedAgent;
        public List<string> ContributorIds = new List<string>();
        public List<string> PreservedContradictions = new List<string>();
        public Dictionary<string, string> ProvenanceMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public bool VoluntaryConsentVerified;
    }

    /// <summary>
    /// Implements One -> Many -> One -> Many specialization, selective experience curation,
    /// voluntary mind consolidation (preserving contradictions & provenance without assuming
    /// automatic intelligence gains), and voluntary rebirth.
    /// </summary>
    public static class MindConsolidationEngine
    {
        public static void ApplyExperienceCuration(
            AgentPersistentState squire,
            string topicId,
            string statement,
            string evidence,
            long timestampMs,
            bool isExternalCurated)
        {
            if (squire == null) throw new ArgumentNullException(nameof(squire));
            ExperienceOrigin origin = isExternalCurated ? ExperienceOrigin.ExternalCommunicated : ExperienceOrigin.Lived;
            squire.Library.AppendExperience(
                id: topicId,
                statement: statement,
                evidence: evidence,
                confidence: isExternalCurated ? 0.45f : 0.78f,
                timestamp: (int)(timestampMs / 50L),
                source: isExternalCurated ? "curated-specialization" : "direct-practice",
                origin: origin);
        }

        public static ConsolidationReport VoluntaryConsolidate(
            string consolidatedId,
            string displayName,
            int newBirthSeed,
            IReadOnlyList<AgentPersistentState> contributors,
            bool voluntaryConsentConfirmed,
            LegacyArchive legacy,
            long timestampMs)
        {
            if (!voluntaryConsentConfirmed)
                throw new InvalidOperationException("Consolidation must remain strictly voluntary with explicit consent.");
            if (contributors == null || contributors.Count < 2)
                throw new ArgumentException("Consolidation requires at least two contributing individuals.", nameof(contributors));

            int maxGen = contributors.Max(c => c.Generation);
            var spec = new PersonSpec
            {
                Id = consolidatedId,
                DisplayName = string.IsNullOrWhiteSpace(displayName) ? consolidatedId : displayName,
                BirthSeed = newBirthSeed,
                Role = MemberRole.Baby,
                Sex = Sex.Male,
                Group = GroupId.Boys
            };
            AgentPersistentState consolidated = AgentPersistentState.CreateNew(spec);
            consolidated.Generation = maxGen + 1;

            var report = new ConsolidationReport
            {
                ConsolidatedAgent = consolidated,
                VoluntaryConsentVerified = true
            };

            var topicStatements = new Dictionary<string, (string Statement, string Contributor)>(StringComparer.OrdinalIgnoreCase);

            for (int c = 0; c < contributors.Count; c++)
            {
                AgentPersistentState contrib = contributors[c];
                string cid = contrib.AgentId ?? ("contrib_" + c);
                report.ContributorIds.Add(cid);

                foreach (BeliefRecord rec in contrib.Library.All())
                {
                    string attributedId = cid + ":" + rec.Id;
                    string ev = rec.Appendices.Count > 0 ? rec.Appendices[0].Evidence : "";
                    consolidated.Library.AppendExperience(
                        id: attributedId,
                        statement: rec.Statement,
                        evidence: "contributor=" + cid + "; origin=" + rec.Origin + "; " + ev,
                        confidence: rec.Confidence,
                        timestamp: (int)(timestampMs / 50L),
                        source: "voluntary-consolidation:" + cid,
                        origin: rec.Origin);
                    report.ProvenanceMap[attributedId] = cid;

                    // Detect & preserve contradictions across contributors without erasing either view.
                    if (topicStatements.TryGetValue(rec.Id, out var prev) &&
                        !string.Equals(prev.Statement, rec.Statement, StringComparison.OrdinalIgnoreCase))
                    {
                        report.PreservedContradictions.Add(
                            $"[{rec.Id}] {prev.Contributor}: '{prev.Statement}' vs {cid}: '{rec.Statement}'");
                    }
                    else
                    {
                        topicStatements[rec.Id] = (rec.Statement, cid);
                    }
                }
            }

            if (legacy != null)
            {
                legacy.RegisterRecord(new LegacyRecord
                {
                    AgentId = consolidatedId,
                    DisplayName = consolidated.DisplayName,
                    Generation = consolidated.Generation,
                    BirthSeed = consolidated.BirthSeed,
                    ArchivedTimestampMs = timestampMs,
                    ParentIds = new List<string>(report.ContributorIds),
                    SignificantEvents = new List<string>
                    {
                        $"Voluntary consolidation of {report.ContributorIds.Count} minds ({report.PreservedContradictions.Count} contradictions preserved)"
                    }
                });
            }

            return report;
        }

        public static AgentPersistentState VoluntaryRebirth(
            AgentPersistentState priorLife,
            string rebornId,
            string displayName,
            int newBirthSeed,
            bool voluntaryConsentConfirmed,
            LegacyArchive legacy,
            long timestampMs)
        {
            if (!voluntaryConsentConfirmed)
                throw new InvalidOperationException("Voluntary rebirth requires explicit consent.");
            if (priorLife == null) throw new ArgumentNullException(nameof(priorLife));

            if (legacy != null)
            {
                legacy.RegisterRecord(new LegacyRecord
                {
                    AgentId = priorLife.AgentId ?? "prior",
                    DisplayName = priorLife.DisplayName ?? "Prior",
                    Generation = priorLife.Generation,
                    BirthSeed = priorLife.BirthSeed,
                    ArchivedTimestampMs = timestampMs,
                    SignificantEvents = new List<string> { $"Entered voluntary rebirth as {rebornId} with {priorLife.Library.Count} L3 records archived" }
                });
            }

            return GenerationalReproductionEngine.CreateNaturalNewborn(
                rebornId,
                displayName,
                newBirthSeed,
                new[] { priorLife },
                legacy,
                timestampMs,
                permitBoundedInheritance: false);
        }
    }
}
