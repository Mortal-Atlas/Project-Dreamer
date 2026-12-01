namespace DreamMachine.Brain
{
    public sealed class MemoryBudget
    {
        public long MindCapBytes = 50L * 1024L * 1024L;
        public long WorldCapBytes = 100L * 1024L * 1024L * 1024L;
    }

    public struct MindUsage
    {
        public long Total;
        public long LibraryOne;
        public long LibraryTwo;
        public long LibraryThree;
        public long Habits;
        public long Notes;
    }

    /// <summary>Books live once. A mind stores a pointer and a note code, not the book.</summary>
    public sealed class BookLibrary
    {
        public const int SlotCount = 16;
        public const int RecordBytes = 8;
        public readonly int[] Ids = new int[SlotCount];
        public readonly int[] TextCodes = new int[SlotCount];
        readonly bool[] _used = new bool[SlotCount];
        int _count;

        public int Count => _count;
        public long BytesUsed => (long)_count * RecordBytes;

        public bool Add(int id, int textCode)
        {
            if (Find(id) >= 0) return true;
            for (int i = 0; i < SlotCount; i++)
            {
                if (_used[i]) continue;
                _used[i] = true;
                Ids[i] = id;
                TextCodes[i] = textCode;
                _count++;
                return true;
            }
            return false;
        }

        public int Find(int id)
        {
            for (int i = 0; i < SlotCount; i++)
                if (_used[i] && Ids[i] == id) return i;
            return -1;
        }
    }

    public sealed class HabitCabinet
    {
        public const int ActiveSlots = 8;
        public const int DormantSlots = 8;
        public const float StressReturn = 0.8f;
        public readonly HabitLoop[] Active = new HabitLoop[ActiveSlots];
        public readonly HabitLoop[] Dormant = new HabitLoop[DormantSlots];
        readonly bool[] _active = new bool[ActiveSlots];
        readonly bool[] _dormant = new bool[DormantSlots];

        public bool Learn(int situation, int action, float reward)
        {
            int have = Find(_active, Active, ActiveSlots, situation, action);
            if (have >= 0)
            {
                HabitLoop loop = Active[have];
                loop.Reinforce(reward);
                Active[have] = loop;
                return true;
            }
            int slot = Empty(_active, ActiveSlots);
            if (slot < 0)
            {
                slot = Weakest(_active, Active, ActiveSlots);
                Park(Active[slot]);
                _active[slot] = false;
            }
            HabitLoop created = new HabitLoop { SituationId = situation, ActionId = action };
            created.Reinforce(reward);
            _active[slot] = true;
            Active[slot] = created;
            return true;
        }

        public bool ReviveUnderStress(float stress)
        {
            if (stress < StressReturn) return false;
            int d = StrongestDormant();
            if (d < 0) return false;
            HabitLoop returning = Dormant[d];
            _dormant[d] = false;
            int slot = Empty(_active, ActiveSlots);
            if (slot < 0)
            {
                slot = Weakest(_active, Active, ActiveSlots);
                Park(Active[slot]);
                _active[slot] = false;
            }
            _active[slot] = true;
            Active[slot] = returning;
            return true;
        }

        public bool Contains(int situation) => Find(_active, Active, ActiveSlots, situation, -1) >= 0;
        public bool DormantContains(int situation) => Find(_dormant, Dormant, DormantSlots, situation, -1) >= 0;

        void Park(HabitLoop loop)
        {
            int slot = Empty(_dormant, DormantSlots);
            if (slot < 0) slot = Weakest(_dormant, Dormant, DormantSlots);
            loop.Strength *= 0.25f;
            if (loop.Strength < 0.01f) loop.Strength = 0.01f;
            _dormant[slot] = true;
            Dormant[slot] = loop;
        }

        int StrongestDormant()
        {
            int best = -1;
            float strength = -1f;
            for (int i = 0; i < DormantSlots; i++)
            {
                if (!_dormant[i] || Dormant[i].Strength <= strength) continue;
                strength = Dormant[i].Strength;
                best = i;
            }
            return best;
        }

        static int Find(bool[] used, HabitLoop[] loops, int n, int situation, int action)
        {
            for (int i = 0; i < n; i++)
            {
                if (!used[i] || loops[i].SituationId != situation) continue;
                if (action >= 0 && loops[i].ActionId != action) continue;
                return i;
            }
            return -1;
        }

        static int Empty(bool[] used, int n)
        {
            for (int i = 0; i < n; i++) if (!used[i]) return i;
            return -1;
        }

        static int Weakest(bool[] used, HabitLoop[] loops, int n)
        {
            int best = 0;
            float strength = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                if (!used[i]) return i;
                if (loops[i].Strength < strength)
                {
                    strength = loops[i].Strength;
                    best = i;
                }
            }
            return best;
        }
    }

    /// <summary>
    /// Fixed priors and hypotheses, append-only event records, and a bounded true log.
    /// Record and Sleep do not allocate. One Sleep is one simulated night, not a 0.05 s frame.
    /// </summary>
    public sealed class BoundedMind
    {
        public const int PriorSlots = 32;
        public const int HypothesisSlots = 32;
        public const int EventSlots = 48;
        public const int GistSlots = 16;
        public const int PinSlots = 8;
        public const int NoteSlots = 8;
        public const int TrueSlots = 32;
        public const int CheckpointSlots = 4;
        public const byte Emotional = 1;
        public const byte FirstTime = 2;
        public const byte Repeated = 4;
        public const byte Recalled = 8;
        public const byte Pinned = 16;
        public const byte Gist = 32;
        public const int EventBytes = 24;
        public const int FixedBytes = 8;
        const float Forget = 0.97f;

        public struct EventRecord
        {
            public int Who;
            public int What;
            public int Tick;
            public float Feeling;
            public float Importance;
            public byte Flags;
            public int Day;
            public int Place;
            public int Holiday;
            public bool Used;
        }

        public struct TrueSlot
        {
            public int Tick;
            public int Code;
            public bool Used;
        }

        public struct Checkpoint
        {
            public int FromTick;
            public int ToTick;
            public int Count;
            public bool Used;
        }

        public readonly int[] Priors = new int[PriorSlots];
        public readonly float[] PriorWeight = new float[PriorSlots];
        public readonly int[] Hypotheses = new int[HypothesisSlots];
        public readonly float[] HypothesisWeight = new float[HypothesisSlots];
        public readonly EventRecord[] Events = new EventRecord[EventSlots];
        public readonly EventRecord[] Gists = new EventRecord[GistSlots];
        public readonly EventRecord[] Pins = new EventRecord[PinSlots];
        public readonly int[] NoteBook = new int[NoteSlots];
        public readonly int[] NoteCode = new int[NoteSlots];
        public readonly TrueSlot[] Truth = new TrueSlot[TrueSlots];
        public readonly Checkpoint[] Checkpoints = new Checkpoint[CheckpointSlots];
        public readonly HabitCabinet Habits = new HabitCabinet();
        public RegionCircuit Circuit;
        readonly bool[] _priorUsed = new bool[PriorSlots];
        readonly bool[] _hypothesisUsed = new bool[HypothesisSlots];
        readonly bool[] _noteUsed = new bool[NoteSlots];
        int _trueUsed;

        public BoundedMind(int birthSeed)
        {
            Circuit = new RegionCircuit(RegionTemplate.Mushroom(), new NoConnectomeFile());
            for (int i = 0; i < PriorSlots; i++)
            {
                _priorUsed[i] = true;
                Priors[i] = birthSeed + i;
                PriorWeight[i] = 0.5f;
            }
            for (int i = 0; i < HypothesisSlots; i++)
            {
                _hypothesisUsed[i] = true;
                Hypotheses[i] = birthSeed * 3 + i;
                HypothesisWeight[i] = 0.25f;
            }
        }

        public long LibraryOneBytes => (long)PriorSlots * FixedBytes;
        public long LibraryTwoBytes => (long)HypothesisSlots * FixedBytes;

        public long LibraryThreeBytes
        {
            get
            {
                return (long)(Count(Events, EventSlots) + Count(Gists, GistSlots) + Count(Pins, PinSlots)) * EventBytes;
            }
        }

        public long BytesUsed => LibraryOneBytes + LibraryTwoBytes + LibraryThreeBytes
            + (long)HabitCabinet.ActiveSlots * 16L
            + (long)HabitCabinet.DormantSlots * 16L
            + (long)NoteSlots * FixedBytes
            + (long)_trueUsed * FixedBytes
            + (long)CheckpointSlots * FixedBytes;

        public MindUsage Usage()
        {
            return new MindUsage
            {
                Total = BytesUsed,
                LibraryOne = LibraryOneBytes,
                LibraryTwo = LibraryTwoBytes,
                LibraryThree = LibraryThreeBytes,
                Habits = (long)(HabitCabinet.ActiveSlots + HabitCabinet.DormantSlots) * 16L,
                Notes = (long)NoteSlots * FixedBytes
            };
        }

        public bool Record(int who, int what, int tick, float feeling, byte flags, int day)
        {
            if (!TryWrite(Events, EventSlots, who, what, tick, feeling, 0.5f, flags, day, 0, 0))
            {
                if (!MergeOldest() || !TryWrite(Events, EventSlots, who, what, tick, feeling, 0.5f, flags, day, 0, 0))
                    return false;
            }
            NoteTrue(tick, what);
            return true;
        }

        public bool Pin(int what, int tick, float feeling)
        {
            return TryWrite(Pins, PinSlots, 0, what, tick, feeling, 1f, Pinned, 0, 0, 0);
        }

        public bool Pin(int who, int what, int tick, float feeling, int place, int holiday)
        {
            return TryWrite(Pins, PinSlots, who, what, tick, feeling, 1f, Pinned, 0, place, holiday);
        }

        public bool HasPin(int what, int tick)
        {
            for (int i = 0; i < PinSlots; i++)
            {
                if (Pins[i].Used && Pins[i].What == what && Pins[i].Tick == tick && Pins[i].Importance >= 1f)
                    return true;
            }
            return false;
        }

        public bool Annotate(int bookId, int noteCode)
        {
            int have = -1;
            int empty = -1;
            for (int i = 0; i < NoteSlots; i++)
            {
                if (!_noteUsed[i]) { if (empty < 0) empty = i; continue; }
                if (NoteBook[i] == bookId) have = i;
            }
            int slot = have >= 0 ? have : empty;
            if (slot < 0) return false;
            _noteUsed[slot] = true;
            NoteBook[slot] = bookId;
            NoteCode[slot] = noteCode;
            return true;
        }

        public void Sleep(int day)
        {
            WriteDayGist(day);
            Decay();
            Circuit.Prune(true);
            for (int n = 0; n < 8 && Count(Events, EventSlots) > EventSlots - 2; n++)
                if (!MergeOldest()) break;
        }

        void WriteDayGist(int day)
        {
            int n = 0;
            int what = 0;
            float feeling = 0f;
            int tick = day;
            for (int i = 0; i < EventSlots; i++)
            {
                if (!Events[i].Used || Events[i].Day != day || (Events[i].Flags & Gist) != 0) continue;
                n++;
                what ^= Events[i].What;
                feeling += Events[i].Feeling;
                tick = Events[i].Tick;
            }
            if (n == 0) return;
            EnsureGistRoom();
            TryWrite(Gists, GistSlots, n, what, tick, feeling / n, 0.7f, Gist, day, 0, 0);
        }

        void Decay()
        {
            for (int i = 0; i < EventSlots; i++)
            {
                if (!Events[i].Used || Protected(Events[i].Flags)) continue;
                Events[i].Importance *= Forget;
            }
        }

        bool MergeOldest()
        {
            int a = OldestLow(Events, EventSlots, -1);
            if (a < 0) return false;
            int b = OldestLow(Events, EventSlots, a);
            EnsureGistRoom();
            int slot = Free(Gists, GistSlots);
            if (slot < 0) return false;
            EventRecord gist = Events[a];
            if (b >= 0)
            {
                gist.What ^= Events[b].What;
                gist.Feeling = Events[a].Feeling > Events[b].Feeling ? Events[a].Feeling : Events[b].Feeling;
                gist.Tick = Events[a].Tick > Events[b].Tick ? Events[a].Tick : Events[b].Tick;
                Events[b].Used = false;
            }
            gist.Flags = Gist;
            gist.Importance = 0.4f;
            gist.Used = true;
            Gists[slot] = gist;
            Events[a].Used = false;
            return true;
        }

        void EnsureGistRoom()
        {
            if (Free(Gists, GistSlots) >= 0) return;
            int a = OldestLow(Gists, GistSlots, -1);
            int b = OldestLow(Gists, GistSlots, a);
            if (a < 0) return;
            EventRecord gist = Gists[a];
            if (b >= 0)
            {
                gist.What ^= Gists[b].What;
                gist.Tick = Gists[a].Tick > Gists[b].Tick ? Gists[a].Tick : Gists[b].Tick;
                Gists[b].Used = false;
            }
            gist.Flags = Gist;
            gist.Used = true;
            int slot = Free(Gists, GistSlots);
            if (slot < 0) slot = a;
            if (slot != a) Gists[a].Used = false;
            Gists[slot] = gist;
        }

        void NoteTrue(int tick, int code)
        {
            if (_trueUsed >= TrueSlots) FoldTruth();
            for (int i = 0; i < TrueSlots; i++)
            {
                if (Truth[i].Used) continue;
                Truth[i].Used = true;
                Truth[i].Tick = tick;
                Truth[i].Code = code;
                _trueUsed++;
                return;
            }
        }

        void FoldTruth()
        {
            int from = int.MaxValue;
            int to = 0;
            int n = 0;
            int folded = 0;
            for (int i = 0; i < TrueSlots && folded < 8; i++)
            {
                if (!Truth[i].Used) continue;
                if (Truth[i].Tick < from) from = Truth[i].Tick;
                if (Truth[i].Tick > to) to = Truth[i].Tick;
                Truth[i].Used = false;
                _trueUsed--;
                n++;
                folded++;
            }
            int slot = -1;
            int oldest = 0;
            int oldestTick = int.MaxValue;
            for (int i = 0; i < CheckpointSlots; i++)
            {
                if (!Checkpoints[i].Used) { slot = i; break; }
                if (Checkpoints[i].FromTick < oldestTick)
                {
                    oldestTick = Checkpoints[i].FromTick;
                    oldest = i;
                }
            }
            if (slot < 0) slot = oldest;
            Checkpoints[slot].Used = true;
            Checkpoints[slot].FromTick = from;
            Checkpoints[slot].ToTick = to;
            Checkpoints[slot].Count = n;
        }

        static bool TryWrite(EventRecord[] rows, int n, int who, int what, int tick, float feeling, float importance, byte flags, int day, int place, int holiday)
        {
            int slot = Free(rows, n);
            if (slot < 0) return false;
            rows[slot].Used = true;
            rows[slot].Who = who;
            rows[slot].What = what;
            rows[slot].Tick = tick;
            rows[slot].Feeling = feeling;
            rows[slot].Importance = importance;
            rows[slot].Flags = flags;
            rows[slot].Day = day;
            rows[slot].Place = place;
            rows[slot].Holiday = holiday;
            return true;
        }

        static int Free(EventRecord[] rows, int n)
        {
            for (int i = 0; i < n; i++) if (!rows[i].Used) return i;
            return -1;
        }

        static int OldestLow(EventRecord[] rows, int n, int skip)
        {
            int best = -1;
            int tick = int.MaxValue;
            for (int i = 0; i < n; i++)
            {
                if (i == skip || !rows[i].Used || Protected(rows[i].Flags)) continue;
                if (rows[i].Tick < tick)
                {
                    tick = rows[i].Tick;
                    best = i;
                }
            }
            return best;
        }

        static bool Protected(byte flags)
        {
            return (flags & (Emotional | FirstTime | Repeated | Recalled | Pinned)) != 0;
        }

        static int Count(EventRecord[] rows, int n)
        {
            int c = 0;
            for (int i = 0; i < n; i++) if (rows[i].Used) c++;
            return c;
        }
    }

    public sealed class MemoryWorld
    {
        public const int FamilySize = 4;
        public const int DaysPerYear = 360;
        public readonly MemoryBudget Budget = new MemoryBudget();
        public readonly BoundedMind[] Minds = new BoundedMind[FamilySize];
        public readonly BookLibrary Books = new BookLibrary();

        public MemoryWorld()
        {
            for (int i = 0; i < FamilySize; i++) Minds[i] = new BoundedMind(100 + i);
        }

        public long BytesUsed
        {
            get
            {
                long n = Books.BytesUsed;
                for (int i = 0; i < FamilySize; i++) n += Minds[i].BytesUsed;
                return n;
            }
        }

        public void LiveDay(int day)
        {
            int tick = day * 1000 + 1;
            for (int i = 0; i < FamilySize; i++)
            {
                Minds[i].Record(i, 3 + (day & 7), tick, 0.2f, 0, day);
                Minds[i].Sleep(day);
            }
        }
    }
}
