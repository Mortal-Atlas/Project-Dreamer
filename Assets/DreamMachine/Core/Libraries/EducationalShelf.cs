using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using DreamMachine.Util;

namespace DreamMachine.Libraries
{
    public enum EducationalMedium { Book, Image, Music, Audio, Movie, Lesson }
    public enum MediaClaim
    {
        Fiction, FactualClaim, Opinion, EmpiricalEvidence, EstablishedKnowledge,
        Speculation, DisputedClaim, FaithPerspective
    }

    public sealed class EducationalItem
    {
        public string Id { get; }
        public string Title { get; }
        public EducationalMedium Medium { get; }
        public MediaClaim Claim { get; }
        public string Topic { get; }
        public string Excerpt { get; }
        public string Rights { get; }
        public string Attribution { get; }
        public string LocalPath { get; }
        public string Digest { get; }
        public bool HasPresentation => LocalPath != null || Medium == EducationalMedium.Book || Medium == EducationalMedium.Lesson;

        public bool VerifyFile()
        {
            if (LocalPath == null) return false;
            var file = new FileInfo(LocalPath);
            if (!file.Exists || file.Length == 0 || file.Length > 64 * 1024 * 1024 ||
                (file.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            using var stream = file.OpenRead();
            using var hash = SHA256.Create();
            string digest = BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "");
            return string.Equals(Digest, digest, StringComparison.OrdinalIgnoreCase);
        }

        internal EducationalItem(string id, string title, EducationalMedium medium, MediaClaim claim, string topic,
            string excerpt, string rights, string localPath = null, string digest = null, string attribution = null)
        {
            Id = id; Title = title; Medium = medium; Claim = claim; Topic = topic; Excerpt = excerpt;
            Rights = rights; LocalPath = localPath; Digest = digest;
            Attribution = attribution ?? (localPath == null ? "Project Dreamer" : "unspecified");
        }
    }

    /// <summary>The local Library I shelf. A media excerpt and the underlying sensory file remain separate.</summary>
    public sealed class EducationalShelf
    {
        readonly List<EducationalItem> _items = new List<EducationalItem>();
        public IReadOnlyList<EducationalItem> Items => _items;
        static readonly EducationalItem[] BuiltIn =
        {
            new EducationalItem("boat-story", "The boat in two boxes", EducationalMedium.Book, MediaClaim.Fiction,
                "containers", "Mira hid a paper boat in one box. The boat was gone when she opened it again.", "Original Project Dreamer text"),
            new EducationalItem("light-lesson", "What a cover hides", EducationalMedium.Lesson, MediaClaim.FactualClaim,
                "containers", "An opaque cover blocks the light from an object. The object can still be there.", "Original Project Dreamer text"),
            new EducationalItem("patterns-note", "My favorite pattern", EducationalMedium.Book, MediaClaim.Opinion,
                "patterns", "I like alternating shapes because I find their rhythm pleasing.", "Original Project Dreamer text")
        };

        public EducationalShelf() => _items.AddRange(BuiltIn);

        public EducationalItem Find(string id)
        {
            foreach (var item in _items)
                if (item.Id == id) return item;
            return null;
        }

