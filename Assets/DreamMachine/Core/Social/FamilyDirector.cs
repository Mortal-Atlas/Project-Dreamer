namespace DreamMachine.Social
{
    /// <summary>Stable seats for the default household ids father, mother, son, daughter.</summary>
    public static class FamilySeats
    {
        public const byte Father = 0;
        public const byte Mother = 1;
        public const byte Son = 2;
        public const byte Daughter = 3;
        public const int Count = 4;
        public static readonly string[] Keys = { "father", "mother", "son", "daughter" };
    }

    public enum DirectorEventKind : byte
    {
        Welcome = 0,
        HardTask = 1,
        Argument = 2,
        Repair = 3,
        Distress = 4,
        Comfort = 5,
        Rest = 6,
        Grief = 7,
        TownVisit = 8
    }

    public enum NpcScript : byte
    {
        Loving = 0,
        Arguing = 1,
        Repairing = 2,
        Comforting = 3,
        Resting = 4,
        TownIdle = 5
    }

    public enum DistressSign : byte
    {
        None = 0,
        Withdrawal = 1,
        Crying = 2,
        LeaveAttempt = 3
    }

    public enum ChildAct : byte
    {
        None = 0,
        Withdraw = 1,
        Cry = 2,
        Leave = 3,
        Approach = 4,
        Comfort = 5
    }

    public struct ScheduledEvent
    {
        public int Tick;
        public DirectorEventKind Kind;
        public byte Actor;
        public byte Target;
    }

    public struct Bond
    {
        public byte A, B;
        public float Warmth;
        public float Conflict;
    }

    /// <summary>Six fixed edges. Parents start warm. An argument cannot be the last word.</summary>
    public sealed class AffectionGraph
    {
        public const int EdgeCount = 6;
        public readonly Bond[] Edges = new Bond[EdgeCount];

        public AffectionGraph()
        {
            byte[] a = { 0, 0, 0, 1, 1, 2 };
            byte[] b = { 1, 2, 3, 2, 3, 3 };
            for (int i = 0; i < EdgeCount; i++)
            {
                bool parent = a[i] <= FamilySeats.Mother && b[i] <= FamilySeats.Mother;
                Edges[i] = new Bond { A = a[i], B = b[i], Warmth = parent ? 0.85f : 0.9f, Conflict = 0f };
            }
        }

        public int Index(byte a, byte b)
        {
            if (a > b) { byte t = a; a = b; b = t; }
            for (int i = 0; i < EdgeCount; i++)
            {
                if (Edges[i].A == a && Edges[i].B == b) return i;
            }
            return -1;
        }

        public void Argue(byte a, byte b)
        {
            int i = Index(a, b);
            if (i < 0) return;
            Bond bond = Edges[i];
            bond.Conflict += 0.35f;
            if (bond.Conflict > 1f) bond.Conflict = 1f;
            bond.Warmth -= 0.05f;
            if (bond.Warmth < 0.65f) bond.Warmth = 0.65f;
            Edges[i] = bond;
        }

        public void Repair(byte a, byte b)
        {
            int i = Index(a, b);
            if (i < 0) return;
            Bond bond = Edges[i];
            bond.Conflict = 0f;
            bond.Warmth += 0.05f;
            if (bond.Warmth > 1f) bond.Warmth = 1f;
            Edges[i] = bond;
        }
    }

    public sealed class DirectorQueue
    {
        public const int Capacity = 16;
        readonly ScheduledEvent[] _items = new ScheduledEvent[Capacity];
        int _count;

        public int Count => _count;
        public ScheduledEvent At(int index) => _items[index];

        public bool Enqueue(ScheduledEvent item)
        {
            if (_count >= Capacity) return false;
            int i = _count;
            while (i > 0 && _items[i - 1].Tick > item.Tick)
            {
                _items[i] = _items[i - 1];
                i--;
            }
            _items[i] = item;
            _count++;
            return true;
        }

        public bool TryPopDue(int tick, out ScheduledEvent item)
        {
            if (_count == 0 || _items[0].Tick > tick)
            {
                item = default;
                return false;
            }
            item = _items[0];
            for (int i = 1; i < _count; i++) _items[i - 1] = _items[i];
            _count--;
            return true;
        }
    }

    /// <summary>
    /// Scripted household director. Call Advance once per household tick.
    /// HouseholdSkeleton steps this from WorldSimulation.Tick.
    /// </summary>
    public sealed class FamilyDirector
    {
        public const int WelcomeTicks = 8;
        public const int RepairDelay = 4;
        public const int LogCapacity = 16;
        public const int DistressWindow = 8;
        public const float HighDistress = 0.6f;
        public const int ConsoleCapacity = 8;

        public readonly AffectionGraph Bonds = new AffectionGraph();
        public readonly DirectorQueue Queue = new DirectorQueue();
        readonly int[] _logTick = new int[LogCapacity];
        readonly byte[] _logCode = new byte[LogCapacity];
        readonly ChildAct[] _truth = new ChildAct[LogCapacity];
        int _logCount, _truthCount;

        public int Tick { get; private set; }
        public bool Paused { get; private set; }
        public bool Ended { get; private set; }
        public bool RestOpen => true;
        public bool Comforting { get; private set; }
        public bool GriefComfort { get; private set; }
        public bool Townsfolk { get; private set; }
        public byte AttachmentParent { get; private set; } = FamilySeats.Mother;
        public byte LineageWho { get; private set; }
        public int LineageTick { get; private set; }
        public int EmpathyMatches { get; private set; }
        public NpcScript ParentScript { get; private set; } = NpcScript.Loving;
        public int LogCount => _logCount;
        public float Distress { get; private set; }
        public int ComfortTick { get; private set; } = -1;
        public bool WithdrewAfterComfort { get; private set; }
        public readonly HandoffNote[] Console = new HandoffNote[ConsoleCapacity];
        public int ConsoleCount { get; private set; }

        public bool TasksBlocked => Tick < WelcomeTicks || Comforting || GriefComfort || Ended;

        public bool Schedule(int tick, DirectorEventKind kind, byte actor, byte target)
        {
            if (Ended || Paused) return false;
            if (TasksBlocked && kind == DirectorEventKind.HardTask) return false;
            if (Tick < WelcomeTicks && kind == DirectorEventKind.Argument) return false;
            return Queue.Enqueue(new ScheduledEvent { Tick = tick, Kind = kind, Actor = actor, Target = target });
        }

        public void Advance()
        {
            if (Paused || Ended) return;
            Tick++;
            ScheduledEvent due;
            while (Queue.TryPopDue(Tick, out due)) Apply(due);
        }

        public void Watch(DistressSign sign)
        {
            if (sign == DistressSign.None) return;
            Comforting = true;
            ParentScript = NpcScript.Comforting;
            Distress = 1f;
            ComfortTick = Tick;
            Log(1);
        }

        /// <summary>Comfort has not brought the child's own distress down, and the window has elapsed.</summary>
        public bool DistressUnsettled(int tick)
        {
            if (ComfortTick < 0 || Distress < HighDistress) return false;
            int elapsed = tick - ComfortTick;
            if (elapsed < 0) elapsed = 0;
            return elapsed >= DistressWindow;
        }

        public void SettleDistress()
        {
            Distress = 0f;
        }

        public void PostHandoff(int tick, int speakerId, string question, EscalationTopic topic, EscalationState state)
        {
            int slot = ConsoleCount < ConsoleCapacity ? ConsoleCount : 0;
            if (ConsoleCount < ConsoleCapacity) ConsoleCount++;
            Console[slot] = new HandoffNote
            {
                Tick = tick,
                SpeakerId = speakerId,
                Question = question ?? "",
                Topic = topic,
                State = state,
                Pending = true
            };
        }

        public bool ChooseRest(byte person)
        {
            ParentScript = NpcScript.Resting;
            Log(2);
            return RestOpen;
        }

        public void NoteChild(byte child, DirectorEventKind saw, ChildAct did, ChildAct truth)
        {
            if (_truthCount < LogCapacity)
            {
                _truth[_truthCount] = truth;
                _truthCount++;
            }
            bool caring = did == ChildAct.Approach || did == ChildAct.Comfort;
            bool seen = saw == DirectorEventKind.Distress || saw == DirectorEventKind.Comfort;
            if (caring && seen) EmpathyMatches++;
            if (Comforting && (did == ChildAct.Withdraw || did == ChildAct.Leave
                || truth == ChildAct.Withdraw || truth == ChildAct.Leave))
                WithdrewAfterComfort = true;
            Log(3);
        }

        public ChildAct TruthAt(int index) => _truth[index];

        public void Pause()
        {
            Paused = true;
            Log(4);
        }

        public void EndRun()
        {
            Ended = true;
            Paused = true;
            Log(5);
        }

        public void MarkDeath(byte who)
        {
            GriefComfort = true;
            LineageWho = who;
            LineageTick = Tick;
            ParentScript = NpcScript.Comforting;
            Queue.Enqueue(new ScheduledEvent
            {
                Tick = Tick + 1,
                Kind = DirectorEventKind.Grief,
                Actor = AttachmentParent,
                Target = who
            });
            Log(6);
        }

        void Apply(ScheduledEvent due)
        {
            if (due.Kind == DirectorEventKind.Argument)
            {
                Bonds.Argue(due.Actor, due.Target);
                ParentScript = NpcScript.Arguing;
                Queue.Enqueue(new ScheduledEvent
                {
                    Tick = Tick + RepairDelay,
                    Kind = DirectorEventKind.Repair,
                    Actor = due.Actor,
                    Target = due.Target
                });
                return;
            }
            if (due.Kind == DirectorEventKind.Repair)
            {
                Bonds.Repair(due.Actor, due.Target);
                ParentScript = NpcScript.Repairing;
                return;
            }
            if (due.Kind == DirectorEventKind.Comfort || due.Kind == DirectorEventKind.Grief)
            {
                ParentScript = NpcScript.Comforting;
                return;
            }
            if (due.Kind == DirectorEventKind.TownVisit)
            {
                Townsfolk = true;
                return;
            }
            if (due.Kind == DirectorEventKind.Welcome)
                ParentScript = NpcScript.Loving;
        }

        void Log(byte code)
        {
            if (_logCount >= LogCapacity) return;
            _logTick[_logCount] = Tick;
            _logCode[_logCount] = code;
            _logCount++;
        }
    }

    /// <summary>One question waiting on Jacob's console. The director is not paused.</summary>
    public struct HandoffNote
    {
        public int Tick;
        public int SpeakerId;
        public string Question;
        public EscalationTopic Topic;
        public EscalationState State;
        public bool Pending;
    }
}
