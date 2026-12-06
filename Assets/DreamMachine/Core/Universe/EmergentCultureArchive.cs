using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DreamMachine.Util;

namespace DreamMachine.Universe
{
    public enum CulturalDomain : byte
    {
        Music = 0,
        Dance = 1,
        Drawing = 2,
        Painting = 3,
        Theater = 4,
        Storytelling = 5,
        Poetry = 6,
        Literature = 7,
        Craftsmanship = 8,
        Architecture = 9,
        Gardening = 10,
        ScientificDiscovery = 11,
        Philosophy = 12,
        Invention = 13
    }

    public sealed class CulturalArtifact
    {
        public string ArtifactId = "";
        public CulturalDomain Domain = CulturalDomain.Music;
        public string Title = "";
        public string ContentSummary = "";
        public List<string> AuthorAgentIds = new List<string>();
        public List<string> ParentArtifactIds = new List<string>();
        public int Generation;
        public int Year;
        public long CreatedTimestampMs;
        public int ExecutedActionId;
        public int VoluntaryListens;
        public int VoluntaryParticipations;
        public int VoluntaryShares;
        public int Rejections;
        public int Revisions;
        public List<string> EngagedAgentLog = new List<string>();

        public int EngagementScore => VoluntaryListens + VoluntaryParticipations * 3 + VoluntaryShares * 2;

        public CulturalArtifact Clone()
        {
            return new CulturalArtifact
            {
                ArtifactId = ArtifactId ?? "",
                Domain = Domain,
                Title = Title ?? "",
                ContentSummary = ContentSummary ?? "",
                AuthorAgentIds = new List<string>(AuthorAgentIds),
                ParentArtifactIds = new List<string>(ParentArtifactIds),
                Generation = Generation,
                Year = Year,
                CreatedTimestampMs = CreatedTimestampMs,
                ExecutedActionId = ExecutedActionId,
                VoluntaryListens = VoluntaryListens,
                VoluntaryParticipations = VoluntaryParticipations,
                VoluntaryShares = VoluntaryShares,
                Rejections = Rejections,
                Revisions = Revisions,
                EngagedAgentLog = new List<string>(EngagedAgentLog)
            };
        }

        public Dictionary<string, object> ToData()
        {
            return new Dictionary<string, object>
            {
                { "artifactId", ArtifactId ?? "" },
                { "domain", (int)Domain },
                { "title", Title ?? "" },
                { "summary", ContentSummary ?? "" },
                { "authors", AuthorAgentIds.Select(a => (object)a).ToList() },
                { "parents", ParentArtifactIds.Select(p => (object)p).ToList() },
                { "generation", Generation },
                { "year", Year },
                { "createdMs", CreatedTimestampMs },
                { "executedActionId", ExecutedActionId },
                { "listens", VoluntaryListens },
                { "participations", VoluntaryParticipations },
                { "shares", VoluntaryShares },
                { "rejections", Rejections },
                { "revisions", Revisions },
                { "engagedLog", EngagedAgentLog.Select(e => (object)e).ToList() }
            };
        }

        public static CulturalArtifact FromData(Dictionary<string, object> d)
        {
            var art = new CulturalArtifact
            {
                ArtifactId = d.TryGetValue("artifactId", out object id) ? MiniJson.AsString(id) : "",
                Domain = d.TryGetValue("domain", out object dm) ? (CulturalDomain)MiniJson.AsInt(dm) : CulturalDomain.Music,
                Title = d.TryGetValue("title", out object tl) ? MiniJson.AsString(tl) : "",
                ContentSummary = d.TryGetValue("summary", out object sm) ? MiniJson.AsString(sm) : "",
                Generation = d.TryGetValue("generation", out object gn) ? MiniJson.AsInt(gn) : 0,
                Year = d.TryGetValue("year", out object yr) ? MiniJson.AsInt(yr) : 0,
                CreatedTimestampMs = d.TryGetValue("createdMs", out object cm) ? Convert.ToInt64(cm, CultureInfo.InvariantCulture) : 0L,
                ExecutedActionId = d.TryGetValue("executedActionId", out object ea) ? MiniJson.AsInt(ea) : 0,
                VoluntaryListens = d.TryGetValue("listens", out object ls) ? MiniJson.AsInt(ls) : 0,
                VoluntaryParticipations = d.TryGetValue("participations", out object pt) ? MiniJson.AsInt(pt) : 0,
                VoluntaryShares = d.TryGetValue("shares", out object sh) ? MiniJson.AsInt(sh) : 0,
                Rejections = d.TryGetValue("rejections", out object rj) ? MiniJson.AsInt(rj) : 0,
                Revisions = d.TryGetValue("revisions", out object rv) ? MiniJson.AsInt(rv) : 0
            };
            if (d.TryGetValue("authors", out object au) && au != null)
                foreach (object r in MiniJson.AsArray(au)) art.AuthorAgentIds.Add(MiniJson.AsString(r));
            if (d.TryGetValue("parents", out object pr) && pr != null)
                foreach (object r in MiniJson.AsArray(pr)) art.ParentArtifactIds.Add(MiniJson.AsString(r));
            if (d.TryGetValue("engagedLog", out object el) && el != null)
                foreach (object r in MiniJson.AsArray(el)) art.EngagedAgentLog.Add(MiniJson.AsString(r));
            return art;
        }
    }

