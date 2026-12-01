namespace DreamMachine.Body
{
    public struct PerceivedObject
    {
        public ushort Id;
        public byte R, G, B;
    }

    /// <summary>Reads object id colors into a caller-owned buffer. A later camera can implement this. No GPU path here.</summary>
    public interface IIdColorSource
    {
        int Copy(PerceivedObject[] destination);
    }

    public sealed class CpuIdColorTable : IIdColorSource
    {
        readonly PerceivedObject[] _rows;

        public CpuIdColorTable(PerceivedObject[] rows)
        {
            int n = rows == null ? 0 : rows.Length;
            _rows = new PerceivedObject[n];
            for (int i = 0; i < n; i++) _rows[i] = rows[i];
        }

        public int Copy(PerceivedObject[] destination)
        {
            if (destination == null) return 0;
            int n = _rows.Length < destination.Length ? _rows.Length : destination.Length;
            for (int i = 0; i < n; i++) destination[i] = _rows[i];
            return n;
        }
    }

    public sealed class IdColorBuffer
    {
        public const int Capacity = 8;
        readonly PerceivedObject[] _items = new PerceivedObject[Capacity];
        public int Count { get; private set; }

        public void Read(IIdColorSource source)
        {
            Count = source == null ? 0 : source.Copy(_items);
        }

        public PerceivedObject At(int index) => _items[index];
    }
}
