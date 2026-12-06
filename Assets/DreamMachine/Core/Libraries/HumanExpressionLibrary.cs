using System;
using System.Collections.Generic;
using System.Globalization;
using DreamMachine.Util;

namespace DreamMachine.Libraries
{
    public enum ExpressionProvenance : byte
    {
        StatisticalPrior = 0,
        ExternalTestimony = 1,
        EducationalShelfText = 2,
        LocalModelSuggestion = 3,
        CulturalRule = 4
    }

    public sealed class ExpressionKnowledgeItem
    {
        public int SchemaVersion = 1;
        public string Id = "";
        public string Topic = "";
        public MediaClaim ClaimKind = MediaClaim.EstablishedKnowledge;
        public string Attribution = "";
        public ExpressionProvenance Provenance = ExpressionProvenance.StatisticalPrior;
        public float PriorProbability = 0.5f;
        public string Statement = "";
        public float Confidence = 0.5f;
        public bool LearnerVerified;

        public Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            { "schemaVersion", SchemaVersion },
            { "id", Id ?? "" },
            { "topic", Topic ?? "" },
            { "claimKind", (int)ClaimKind },
            { "attribution", Attribution ?? "" },
            { "provenance", (int)Provenance },
            { "prior", PriorProbability },
            { "statement", Statement ?? "" },
            { "confidence", Confidence },
            { "learnerVerified", LearnerVerified }
        };

