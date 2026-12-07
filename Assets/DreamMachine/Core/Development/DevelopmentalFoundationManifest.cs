using System;
using System.Collections.Generic;
using System.Linq;
using DreamMachine.Util;

namespace DreamMachine.Development
{
    public static class DevelopmentalFoundationManifest
    {
        public static string Write(DevelopmentalFoundation foundation)
        {
            return MiniJson.Stringify(new Dictionary<string, object>
            {
                ["version"] = DevelopmentalFoundation.SchemaVersion,
                ["character"] = foundation.CharacterId,
                ["ageYears"] = foundation.AgeYears,
                ["episodes"] = foundation.Episodes.Select(episode => new Dictionary<string, object>
                {
                    ["id"] = episode.Id,
                    ["ageYears"] = episode.AgeYears,
                    ["source"] = episode.Source.ToString(),
                    ["sourceRecord"] = episode.SourceRecord,
                    ["event"] = episode.Event,
                    ["outcome"] = episode.Outcome,
                    ["requires"] = episode.Requires
                }).ToArray(),
                ["competencies"] = foundation.Competencies.Select(competency => new Dictionary<string, object>
                {
                    ["id"] = competency.Id,
                    ["domain"] = competency.Domain.ToString(),
                    ["artifactVersion"] = competency.ArtifactVersion,
                    ["evidenceEpisode"] = competency.EvidenceEpisode
                }).ToArray()
            });
        }

        public static DevelopmentalFoundation Read(string json)
        {
            var root = RequireObject(MiniJson.Parse(json));
            if (Number(root, "version") != DevelopmentalFoundation.SchemaVersion)
                throw new FormatException("Unsupported developmental foundation version.");

            var episodes = Array(root, "episodes").Select(entry =>
            {
                var row = RequireObject(entry);
                return new FoundationEpisode(Text(row, "id"), Number(row, "ageYears"),
                    Category<FoundationSource>(row, "source"), OptionalText(row, "sourceRecord"),
                    Text(row, "event"), OptionalText(row, "outcome"),
                    Array(row, "requires").Select(prior => prior as string ??
                        throw new FormatException("Prerequisite must be an episode ID.")));
            });
            var competencies = Array(root, "competencies").Select(entry =>
            {
                var row = RequireObject(entry);
                return new FoundationCompetency(Text(row, "id"), Category<FoundationDomain>(row, "domain"),
                    Text(row, "artifactVersion"), Text(row, "evidenceEpisode"));
            });
            return new DevelopmentalFoundation(Text(root, "character"), Number(root, "ageYears"), episodes, competencies);
        }

        static Dictionary<string, object> RequireObject(object value)
            => value as Dictionary<string, object> ?? throw new FormatException("Expected a manifest object.");

        static List<object> Array(Dictionary<string, object> row, string field)
            => row.TryGetValue(field, out var value) && value is List<object> rows ? rows :
                throw new FormatException("Expected array for " + field + ".");

        static double Number(Dictionary<string, object> row, string field)
            => row.TryGetValue(field, out var value) && value is double number ? number :
                throw new FormatException("Expected number for " + field + ".");

        static string Text(Dictionary<string, object> row, string field)
            => OptionalText(row, field) ?? throw new FormatException("Expected text for " + field + ".");

        static string OptionalText(Dictionary<string, object> row, string field)
        {
            if (!row.TryGetValue(field, out var value) || value == null)
                return null;
            return value as string ?? throw new FormatException("Expected text for " + field + ".");
        }

        static T Category<T>(Dictionary<string, object> row, string field) where T : struct, Enum
        {
            string name = Text(row, field);
            if (Enum.TryParse<T>(name, out var category) && category.ToString() == name &&
                Enum.IsDefined(typeof(T), category))
                return category;
            throw new FormatException("Unknown category for " + field + ".");
        }
    }
}
