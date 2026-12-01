namespace DreamMachine.Brain
{
    public enum ReplayLibrary : byte
    {
        One = 1,
        Two = 2,
        Three = 4
    }

    public struct ReplayFilter
    {
        public int Person;
        public int Place;
        public int Holiday;
        public float FeelingMin;
        public bool PinnedOnly;
        public bool GistOnly;
        public ReplayLibrary Library;
        public string Text;

        public static ReplayFilter Any()
        {
            return new ReplayFilter { Person = -1, Place = -1, Holiday = -1, Library = ReplayLibrary.Three };
        }
    }

    public struct ReplayHit
    {
        public bool Found;
        public int Day;
        public int Tick;
        public int Who;
        public int What;
        public int Place;
        public int Holiday;
        public float Feeling;
        public bool Pinned;
        public bool Hazy;
    }

    /// <summary>Checkpoint plus the event span to resimulate. Voices come from later utterance events, not from stored audio.</summary>
    public struct ReplayRequest
    {
        public bool Found;
        public int CheckpointTick;
        public int FromTick;
        public int ToTick;
        public int RememberedWhat;
        public int TrueCode;
        public bool HasTruth;
        public bool Hazy;
        public bool Pinned;
    }

    /// <summary>Jacob's read-only index. Find and Request do not write the mind.</summary>
    public sealed class MemoryReplayIndex
    {
        public const int BookmarkSlots = 16;
        public readonly int[] BookmarkMind = new int[BookmarkSlots];
        public readonly int[] BookmarkTick = new int[BookmarkSlots];
        readonly bool[] _marked = new bool[BookmarkSlots];
        int _marks;

        public int Bookmarks => _marks;

        public bool Find(BoundedMind mind, ReplayFilter filter, out ReplayHit hit)
        {
            hit = default;
            if (mind == null) return false;
            if ((filter.Library & ReplayLibrary.Three) != 0)
            {
                if (Scan(mind.Pins, BoundedMind.PinSlots, filter, true, ref hit)) return true;
                if (!filter.PinnedOnly && Scan(mind.Events, BoundedMind.EventSlots, filter, false, ref hit)) return true;
                if (!filter.PinnedOnly && Scan(mind.Gists, BoundedMind.GistSlots, filter, false, ref hit)) return true;
            }
            if ((filter.Library & ReplayLibrary.One) != 0 && MatchFixed(mind.Priors, BoundedMind.PriorSlots, filter, ref hit))
                return true;
            if ((filter.Library & ReplayLibrary.Two) != 0 && MatchFixed(mind.Hypotheses, BoundedMind.HypothesisSlots, filter, ref hit))
                return true;
            return false;
        }

        public bool TryRequest(BoundedMind mind, int what, int tick, out ReplayRequest request)
        {
            request = default;
            if (mind == null) return false;
            BoundedMind.EventRecord row;
            bool hazy = false;
            bool pinned = false;
            if (!FindRow(mind, what, tick, out row, out hazy, out pinned)) return false;
            int checkpoint = 0;
            for (int i = 0; i < BoundedMind.CheckpointSlots; i++)
            {
                if (!mind.Checkpoints[i].Used || mind.Checkpoints[i].ToTick > tick) continue;
                if (mind.Checkpoints[i].ToTick >= checkpoint) checkpoint = mind.Checkpoints[i].ToTick;
            }
            request.Found = true;
            request.CheckpointTick = checkpoint;
            request.FromTick = checkpoint;
            request.ToTick = tick;
            request.RememberedWhat = row.What;
            request.Hazy = hazy && !pinned;
            request.Pinned = pinned;
            for (int i = 0; i < BoundedMind.TrueSlots; i++)
            {
                if (!mind.Truth[i].Used || mind.Truth[i].Tick != tick) continue;
                request.HasTruth = true;
                request.TrueCode = mind.Truth[i].Code;
                break;
            }
            return true;
        }

        public bool Bookmark(int mind, int tick)
        {
            for (int i = 0; i < _marks; i++)
                if (_marked[i] && BookmarkMind[i] == mind && BookmarkTick[i] == tick) return true;
            if (_marks >= BookmarkSlots) return false;
            _marked[_marks] = true;
            BookmarkMind[_marks] = mind;
            BookmarkTick[_marks] = tick;
            _marks++;
            return true;
        }

        public static int ContentHash(BoundedMind mind)
        {
            if (mind == null) return 0;
            int hash = 17;
            hash = Fold(hash, mind.Events, BoundedMind.EventSlots);
            hash = Fold(hash, mind.Gists, BoundedMind.GistSlots);
            hash = Fold(hash, mind.Pins, BoundedMind.PinSlots);
            for (int i = 0; i < BoundedMind.TrueSlots; i++)
            {
                if (!mind.Truth[i].Used) continue;
                hash = unchecked(hash * 31 + mind.Truth[i].Tick + mind.Truth[i].Code);
            }
            for (int i = 0; i < BoundedMind.CheckpointSlots; i++)
            {
                if (!mind.Checkpoints[i].Used) continue;
                hash = unchecked(hash * 31 + mind.Checkpoints[i].ToTick + mind.Checkpoints[i].Count);
            }
            return hash;
        }

        static bool Scan(BoundedMind.EventRecord[] rows, int n, ReplayFilter filter, bool pinned, ref ReplayHit hit)
        {
            for (int i = 0; i < n; i++)
            {
                if (!rows[i].Used || !Match(rows[i], filter, pinned)) continue;
                hit.Found = true;
                hit.Day = rows[i].Day;
                hit.Tick = rows[i].Tick;
                hit.Who = rows[i].Who;
                hit.What = rows[i].What;
                hit.Place = rows[i].Place;
                hit.Holiday = rows[i].Holiday;
                hit.Feeling = rows[i].Feeling;
                hit.Pinned = pinned || (rows[i].Flags & BoundedMind.Pinned) != 0;
                hit.Hazy = !hit.Pinned && ((rows[i].Flags & BoundedMind.Gist) != 0 || rows[i].Importance < 0.2f);
                return true;
            }
            return false;
        }

        static bool Match(BoundedMind.EventRecord row, ReplayFilter filter, bool pinnedRow)
        {
            if (filter.PinnedOnly && !pinnedRow && (row.Flags & BoundedMind.Pinned) == 0) return false;
            if (filter.GistOnly && (row.Flags & BoundedMind.Gist) == 0 && row.Importance >= 0.2f) return false;
            if (filter.Person >= 0 && row.Who != filter.Person) return false;
            if (filter.Place >= 0 && row.Place != filter.Place) return false;
            if (filter.Holiday >= 0 && row.Holiday != filter.Holiday) return false;
            if (row.Feeling < filter.FeelingMin) return false;
            if (!string.IsNullOrEmpty(filter.Text) && !TextHit(filter.Text, row.Who, row.What)) return false;
            return true;
        }

        static bool TextHit(string text, int who, int what)
        {
            int code;
            if (!int.TryParse(text, out code)) return false;
            return code == who || code == what;
        }

        static bool MatchFixed(int[] ids, int n, ReplayFilter filter, ref ReplayHit hit)
        {
            if (filter.PinnedOnly || filter.Holiday >= 0 || filter.Place >= 0) return false;
            for (int i = 0; i < n; i++)
            {
                if (filter.Person >= 0 && ids[i] != filter.Person) continue;
                if (!string.IsNullOrEmpty(filter.Text) && !TextHit(filter.Text, ids[i], ids[i])) continue;
                hit.Found = true;
                hit.What = ids[i];
                hit.Who = ids[i];
                return true;
            }
            return false;
        }

        static bool FindRow(BoundedMind mind, int what, int tick, out BoundedMind.EventRecord row, out bool hazy, out bool pinned)
        {
            if (Take(mind.Pins, BoundedMind.PinSlots, what, tick, out row)) { hazy = false; pinned = true; return true; }
            if (Take(mind.Events, BoundedMind.EventSlots, what, tick, out row))
            {
                pinned = false;
                hazy = (row.Flags & BoundedMind.Gist) != 0 || row.Importance < 0.2f;
                return true;
            }
            if (Take(mind.Gists, BoundedMind.GistSlots, what, tick, out row)) { hazy = true; pinned = false; return true; }
            hazy = false;
            pinned = false;
            return false;
        }

        static bool Take(BoundedMind.EventRecord[] rows, int n, int what, int tick, out BoundedMind.EventRecord row)
        {
            for (int i = 0; i < n; i++)
            {
                if (!rows[i].Used || rows[i].What != what || rows[i].Tick != tick) continue;
                row = rows[i];
                return true;
            }
            row = default;
            return false;
        }

        static int Fold(int hash, BoundedMind.EventRecord[] rows, int n)
        {
            for (int i = 0; i < n; i++)
            {
                if (!rows[i].Used) continue;
                hash = unchecked(hash * 31 + rows[i].What + rows[i].Tick + rows[i].Who + rows[i].Holiday);
            }
            return hash;
        }
    }
}