    /// <summary>
    /// Historical emergent cultural archive outside Libraries I-III.
    /// Requires actual executed actions (never fabricated text) and computes annual Top 100
    /// rankings strictly from recorded voluntary participation, listening, and sharing.
    /// </summary>
    public sealed class CulturalArchive
    {
        public Dictionary<string, CulturalArtifact> Artifacts { get; } =
            new Dictionary<string, CulturalArtifact>(StringComparer.OrdinalIgnoreCase);

        public CulturalArtifact PublishExecutedArtifact(
            string artifactId,
            CulturalDomain domain,
            string title,
            string contentSummary,
            IEnumerable<string> authors,
            int executedActionId,
            int generation,
            int year,
            long timestampMs,
            IEnumerable<string> parentArtifactIds = null)
        {
            if (string.IsNullOrWhiteSpace(artifactId))
                throw new ArgumentException("Artifact id is required.", nameof(artifactId));
            if (executedActionId <= 0)
                throw new InvalidOperationException("Cultural emergence requires a genuine ExecutedActionId (> 0).");

            var authorList = authors != null ? authors.Where(a => !string.IsNullOrWhiteSpace(a)).Distinct(StringComparer.Ordinal).ToList() : new List<string>();
            if (authorList.Count == 0)
                throw new ArgumentException("At least one author agent id is required.", nameof(authors));

            var art = new CulturalArtifact
            {
                ArtifactId = artifactId,
                Domain = domain,
                Title = title ?? "",
                ContentSummary = contentSummary ?? "",
                AuthorAgentIds = authorList,
                ParentArtifactIds = parentArtifactIds != null ? parentArtifactIds.Where(p => !string.IsNullOrWhiteSpace(p)).ToList() : new List<string>(),
                Generation = generation,
                Year = year,
                CreatedTimestampMs = timestampMs,
                ExecutedActionId = executedActionId
            };
            Artifacts[artifactId] = art;
            return art;
        }

        public bool RecordVoluntaryEngagement(
            string artifactId,
            string agentId,
            bool listened,
            bool participated,
            bool shared,
            bool rejected)
        {
            if (!Artifacts.TryGetValue(artifactId, out CulturalArtifact art)) return false;
            if (listened) art.VoluntaryListens++;
            if (participated) art.VoluntaryParticipations++;
            if (shared) art.VoluntaryShares++;
            if (rejected) art.Rejections++;
            art.EngagedAgentLog.Add($"{agentId}:L{(listened ? 1 : 0)}P{(participated ? 1 : 0)}S{(shared ? 1 : 0)}R{(rejected ? 1 : 0)}");
            if (art.EngagedAgentLog.Count > 128) art.EngagedAgentLog.RemoveAt(0);
            return true;
        }

        public CulturalArtifact ReinterpretArtifact(
            string newArtifactId,
            string parentArtifactId,
            string authorId,
            string newTitle,
            string revisedSummary,
            int executedActionId,
            int generation,
            int year,
            long timestampMs)
        {
            if (!Artifacts.TryGetValue(parentArtifactId, out CulturalArtifact parent))
                throw new KeyNotFoundException("Parent artifact not found: " + parentArtifactId);
            parent.Revisions++;
            return PublishExecutedArtifact(
                newArtifactId,
                parent.Domain,
                newTitle,
                revisedSummary,
                new[] { authorId },
                executedActionId,
                generation,
                year,
                timestampMs,
                new[] { parentArtifactId });
        }

        public List<CulturalArtifact> ComputeAnnualTopRankings(CulturalDomain domain, int year, int maxResults = 100)
        {
            return Artifacts.Values
                .Where(a => a.Domain == domain && a.Year == year && a.EngagementScore > 0)
                .OrderByDescending(a => a.EngagementScore)
                .ThenBy(a => a.CreatedTimestampMs)
                .ThenBy(a => a.ArtifactId, StringComparer.Ordinal)
                .Take(Math.Clamp(maxResults, 1, 100))
                .ToList();
        }

        public CulturalArchive CaptureReadOnlySnapshot()
        {
            var copy = new CulturalArchive();
            foreach (KeyValuePair<string, CulturalArtifact> kv in Artifacts)
                copy.Artifacts[kv.Key] = kv.Value.Clone();
            return copy;
        }

        public Dictionary<string, object> ToData()
        {
            return new Dictionary<string, object>
            {
                { "artifacts", Artifacts.Values.Select(a => (object)a.ToData()).ToList() }
            };
        }

        public static CulturalArchive FromData(Dictionary<string, object> d)
        {
            var archive = new CulturalArchive();
            if (d != null && d.TryGetValue("artifacts", out object raw) && raw != null)
            {
                foreach (object row in MiniJson.AsArray(raw))
                {
                    CulturalArtifact a = CulturalArtifact.FromData(MiniJson.AsObject(row));
                    if (!string.IsNullOrEmpty(a.ArtifactId))
                        archive.Artifacts[a.ArtifactId] = a;
                }
            }
            return archive;
        }
    }
}
