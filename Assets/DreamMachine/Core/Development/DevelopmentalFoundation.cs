using System;
using System.Collections.Generic;
using System.Linq;

namespace DreamMachine.Development
{
    public enum FoundationSource
    {
        Unknown, Lived, Observed, Told, Authored, Reconstructed, Inherited, Dreamt, Inferred
    }

    public enum FoundationStage { Childhood, Adolescence, YoungAdulthood, Maturity }

    public enum FoundationDomain
    {
        Motor, Sensory, Language, Intellectual, LearningStrategy, Social, Emotional, PracticalJudgment
    }

    public sealed class FoundationEpisode
    {
        public string Id { get; }
        public double AgeYears { get; }
        public FoundationSource Source { get; }
        public string SourceRecord { get; }
        public string Event { get; }
        public string Outcome { get; }
        public IReadOnlyList<string> Requires { get; }

        public FoundationEpisode(string id, double ageYears, FoundationSource source, string sourceRecord,
            string episodeEvent, string outcome, IEnumerable<string> requires)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(episodeEvent) ||
                double.IsNaN(ageYears) || double.IsInfinity(ageYears) || ageYears < 0 ||
                !Enum.IsDefined(typeof(FoundationSource), source) ||
                (source != FoundationSource.Unknown && string.IsNullOrWhiteSpace(sourceRecord)))
                throw new ArgumentException("Invalid episode or missing source attribution.");
            Id = id;
            AgeYears = ageYears;
            Source = source;
            SourceRecord = sourceRecord;
            Event = episodeEvent;
            Outcome = outcome;
            Requires = Array.AsReadOnly(requires?.ToArray() ?? Array.Empty<string>());
        }
    }

    public sealed class FoundationCompetency
    {
        public string Id { get; }
        public FoundationDomain Domain { get; }
        public string ArtifactVersion { get; }
        public string EvidenceEpisode { get; }

        public FoundationCompetency(string id, FoundationDomain domain, string artifactVersion, string evidenceEpisode)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(artifactVersion) ||
                string.IsNullOrWhiteSpace(evidenceEpisode) || !Enum.IsDefined(typeof(FoundationDomain), domain))
                throw new ArgumentException("Competency requires a versioned artifact and evidence episode.");
            Id = id;
            Domain = domain;
            ArtifactVersion = artifactVersion;
            EvidenceEpisode = evidenceEpisode;
        }
    }

    /// <summary>Researcher preview of initialized context. Construction has no effects on an agent or save.</summary>
    public sealed class DevelopmentalFoundation
    {
        public const int SchemaVersion = 1;
        readonly Dictionary<string, FoundationEpisode> _byId = new Dictionary<string, FoundationEpisode>(StringComparer.Ordinal);

        public string CharacterId { get; }
        public double AgeYears { get; }
        public FoundationStage Stage { get; }
        public IReadOnlyList<FoundationEpisode> Episodes { get; }
        public IReadOnlyList<FoundationCompetency> Competencies { get; }

        public DevelopmentalFoundation(string characterId, double ageYears, IEnumerable<FoundationEpisode> episodes,
            IEnumerable<FoundationCompetency> competencies)
        {
            if (string.IsNullOrWhiteSpace(characterId) || double.IsInfinity(ageYears) || double.IsNaN(ageYears) ||
                ageYears < 3)
                throw new ArgumentException("A developmental foundation needs a character and a supported age.");
            CharacterId = characterId;
            AgeYears = ageYears;
            Stage = ageYears < 13 ? FoundationStage.Childhood : ageYears < 18 ? FoundationStage.Adolescence :
                ageYears < 25 ? FoundationStage.YoungAdulthood : FoundationStage.Maturity;
            var episodeList = episodes.ToArray();
            foreach (var episode in episodeList)
            {
                if (episode == null || episode.AgeYears > ageYears || _byId.ContainsKey(episode.Id))
                    throw new ArgumentException("Episode must be unique and occur before initialization.");
                _byId.Add(episode.Id, episode);
            }
            foreach (var episode in episodeList)
            {
                foreach (string priorId in episode.Requires)
                {
                    if (priorId == null || !_byId.TryGetValue(priorId, out var prior) || prior.AgeYears >= episode.AgeYears)
                        throw new ArgumentException("An episode dependency must refer to an earlier episode.");
                }
            }
            var competencyList = competencies.ToArray();
            var usedIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var competency in competencyList)
            {
                if (competency == null || !usedIds.Add(competency.Id) || !_byId.ContainsKey(competency.EvidenceEpisode))
                    throw new ArgumentException("Competencies must be unique and reference an existing episode.");
            }
            Episodes = Array.AsReadOnly(episodeList);
            Competencies = Array.AsReadOnly(competencyList);
        }

        public FoundationSource EvidenceSource(FoundationCompetency competency) => _byId[competency.EvidenceEpisode].Source;

        /// <summary>Build a separately attributed preview using a complete, researcher-reviewed episode mapping.</summary>
        public DevelopmentalFoundation Recontextualize(string recipientId, double recipientAge,
            IReadOnlyDictionary<string, FoundationEpisode> mappedEpisodes)
        {
            if (recipientId == CharacterId || mappedEpisodes.Count != Episodes.Count)
                throw new ArgumentException("Reconstruction requires a new individual and a complete mapping.");
            var reconstructed = new List<FoundationEpisode>(Episodes.Count);
            foreach (var original in Episodes)
            {
                if (!mappedEpisodes.TryGetValue(original.Id, out var mapped) || mapped == null)
                    throw new ArgumentException("Missing reconstructed episode.");
                var dependencies = new string[original.Requires.Count];
                for (int i = 0; i < dependencies.Length; i++)
                {
                    if (!mappedEpisodes.TryGetValue(original.Requires[i], out var prior) || prior == null)
                        throw new ArgumentException("Missing reconstructed prerequisite.");
                    dependencies[i] = prior.Id;
                }
                reconstructed.Add(new FoundationEpisode(mapped.Id, mapped.AgeYears, FoundationSource.Reconstructed,
                    CharacterId + "/" + original.Id, mapped.Event, mapped.Outcome, dependencies));
            }
            // Reconstructing context does not transfer a donor's competency artifacts.
            return new DevelopmentalFoundation(recipientId, recipientAge, reconstructed,
                Array.Empty<FoundationCompetency>());
        }
    }
}
