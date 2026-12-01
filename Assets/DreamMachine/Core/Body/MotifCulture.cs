namespace DreamMachine.Body
{
    /// <summary>Up to four notes. Rhythm gaps are in ticks. No audio.</summary>
    public struct MotifEvent
    {
        public const int MaxNotes = 4;
        public int MotifId;
        public int SpeakerId;
        public int Tick;
        public int Count;
        public float Pitch0, Pitch1, Pitch2, Pitch3;
        public float Gap0, Gap1, Gap2, Gap3;

        public float PitchAt(int index)
        {
            if (index <= 0) return Pitch0;
            if (index == 1) return Pitch1;
            if (index == 2) return Pitch2;
            return Pitch3;
        }
    }

    public interface IMotifEmitter
    {
        bool TryEmit(int speakerId, int tick, out MotifEvent motif);
    }

    public sealed class FixedMotif : IMotifEmitter
    {
        public MotifEvent Motif;

        public bool TryEmit(int speakerId, int tick, out MotifEvent motif)
        {
            motif = Motif;
            motif.SpeakerId = speakerId;
            motif.Tick = tick;
            return Motif.Count > 0;
        }
    }

    /// <summary>How many distinct agents have carried one motif. Fixed tables, no growth after construction.</summary>
    public sealed class MotifSpread
    {
        public const int MotifSlots = 8;
        public const int AgentsPerMotif = 8;
        readonly int[] _motifId = new int[MotifSlots];
        readonly int[,] _agents = new int[MotifSlots, AgentsPerMotif];
        readonly int[] _agentCount = new int[MotifSlots];
        readonly bool[] _used = new bool[MotifSlots];

        public int Note(int motifId, int agentId)
        {
            int slot = Find(motifId);
            if (slot < 0)
            {
                for (int i = 0; i < MotifSlots; i++)
                {
                    if (_used[i]) continue;
                    slot = i;
                    _used[i] = true;
                    _motifId[i] = motifId;
                    break;
                }
            }
            if (slot < 0) return 0;
            int n = _agentCount[slot];
            for (int i = 0; i < n; i++)
            {
                if (_agents[slot, i] == agentId) return n;
            }
            if (n >= AgentsPerMotif) return n;
            _agents[slot, n] = agentId;
            _agentCount[slot] = n + 1;
            return n + 1;
        }

        public int Agents(int motifId)
        {
            int slot = Find(motifId);
            return slot < 0 ? 0 : _agentCount[slot];
        }

        int Find(int motifId)
        {
            for (int i = 0; i < MotifSlots; i++)
            {
                if (_used[i] && _motifId[i] == motifId) return i;
            }
            return -1;
        }
    }
}
