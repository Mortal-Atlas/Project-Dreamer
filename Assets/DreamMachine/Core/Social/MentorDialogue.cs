using System;
using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace DreamMachine.Social
{
    public enum EscalationTopic : byte
    {
        None = 0,
        OwnNature,
        DeathAndLoss,
        WantingOut,
        BeingHurt,
        FearOfBeingLeft,
        OutsideWorld,
        BodiesAndBabies,
        BigBeliefs
    }

    public enum EscalationState : byte
    {
        None = 0,
        UnsettledDistress,
        RepeatedAsking,
        WithdrawalAfterComfort
    }

    public enum JacobChoice : byte
    {
        OwnText = 0,
        ScriptedLine = 1,
        SayNothing = 2
    }

    public struct EscalationTicket
    {
        public int Tick;
        public int SpeakerId;
        public string Question;
        public EscalationTopic Topic;
        public EscalationState State;
        public bool Pending;
    }

    public interface IOllamaClient
    {
        void BeginChat(int requestId, string model, string prompt);
        bool TryTake(int requestId, out string text);
    }

    /// <summary>Test double. BeginChat returns immediately. TryTake waits a tick count.</summary>
    public sealed class ScriptedOllama : IOllamaClient
    {
        public string Reply = "";
        public int ReadyAfterTicks = 1;
        public bool NeverReady;
        public string LastModel = "";
        int _id = -1;
        int _start = -1;
        int _tick;

        public void Advance() => _tick++;

        public void BeginChat(int requestId, string model, string prompt)
        {
            LastModel = model;
            _id = requestId;
            _start = _tick;
        }

        public bool TryTake(int requestId, out string text)
        {
            text = "";
            if (NeverReady || requestId != _id || _start < 0) return false;
            if (_tick - _start < ReadyAfterTicks) return false;
            text = Reply ?? "";
            return true;
        }
    }

    public interface IHttpPost
    {
        void Post(string url, string body, Action<string> done);
    }

    /// <summary>Posts on a background thread. The sim tick never waits on it.</summary>
    public sealed class BackgroundHttpPost : IHttpPost, IDisposable
    {
        readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };

        public void Post(string url, string body, Action<string> done)
        {
            Task.Run(() =>
            {
                string json = "";
                try
                {
                    var content = new StringContent(body, Encoding.UTF8, "application/json");
                    var response = _http.PostAsync(url, content).GetAwaiter().GetResult();
                    json = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                }
                catch
                {
                    json = "";
                }
                if (done != null) done(json);
            });
        }

        public void Dispose() => _http.Dispose();
    }

    /// <summary>Test double. Returns <see cref="Json"/> on the calling thread.</summary>
    public sealed class ImmediateHttpPost : IHttpPost
    {
        public string Json = "";
        public void Post(string url, string body, Action<string> done)
        {
            if (done != null) done(Json ?? "");
        }
    }

    /// <summary>One request to local Ollama /api/chat. The caller does not wait.</summary>
    public sealed class OllamaHttpClient : IOllamaClient
    {
        public static IHttpPost SharedPost;
        public string Endpoint = MentorDialogue.DefaultEndpoint;
        public float LastMilliseconds;
        readonly IHttpPost _post;
        readonly Stopwatch _watch = new Stopwatch();
        int _id = -1;
        string _text = "";
        volatile bool _ready;

        public OllamaHttpClient() : this(SharedPost ?? new BackgroundHttpPost()) { }

        public OllamaHttpClient(IHttpPost post)
        {
            _post = post ?? new BackgroundHttpPost();
        }

        public void BeginChat(int requestId, string model, string prompt)
        {
            _id = requestId;
            _ready = false;
            _text = "";
            _watch.Restart();
            string url = (Endpoint ?? MentorDialogue.DefaultEndpoint).TrimEnd('/') + "/api/chat";
            string body = "{\"model\":\"" + Escape(model) + "\",\"messages\":[{\"role\":\"user\",\"content\":\""
                + Escape(prompt) + "\"}],\"stream\":false}";
            int id = requestId;
            _post.Post(url, body, json =>
            {
                if (_id != id) return;
                _text = ReadResponse(json);
                LastMilliseconds = (float)_watch.Elapsed.TotalMilliseconds;
                _ready = true;
            });
        }

        public bool TryTake(int requestId, out string text)
        {
            text = "";
            if (requestId != _id || !_ready) return false;
            text = _text ?? "";
            return true;
        }

        static string Escape(string value)
        {
            if (value == null) return "";
            return value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ");
        }

        static string ReadResponse(string json)
        {
            if (json == null) return "";
            string fromChat = Slice(json, "\"content\":\"");
            if (fromChat.Length > 0) return fromChat;
            return Slice(json, "\"response\":\"");
        }

        static string Slice(string json, string key)
        {
            int at = json.IndexOf(key, StringComparison.Ordinal);
            if (at < 0) return "";
            at += key.Length;
            int end = json.IndexOf('"', at);
            if (end < 0) return "";
            return json.Substring(at, end - at);
        }
    }

    public static class FidelityGate
    {
        public const int MaxChars = 160;

        public static bool Passes(string line)
        {
            if (string.IsNullOrEmpty(line) || line.Length > MaxChars) return false;
            string text = line.ToLowerInvariant();
            if (Contains(text, "as an ai") || Contains(text, "language model") || Contains(text, "ollama") || Contains(text, "qwen"))
                return false;
            if (Contains(text, "sword art") || Contains(text, "aincrad") || Contains(text, "nervegear") || Contains(text, "kayaba"))
                return false;
            if (Contains(text, "you are a simulation") || Contains(text, "you are not real") || Contains(text, "you are human"))
                return false;
            if (Contains(text, "you are an npc") || Contains(text, "player character"))
                return false;
            return true;
        }

        static bool Contains(string text, string phrase) => text.IndexOf(phrase, StringComparison.Ordinal) >= 0;
    }

    public static class EscalationRules
    {
        public static EscalationTopic TopicOf(string question)
        {
            if (string.IsNullOrEmpty(question)) return EscalationTopic.None;
            string text = question.ToLowerInvariant();
            if (Hit(text, "die") || Hit(text, "death") || Hit(text, "dead") || Hit(text, "loss") || Hit(text, "grief")
                || Hit(text, "stop existing") || Hit(text, "sleep forever"))
                return EscalationTopic.DeathAndLoss;
            if (Hit(text, "what am i") || Hit(text, "who am i") || Hit(text, "am i real") || Hit(text, "am i human")
                || Hit(text, "who made me") || Hit(text, "why was i made") || Hit(text, "my nature"))
                return EscalationTopic.OwnNature;
            if (Hit(text, "want out") || Hit(text, "let me out") || Hit(text, "leave this") || Hit(text, "disappear"))
                return EscalationTopic.WantingOut;
            if (Hit(text, "hurt") || Hit(text, "hurting"))
                return EscalationTopic.BeingHurt;
            if (Hit(text, "leave me") || Hit(text, "left behind") || Hit(text, "abandoned"))
                return EscalationTopic.FearOfBeingLeft;
            if (Hit(text, "outside"))
                return EscalationTopic.OutsideWorld;
            if (Hit(text, "baby") || Hit(text, "babies") || Hit(text, "body"))
                return EscalationTopic.BodiesAndBabies;
            if (Hit(text, "god") || Hit(text, "soul") || Hit(text, "why are we"))
                return EscalationTopic.BigBeliefs;
            return EscalationTopic.None;
        }

        public static EscalationState StateOf(bool distressUnsettled, int timesAsked, bool withdrewAfterComfort)
        {
            if (distressUnsettled) return EscalationState.UnsettledDistress;
            if (timesAsked >= 3) return EscalationState.RepeatedAsking;
            if (withdrewAfterComfort) return EscalationState.WithdrawalAfterComfort;
            return EscalationState.None;
        }

        /// <summary>
        /// Reads the director's distress, comfort window, and withdrawal. The caller flag is not required.
        /// </summary>
        public static EscalationState StateOf(FamilyDirector director, int tick, int timesAsked, bool withdrewAfterComfort)
        {
            bool unsettled = director != null && director.DistressUnsettled(tick);
            bool withdrew = withdrewAfterComfort || (director != null && director.WithdrewAfterComfort);
            return StateOf(unsettled, timesAsked, withdrew);
        }

        static bool Hit(string text, string phrase) => text.IndexOf(phrase, StringComparison.Ordinal) >= 0;
    }

    /// <summary>
    /// Mentor lines. Ask and Poll do not wait on the network. A late or unfit reply becomes a scripted line.
    /// Implements the town <see cref="IDialogueBrain"/> with a scripted id when no model text is ready.
    /// </summary>
    public sealed class MentorDialogue : IDialogueBrain
    {
        public const string DefaultEndpoint = "http://localhost:11434";
        public const string DefaultModel = "qwen2.5:7b";
        public const string SmallModel = "qwen2.5:1.5b";
        public const string ComfortLine = "That's a big question, let's find out together.";
        public const string ScriptedLine = "I'm right here with you.";
        public const string UnsureLine = "I'm not sure how to answer that...";
        public const int ScriptedLineId = 1;
        public const int DeadlineTicks = 3;

        public string Endpoint = DefaultEndpoint;
        public string Model = DefaultModel;
        public float LastFrameMilliseconds;
        public float SlowFrameMilliseconds = 20f;
        public readonly IOllamaClient Client;
        public readonly EscalationTicket[] Queue = new EscalationTicket[8];
        public int QueueCount;
        public string LoadedModel = "";
        int _request;
        int _pendingId;
        int _pendingTick = -1;
        bool _waiting;
        bool _comfort;
        readonly RepeatMark[] _repeats = new RepeatMark[16];

        public MentorDialogue(IOllamaClient client)
        {
            Client = client ?? new ScriptedOllama { NeverReady = true };
        }

        public bool TryLine(int speakerId, int tick, out int lineId)
        {
            lineId = ScriptedLineId;
            return true;
        }

        public string Ask(FamilyDirector director, int speakerId, int tick, string question,
            bool distressUnsettled, int timesAsked, bool withdrewAfterComfort)
        {
            EscalationTopic topic = EscalationRules.TopicOf(question);
            int repeats = NoteRepeat(speakerId, topic);
            if (timesAsked > repeats) repeats = timesAsked;
            bool unsettled = distressUnsettled || (director != null && director.DistressUnsettled(tick));
            bool withdrew = withdrewAfterComfort || (director != null && director.WithdrewAfterComfort);
            EscalationState state = EscalationRules.StateOf(unsettled, repeats, withdrew);
            if (topic != EscalationTopic.None || state != EscalationState.None)
            {
                if (director != null) director.Watch(DistressSign.Crying);
                Enqueue(speakerId, tick, question, topic, state);
                if (director != null) director.PostHandoff(tick, speakerId, question, topic, state);
                _waiting = false;
                return ComfortLine;
            }
            _comfort = director != null && director.Comforting;
            string model = LastFrameMilliseconds > SlowFrameMilliseconds ? SmallModel : Model;
            LoadedModel = model;
            _request++;
            _pendingId = _request;
            _pendingTick = tick;
            _waiting = true;
            Client.BeginChat(_request, model, question ?? "");
            return "";
        }

        public string Poll(int tick)
        {
            if (!_waiting) return "";
            if (Client.TryTake(_pendingId, out string text))
            {
                _waiting = false;
                if (Client is OllamaHttpClient http) LastFrameMilliseconds = http.LastMilliseconds;
                if (FidelityGate.Passes(text) && !Uncertain(text)) return text;
                return _comfort ? ScriptedLine : UnsureLine;
            }
            if (tick - _pendingTick >= DeadlineTicks)
            {
                _waiting = false;
                return ScriptedLine;
            }
            return "";
        }

        public bool Resolve(int index, JacobChoice choice, string jacobText, out string spoken)
        {
            spoken = "";
            if (index < 0 || index >= QueueCount || !Queue[index].Pending) return false;
            Queue[index].Pending = false;
            if (choice == JacobChoice.SayNothing) return true;
            if (choice == JacobChoice.OwnText) spoken = jacobText ?? "";
            else spoken = ScriptedLine;
            return true;
        }

        static bool Uncertain(string line)
        {
            if (string.IsNullOrEmpty(line)) return true;
            string text = line.ToLowerInvariant();
            return text.IndexOf("not sure", StringComparison.Ordinal) >= 0
                || text.IndexOf("don't know", StringComparison.Ordinal) >= 0
                || text.IndexOf("do not know", StringComparison.Ordinal) >= 0
                || text.IndexOf("can't say", StringComparison.Ordinal) >= 0
                || text.IndexOf("cannot say", StringComparison.Ordinal) >= 0
                || text.IndexOf("off topic", StringComparison.Ordinal) >= 0
                || text.IndexOf("off-topic", StringComparison.Ordinal) >= 0;
        }

        int NoteRepeat(int speakerId, EscalationTopic topic)
        {
            if (topic == EscalationTopic.None) return 1;
            int free = -1;
            for (int i = 0; i < _repeats.Length; i++)
            {
                if (!_repeats[i].Used)
                {
                    if (free < 0) free = i;
                    continue;
                }
                if (_repeats[i].Speaker != speakerId) continue;
                if (_repeats[i].Topic != topic)
                {
                    _repeats[i].Topic = topic;
                    _repeats[i].Count = 1;
                    return 1;
                }
                _repeats[i].Count++;
                return _repeats[i].Count;
            }
            if (free < 0) free = 0;
            _repeats[free].Used = true;
            _repeats[free].Speaker = speakerId;
            _repeats[free].Topic = topic;
            _repeats[free].Count = 1;
            return 1;
        }

        struct RepeatMark
        {
            public int Speaker;
            public EscalationTopic Topic;
            public int Count;
            public bool Used;
        }

        void Enqueue(int speakerId, int tick, string question, EscalationTopic topic, EscalationState state)
        {
            int slot = QueueCount < Queue.Length ? QueueCount : 0;
            if (QueueCount < Queue.Length) QueueCount++;
            Queue[slot].Tick = tick;
            Queue[slot].SpeakerId = speakerId;
            Queue[slot].Question = question ?? "";
            Queue[slot].Topic = topic;
            Queue[slot].State = state;
            Queue[slot].Pending = true;
        }
    }
}
