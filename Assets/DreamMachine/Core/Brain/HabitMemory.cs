using DreamMachine.Libraries;

namespace DreamMachine.Brain
{
    public struct HabitLoop
    {
        public const float FreezeStrength = 0.8f;
        public const int FreezeRepeats = 4;
        public const float SurpriseThreshold = 0.35f;

        public int SituationId;
        public int ActionId;
        public float Strength;
        public int Repeats;
        public bool Frozen;

        public void Reinforce(float reward)
        {
            if (Frozen || reward <= 0f) return;
            Strength += reward;
            if (Strength > 1f) Strength = 1f;
            Repeats++;
            if (Repeats >= FreezeRepeats && Strength >= FreezeStrength) Frozen = true;
        }

        public void Surprise(float predictionError)
        {
            if (predictionError > SurpriseThreshold) Frozen = false;
        }
    }

    /// <summary>Deterministic mishearing. The true code stays in the director log.</summary>
    public interface IEncodingNoise
    {
        int Distort(int trueCode, int tick);
    }

    public sealed class IdentityEncoding : IEncodingNoise
    {
        public int Distort(int trueCode, int tick) => trueCode;
    }

    public sealed class LowBitEncoding : IEncodingNoise
    {
        public int Distort(int trueCode, int tick) => (tick & 1) == 0 ? trueCode : trueCode ^ 1;
    }

    /// <summary>
    /// Append-only gate over Library III. Each encode or recall is a new NoteIdea.
    /// Slots are not rewritten. LibraryThree.Observe still updates its own live belief and is not called here.
    /// </summary>
    public sealed class LivedMemoryGate
    {
        public const int Capacity = 16;

        public struct Slot
        {
            public int Tick;
            public int TrueCode;
            public int StoredCode;
            public int SourceIndex;
        }

        readonly LibraryThree _library;
        readonly Slot[] _true = new Slot[Capacity];
        int _count;

        public LivedMemoryGate(LibraryThree library)
        {
            _library = library ?? new LibraryThree();
        }

        public LibraryThree Library => _library;
        public int Count => _count;
        public Slot At(int index) => _true[index];

        public bool TryEncode(int trueCode, int tick, IEncodingNoise noise)
        {
            if (_count >= Capacity || noise == null) return false;
            int stored = noise.Distort(trueCode, tick);
            _true[_count] = new Slot { Tick = tick, TrueCode = trueCode, StoredCode = stored, SourceIndex = -1 };
            _library.NoteIdea(Key(_count), "code " + stored, 0.5f, tick, "encoded");
            _count++;
            return true;
        }

        public bool TryRecall(int index, int tick)
        {
            if ((uint)index >= (uint)_count || _count >= Capacity) return false;
            Slot prior = _true[index];
            _true[_count] = new Slot
            {
                Tick = tick,
                TrueCode = prior.TrueCode,
                StoredCode = prior.StoredCode,
                SourceIndex = index
            };
            _library.NoteIdea(Key(_count), "recall " + prior.StoredCode, 0.5f, tick, "recall");
            _count++;
            return _true[index].Tick == prior.Tick && _true[index].StoredCode == prior.StoredCode;
        }

        static string Key(int index) => "gate:" + index;
    }
}