        public int ReadLocalCatalog(string directory)
        {
            var manifest = new FileInfo(Path.Combine(directory, "catalog.json"));
            if (!manifest.Exists) return 0;
            if (manifest.Length > 64 * 1024 || (manifest.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("The local shelf catalog must be a regular file under 64 KiB.");
            var root = MiniJson.AsObject(MiniJson.Parse(File.ReadAllText(manifest.FullName)));
            int admitted = 0;
            foreach (var raw in MiniJson.AsArray(root["items"]))
            {
                var row = MiniJson.AsObject(raw);
                string Field(string name) => row.TryGetValue(name, out var value) ? MiniJson.AsString(value) : "";
                if (!Enum.TryParse(Field("medium"), true, out EducationalMedium medium) ||
                    !Enum.TryParse(Field("claim"), true, out MediaClaim claim)) continue;
                if (TryAdmitLocal(directory, Field("id"), Field("file"), Field("title"), medium, claim,
                    Field("topic"), Field("excerpt"), Field("rights"), Field("sha256"), Field("attribution"))) admitted++;
            }
            return admitted;
        }

        public bool TryAdmitLocal(string directory, string id, string file, string title,
            EducationalMedium medium, MediaClaim claim, string topic, string excerpt, string rights, string sha256) =>
            TryAdmitLocal(directory, id, file, title, medium, claim, topic, excerpt, rights, sha256, attribution: null);

        public bool TryAdmitLocal(string directory, string id, string file, string title,
            EducationalMedium medium, MediaClaim claim, string topic, string excerpt,
            string rights, string sha256, string attribution)
        {
            if (_items.Count >= 24 || string.IsNullOrWhiteSpace(id) || id.Length > 48 || Find(id) != null ||
                string.IsNullOrWhiteSpace(file) || Path.GetFileName(file) != file ||
                file.IndexOf(':') >= 0 || file.IndexOf('/') >= 0 || file.IndexOf('\\') >= 0 ||
                string.IsNullOrWhiteSpace(title) || title.Length > 100 ||
                string.IsNullOrWhiteSpace(rights) || rights.Length > 160 || sha256?.Length != 64 ||
                topic?.Length > 48 || excerpt?.Length > 1200 || attribution?.Length > 120 ||
                (uint)medium > (uint)EducationalMedium.Lesson || !Enum.IsDefined(typeof(MediaClaim), claim))
                return false;
            if (attribution != null)
                foreach (char c in attribution)
                    if (char.IsControl(c) || c == ';') return false;
            foreach (char c in id)
                if (!(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '-') return false;
            string extension = Path.GetExtension(file).ToLowerInvariant();
            bool supported = medium switch
            {
                EducationalMedium.Book or EducationalMedium.Lesson => extension == ".txt",
                EducationalMedium.Image => extension == ".png" || extension == ".jpg" || extension == ".jpeg",
                EducationalMedium.Music or EducationalMedium.Audio => extension == ".wav" || extension == ".ogg" || extension == ".mp3",
                EducationalMedium.Movie => extension == ".mp4" || extension == ".webm",
                _ => false
            };
            if (!supported || !Directory.Exists(directory)) return false;
            string path = Path.Combine(Path.GetFullPath(directory), file);
            var info = new FileInfo(path);
            if (!info.Exists || info.Length == 0 || info.Length > 64 * 1024 * 1024 ||
                (info.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            var item = new EducationalItem(id, title, medium, claim, topic ?? "", excerpt ?? "", rights, path, sha256, string.IsNullOrWhiteSpace(attribution) ? null : attribution.Trim());
            if (!item.VerifyFile()) return false;
            _items.Add(item);
            return true;
        }
    }

    public sealed class CulturalStudy
    {
        string _pending = "", _lastItem = "", _lastExposure = "";
        string _requestedPresentation = "";
        int _requestedAt;
        int _next, _lastDay = -1, _recalledDay = -1;
        int _questionTick = -1, _questionSequence;
        string _questionTopic = "";
        public string LatestItem => _lastItem;
        public string LatestExposure => _lastExposure;
        public string PendingItem => _pending;
        public string TakePresentationRequest(int tick)
        {
            string requested = _requestedPresentation;
            _requestedPresentation = "";
            return tick - _requestedAt <= 200 ? requested : "";
        }
        internal string QuestionTopic => _questionTopic;
        internal bool QuestionWasEmitted => _questionSequence > 0;

        internal void AwaitReply(int tick, int sequence, string topic)
        {
            _questionTick = tick;
            _questionSequence = sequence;
            _questionTopic = topic;
        }

        internal bool WaitingForReply(int tick)
        {
            if (_questionTick < 0) return false;
            if (tick - _questionTick <= 100) return true;
            _questionTick = -1;
            return false;
        }

        internal (int Tick, int Sequence, string Topic) Answered()
        {
            int tick = _questionTick;
            _questionTick = -1;
            return (tick, _questionSequence, _questionTopic);
        }

        internal bool SelectOrRead(EducationalShelf shelf, LibraryThree history, int tick, int day, float energy,
            float curiosity, int seed, string context, out EducationalItem read, bool presentable = false)
        {
            read = null;
            if (tick < _next) return false;
            if (_pending.Length > 0)
            {
                var item = shelf.Find(_pending);
                _pending = "";
                _next = tick + 250;
                if (item == null || energy < .33f || curiosity < .2f)
                {
                    if (item != null)
                        history.AppendExperience($"shelf:declined:{tick}", item.Title, $"catalog={item.Id}",
                            .6f, tick, "library-i-excerpt-declined");
                    return false;
                }
                _lastItem = item.Id;
                if (presentable && item.HasPresentation)
                {
                    _requestedPresentation = item.Id;
                    _requestedAt = tick;
                }
                if (item.Excerpt.Length == 0) return true;
                _lastExposure = $"shelf:read:{tick}";
                _lastDay = day;
                history.AppendExperience(_lastExposure, item.Excerpt,
                    $"catalog={item.Id}; kind={item.Claim}; medium={item.Medium}; topic={item.Topic}; digest={item.Digest ?? "built-in"}; attribution={item.Attribution}; claimSource=catalog-declaration",
                    .6f, tick, "library-i-excerpt-exposure");
                if (context == item.Topic)
                    history.NoteIdea($"hyp:{_lastExposure}", $"Could the passage about {item.Topic} relate to my attempt?",
                        .2f, tick, "media-interpretation-unverified");
                read = item;
                return true;
            }
            if (_lastDay >= 0 && _recalledDay != day && energy >= .4f && curiosity >= .32f)
            {
                BeliefRecord recalled = null;
                int dawn = (int)Math.Round(day * Sim.WorldSimulation.DayLength / Sim.WorldSimulation.Dt);
                int bestRecall = -1;
                foreach (var entry in history.Beliefs.Values)
                {
                    if (entry.Source != "library-i-excerpt-exposure") continue;
                    var source = entry.Appendices[0];
                    if (source.Timestamp >= dawn) continue;
                    bool related = context.Length > 0 && source.Evidence.IndexOf($"; topic={context};", StringComparison.Ordinal) >= 0;
                    int score = source.Timestamp + (related ? dawn : 0);
                    if (score <= bestRecall) continue;
                    recalled = entry; bestRecall = score;
                }
                _recalledDay = day;
                if (recalled != null)
                    history.AppendExperience($"shelf:recall:{tick}", "Recalled an earlier shelf passage",
                        $"exposure={recalled.Id}; context={context}; retrieval=shelf-choice",
                        .45f, tick, "recalled-media-excerpt");
            }
            if (energy < .4f || curiosity < .32f) return false;
            EducationalItem selected = null;
            int best = int.MinValue;
            for (int i = 0; i < shelf.Items.Count; i++)
            {
                var item = shelf.Items[i];
                if (item.Excerpt.Length == 0 && (!presentable || !item.HasPresentation)) continue;
                int score = ((seed + tick / 250 + 3 * i) & 7) - (item.Id == _lastItem ? 6 : 0) +
                    (item.Topic == context ? 5 : 0);
                if (score <= best) continue;
                selected = item; best = score;
            }
            if (selected == null) return false;
            _pending = selected.Id;
            _next = tick + 12;
            history.AppendExperience($"shelf:opened:{tick}", selected.Title, $"catalog={selected.Id}",
                .6f, tick, "library-i-excerpt-selection");
            return true;
        }

        internal Dictionary<string, object> ToData() => new Dictionary<string, object>
        {
            ["pending"] = _pending, ["item"] = _lastItem, ["exposure"] = _lastExposure, ["next"] = _next,
            ["day"] = _lastDay, ["recall"] = _recalledDay, ["questionTick"] = _questionTick,
            ["questionSequence"] = _questionSequence, ["questionTopic"] = _questionTopic,
            ["presentation"] = _requestedPresentation, ["requestedAt"] = _requestedAt
        };

        internal static CulturalStudy FromData(Dictionary<string, object> data) => new CulturalStudy
        {
            _pending = MiniJson.AsString(data["pending"]), _lastItem = MiniJson.AsString(data["item"]),
            _lastExposure = MiniJson.AsString(data["exposure"]), _next = MiniJson.AsInt(data["next"]),
            _lastDay = MiniJson.AsInt(data["day"]), _recalledDay = MiniJson.AsInt(data["recall"]),
            _questionTick = data.TryGetValue("questionTick", out var tick) ? MiniJson.AsInt(tick) : -1,
            _questionSequence = data.TryGetValue("questionSequence", out var sequence) ? MiniJson.AsInt(sequence) : 0,
            _questionTopic = data.TryGetValue("questionTopic", out var topic) ? MiniJson.AsString(topic) : "",
            _requestedPresentation = data.TryGetValue("presentation", out var requested) ? MiniJson.AsString(requested) : "",
            _requestedAt = data.TryGetValue("requestedAt", out var time) ? MiniJson.AsInt(time) : 0
        };
    }
}