        public static ExpressionKnowledgeItem FromData(Dictionary<string, object> d) => new ExpressionKnowledgeItem
        {
            SchemaVersion = d.TryGetValue("schemaVersion", out object sv) ? MiniJson.AsInt(sv) : 1,
            Id = d.TryGetValue("id", out object id) ? MiniJson.AsString(id) : "",
            Topic = d.TryGetValue("topic", out object tp) ? MiniJson.AsString(tp) : "",
            ClaimKind = d.TryGetValue("claimKind", out object ck) ? (MediaClaim)MiniJson.AsInt(ck) : MediaClaim.EstablishedKnowledge,
            Attribution = d.TryGetValue("attribution", out object at) ? MiniJson.AsString(at) : "",
            Provenance = d.TryGetValue("provenance", out object pr) ? (ExpressionProvenance)MiniJson.AsInt(pr) : ExpressionProvenance.StatisticalPrior,
            PriorProbability = d.TryGetValue("prior", out object pp) ? MiniJson.AsFloat(pp) : 0.5f,
            Statement = d.TryGetValue("statement", out object st) ? MiniJson.AsString(st) : "",
            Confidence = d.TryGetValue("confidence", out object co) ? MiniJson.AsFloat(co) : 0.5f,
            LearnerVerified = d.TryGetValue("learnerVerified", out object lv) && Convert.ToBoolean(lv, CultureInfo.InvariantCulture)
        };
    }

    public sealed class LibraryOneRetrievalEvent
    {
        public int Tick;
        public string Query = "";
        public string Topic = "";
        public string BackendUsed = "";
        public string AdapterStatus = "";
        public readonly List<string> RetrievedIds = new List<string>();
        public readonly List<string> Attributions = new List<string>();

        public Dictionary<string, object> ToData()
        {
            var rids = new List<object>(RetrievedIds.Count);
            for (int i = 0; i < RetrievedIds.Count; i++) rids.Add(RetrievedIds[i]);
            var atts = new List<object>(Attributions.Count);
            for (int i = 0; i < Attributions.Count; i++) atts.Add(Attributions[i]);
            return new Dictionary<string, object>
            {
                { "tick", Tick },
                { "query", Query ?? "" },
                { "topic", Topic ?? "" },
                { "backend", BackendUsed ?? "" },
                { "status", AdapterStatus ?? "" },
                { "ids", rids },
                { "attributions", atts }
            };
        }

        public static LibraryOneRetrievalEvent FromData(Dictionary<string, object> d)
        {
            var ev = new LibraryOneRetrievalEvent
            {
                Tick = d.TryGetValue("tick", out object t) ? MiniJson.AsInt(t) : 0,
                Query = d.TryGetValue("query", out object q) ? MiniJson.AsString(q) : "",
                Topic = d.TryGetValue("topic", out object tp) ? MiniJson.AsString(tp) : "",
                BackendUsed = d.TryGetValue("backend", out object bk) ? MiniJson.AsString(bk) : "",
                AdapterStatus = d.TryGetValue("status", out object st) ? MiniJson.AsString(st) : ""
            };
            if (d.TryGetValue("ids", out object idsObj) && idsObj != null)
            {
                foreach (object row in MiniJson.AsArray(idsObj)) ev.RetrievedIds.Add(MiniJson.AsString(row));
            }
            if (d.TryGetValue("attributions", out object attObj) && attObj != null)
            {
                foreach (object row in MiniJson.AsArray(attObj)) ev.Attributions.Add(MiniJson.AsString(row));
            }
            return ev;
        }
    }

    public interface ILocalExpressionTransport
    {
        bool IsAvailable { get; }
        string ModelVersion { get; }
        bool TrySuggestExpression(string query, string topic, out string suggestion, out float priorProbability);
    }

    /// <summary>
    /// Library I: Human Expression (Level 9).
    /// Supplies attributed knowledge, statistical control priors, and opt-in offline local model suggestions.
    /// External/model expressions are never treated as verified learner comprehension.
    /// </summary>
    public sealed class HumanExpressionLibrary
    {
        public const int CurrentSchemaVersion = 1;
        public const int MaxRetrievalHistory = 24;

        readonly List<ExpressionKnowledgeItem> _entries = new List<ExpressionKnowledgeItem>();
        readonly List<LibraryOneRetrievalEvent> _history = new List<LibraryOneRetrievalEvent>();
        readonly StatisticalLibraryOne _statisticalControl = new StatisticalLibraryOne();

        public ILocalExpressionTransport LocalTransport { get; set; }
        public string LastAdapterStatus { get; private set; } = "statistical-offline-default";
        public IReadOnlyList<ExpressionKnowledgeItem> Entries => _entries;
        public IReadOnlyList<LibraryOneRetrievalEvent> RetrievalHistory => _history;

        public HumanExpressionLibrary()
        {
            SeedBaselineExpressions();
        }

        void SeedBaselineExpressions()
        {
            RegisterExpression(new ExpressionKnowledgeItem
            {
                Id = "expr:home:Inspect",
                Topic = "household",
                ClaimKind = MediaClaim.EstablishedKnowledge,
                Attribution = "StatisticalLibraryOne:household-baseline",
                Provenance = ExpressionProvenance.StatisticalPrior,
                PriorProbability = StatisticalLibraryOne.FeaturePrior("shape:Cube"),
                Statement = "Inspecting surface markings yields low-risk perceptual evidence.",
                Confidence = 0.65f,
                LearnerVerified = false
            });
            RegisterExpression(new ExpressionKnowledgeItem
            {
                Id = "expr:home:Open",
                Topic = "household",
                ClaimKind = MediaClaim.EstablishedKnowledge,
                Attribution = "StatisticalLibraryOne:household-baseline",
                Provenance = ExpressionProvenance.StatisticalPrior,
                PriorProbability = StatisticalLibraryOne.FeaturePrior("mark:Spot"),
                Statement = "Opening closed containers can reveal occluded contents.",
                Confidence = 0.60f,
                LearnerVerified = false
            });
            RegisterExpression(new ExpressionKnowledgeItem
            {
                Id = "expr:home:Sort",
                Topic = "household",
                ClaimKind = MediaClaim.EstablishedKnowledge,
                Attribution = "StatisticalLibraryOne:household-baseline",
                Provenance = ExpressionProvenance.StatisticalPrior,
                PriorProbability = StatisticalLibraryOne.FeaturePrior("shape:Cube"),
                Statement = "Checking visible cue and orientation helps match shape sockets.",
                Confidence = 0.70f,
                LearnerVerified = false
            });
            RegisterExpression(new ExpressionKnowledgeItem
            {
                Id = "expr:shelf:light-lesson",
                Topic = "containers",
                ClaimKind = MediaClaim.FactualClaim,
                Attribution = "Project Dreamer EducationalShelf",
                Provenance = ExpressionProvenance.EducationalShelfText,
                PriorProbability = 0.62f,
                Statement = "An opaque cover blocks light from an object even while the object stays inside.",
                Confidence = 0.60f,
                LearnerVerified = false
            });
        }

        public void RegisterExpression(ExpressionKnowledgeItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.Id)) return;
            for (int i = 0; i < _entries.Count; i++)
            {
                if (string.Equals(_entries[i].Id, item.Id, StringComparison.Ordinal))
                {
                    _entries[i] = item;
                    return;
                }
            }
            _entries.Add(item);
        }

        public ExpressionKnowledgeItem FindById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < _entries.Count; i++)
            {
                if (string.Equals(_entries[i].Id, id, StringComparison.Ordinal)) return _entries[i];
            }
            return null;
        }

        public List<ExpressionKnowledgeItem> Retrieve(
            int tick,
            string query,
            string topic,
            bool allowLocalModel,
            int maxResults = 4)
        {
            var matches = new List<ExpressionKnowledgeItem>();
            string q = query ?? "";
            string tp = topic ?? "";

            for (int i = 0; i < _entries.Count; i++)
            {
                var item = _entries[i];
                bool hit = (!string.IsNullOrEmpty(tp) && string.Equals(item.Topic, tp, StringComparison.OrdinalIgnoreCase)) ||
                           (!string.IsNullOrEmpty(q) && (item.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                         item.Statement.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                         item.Topic.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0));
                if (hit) matches.Add(item);
            }

            if (matches.Count == 0 && _entries.Count > 0)
            {
                // Provide deterministic statistical fallback without pretending domain comprehension.
                matches.Add(new ExpressionKnowledgeItem
                {
                    Id = "expr:stat:" + (string.IsNullOrEmpty(q) ? "general" : q),
                    Topic = string.IsNullOrEmpty(tp) ? "general" : tp,
                    ClaimKind = MediaClaim.Speculation,
                    Attribution = _statisticalControl.Name,
                    Provenance = ExpressionProvenance.StatisticalPrior,
                    PriorProbability = StatisticalLibraryOne.FeaturePrior(q),
                    Statement = "Statistical baseline prior for query '" + q + "'.",
                    Confidence = 0.45f,
                    LearnerVerified = false
                });
            }

            string backend = _statisticalControl.Name;
            string status = "offline-statistical-fallback";
            if (allowLocalModel)
            {
                if (LocalTransport != null && LocalTransport.IsAvailable &&
                    LocalTransport.TrySuggestExpression(q, tp, out string suggestion, out float suggestedPrior))
                {
                    backend = "local-llm:" + (LocalTransport.ModelVersion ?? "offline");
                    status = "local-model-suggestion";
                    var modelItem = new ExpressionKnowledgeItem
                    {
                        Id = "expr:llm:" + tick.ToString(CultureInfo.InvariantCulture) + ":" + LibraryTwo.StableHash(q).ToString("x8", CultureInfo.InvariantCulture),
                        Topic = string.IsNullOrEmpty(tp) ? "general" : tp,
                        ClaimKind = MediaClaim.Speculation,
                        Attribution = backend + " (unverified-suggestion)",
                        Provenance = ExpressionProvenance.LocalModelSuggestion,
                        PriorProbability = Math.Clamp(suggestedPrior, 0.05f, 0.95f),
                        Statement = suggestion ?? "",
                        Confidence = 0.35f,
                        LearnerVerified = false
                    };
                    RegisterExpression(modelItem);
                    matches.Insert(0, modelItem);
                }
                else
                {
                    status = LocalTransport == null ? "unavailable-backend:no-transport" : "unavailable-backend:offline";
                }
            }

            LastAdapterStatus = status;
            if (matches.Count > maxResults) matches.RemoveRange(maxResults, matches.Count - maxResults);

            var ev = new LibraryOneRetrievalEvent
            {
                Tick = tick,
                Query = q,
                Topic = tp,
                BackendUsed = backend,
                AdapterStatus = status
            };
            for (int i = 0; i < matches.Count; i++)
            {
                ev.RetrievedIds.Add(matches[i].Id);
                ev.Attributions.Add(matches[i].Attribution);
            }
            if (_history.Count >= MaxRetrievalHistory) _history.RemoveAt(0);
            _history.Add(ev);
            return matches;
        }

        public Dictionary<string, object> ToData()
        {
            var items = new List<object>(_entries.Count);
            for (int i = 0; i < _entries.Count; i++) items.Add(_entries[i].ToData());
            var hist = new List<object>(_history.Count);
            for (int i = 0; i < _history.Count; i++) hist.Add(_history[i].ToData());
            return new Dictionary<string, object>
            {
                { "schemaVersion", CurrentSchemaVersion },
                { "adapterStatus", LastAdapterStatus ?? "" },
                { "entries", items },
                { "history", hist }
            };
        }

        public static HumanExpressionLibrary FromData(Dictionary<string, object> data)
        {
            var lib = new HumanExpressionLibrary();
            if (data == null) return lib;
            lib.LastAdapterStatus = data.TryGetValue("adapterStatus", out object st) ? MiniJson.AsString(st) : "offline-statistical-fallback";
            if (data.TryGetValue("entries", out object entObj) && entObj != null)
            {
                foreach (object row in MiniJson.AsArray(entObj))
                    lib.RegisterExpression(ExpressionKnowledgeItem.FromData(MiniJson.AsObject(row)));
            }
            if (data.TryGetValue("history", out object hObj) && hObj != null)
            {
                var rows = MiniJson.AsArray(hObj);
                int start = rows.Count > MaxRetrievalHistory ? rows.Count - MaxRetrievalHistory : 0;
                for (int i = start; i < rows.Count; i++)
                    lib._history.Add(LibraryOneRetrievalEvent.FromData(MiniJson.AsObject(rows[i])));
            }
            return lib;
        }
    }
}
