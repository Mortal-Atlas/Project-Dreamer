using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

namespace DreamMachine.Libraries
{
    /// <summary>
    /// Versioned canonical address inside a named Library II namespace.
    /// Addressing is a reversible mathematical index, not semantic meaning.
    /// </summary>
    public readonly struct CanonicalAddress : IEquatable<CanonicalAddress>
    {
        public const int CurrentSchemaVersion = 1;

        public readonly int SchemaVersion;
        public readonly string NamespaceId;
        public readonly BigInteger Index;

        public CanonicalAddress(string namespaceId, BigInteger index, int schemaVersion = CurrentSchemaVersion)
        {
            if (string.IsNullOrWhiteSpace(namespaceId))
                throw new ArgumentException("Namespace id cannot be empty.", nameof(namespaceId));
            if (namespaceId.IndexOf('#') >= 0 || namespaceId.IndexOf(':') >= 0)
                throw new ArgumentException("Namespace id cannot contain ':' or '#'.", nameof(namespaceId));
            if (schemaVersion <= 0)
                throw new ArgumentOutOfRangeException(nameof(schemaVersion));
            if (index < 0)
                throw new ArgumentOutOfRangeException(nameof(index), "Canonical address index must be non-negative.");

            SchemaVersion = schemaVersion;
            NamespaceId = namespaceId;
            Index = index;
        }

        public bool IsValid => SchemaVersion > 0 && !string.IsNullOrEmpty(NamespaceId) && Index >= 0;

        public override string ToString()
        {
            if (!IsValid) return "";
            return "v" + SchemaVersion.ToString(CultureInfo.InvariantCulture) + ":" + NamespaceId + "#" +
                Index.ToString(CultureInfo.InvariantCulture);
        }

        public static bool TryParse(string text, out CanonicalAddress address)
        {
            address = default;
            if (string.IsNullOrWhiteSpace(text) || text[0] != 'v') return false;
            int colon = text.IndexOf(':');
            int hash = text.IndexOf('#');
            if (colon <= 1 || hash <= colon + 1 || hash >= text.Length - 1) return false;
            if (!int.TryParse(text.Substring(1, colon - 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int version) ||
                version <= 0)
                return false;
            string ns = text.Substring(colon + 1, hash - colon - 1);
            if (string.IsNullOrWhiteSpace(ns) || ns.IndexOf(':') >= 0 || ns.IndexOf('#') >= 0) return false;
            if (!BigInteger.TryParse(text.Substring(hash + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out BigInteger idx) ||
                idx < 0)
                return false;
            address = new CanonicalAddress(ns, idx, version);
            return true;
        }

        public bool Equals(CanonicalAddress other) =>
            SchemaVersion == other.SchemaVersion &&
            string.Equals(NamespaceId, other.NamespaceId, StringComparison.Ordinal) &&
            Index == other.Index;

        public override bool Equals(object obj) => obj is CanonicalAddress other && Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine(SchemaVersion, NamespaceId ?? "", Index);

        public static bool operator ==(CanonicalAddress left, CanonicalAddress right) => left.Equals(right);
        public static bool operator !=(CanonicalAddress left, CanonicalAddress right) => !left.Equals(right);
    }

    /// <summary>
    /// Lazy fixed-alphabet fixed-length base-K namespace with size K^L.
    /// Preserves leading zeros and never materializes the full space.
    /// </summary>
    public sealed class FixedLengthNamespace
    {
        public string NamespaceId { get; }
        public int AlphabetSize { get; }
        public int Length { get; }
        public BigInteger SpaceSize { get; }

        readonly char[] _alphabet;
        readonly Dictionary<char, int> _lookup;

        public FixedLengthNamespace(string namespaceId, string alphabet, int length)
        {
            if (string.IsNullOrWhiteSpace(namespaceId))
                throw new ArgumentException("Namespace id cannot be empty.", nameof(namespaceId));
            if (string.IsNullOrEmpty(alphabet) || alphabet.Length < 2)
                throw new ArgumentException("Alphabet must contain at least 2 symbols.", nameof(alphabet));
            if (length < 1)
                throw new ArgumentOutOfRangeException(nameof(length), "Fixed length must be at least 1.");

            NamespaceId = namespaceId;
            Length = length;
            AlphabetSize = alphabet.Length;
            _alphabet = alphabet.ToCharArray();
            _lookup = new Dictionary<char, int>(AlphabetSize);
            for (int i = 0; i < AlphabetSize; i++)
            {
                if (_lookup.ContainsKey(_alphabet[i]))
                    throw new ArgumentException("Alphabet symbols must be distinct.", nameof(alphabet));
                _lookup[_alphabet[i]] = i;
            }
            SpaceSize = BigInteger.Pow(AlphabetSize, Length);
        }

        public BigInteger Rank(int[] symbolIndices)
        {
            if (symbolIndices == null) throw new ArgumentNullException(nameof(symbolIndices));
            if (symbolIndices.Length != Length)
                throw new ArgumentException("Expected exactly " + Length + " symbols.", nameof(symbolIndices));
            BigInteger value = BigInteger.Zero;
            BigInteger baseK = AlphabetSize;
            for (int i = 0; i < Length; i++)
            {
                int digit = symbolIndices[i];
                if ((uint)digit >= (uint)AlphabetSize)
                    throw new ArgumentOutOfRangeException(nameof(symbolIndices), "Symbol index out of alphabet bounds.");
                value = value * baseK + digit;
            }
            return value;
        }

        public CanonicalAddress AddressOf(int[] symbolIndices) => new CanonicalAddress(NamespaceId, Rank(symbolIndices));

        public BigInteger RankString(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            if (text.Length != Length)
                throw new ArgumentException("Expected string of exact length " + Length + ".", nameof(text));
            int[] digits = new int[Length];
            for (int i = 0; i < Length; i++)
            {
                if (!_lookup.TryGetValue(text[i], out int digit))
                    throw new ArgumentException("Symbol '" + text[i] + "' is not in the namespace alphabet.", nameof(text));
                digits[i] = digit;
            }
            return Rank(digits);
        }

        public CanonicalAddress AddressOfString(string text) => new CanonicalAddress(NamespaceId, RankString(text));

        public int[] Unrank(BigInteger index)
        {
            if (index < 0 || index >= SpaceSize)
                throw new ArgumentOutOfRangeException(nameof(index), "Index exceeds finite fixed-length space size.");
            int[] digits = new int[Length];
            BigInteger remaining = index;
            BigInteger baseK = AlphabetSize;
            for (int pos = Length - 1; pos >= 0; pos--)
            {
                remaining = BigInteger.DivRem(remaining, baseK, out BigInteger rem);
                digits[pos] = (int)rem;
            }
            return digits;
        }

        public string UnrankString(BigInteger index)
        {
            int[] digits = Unrank(index);
            char[] chars = new char[Length];
            for (int i = 0; i < Length; i++) chars[i] = _alphabet[digits[i]];
            return new string(chars);
        }

        public string UnrankAddress(CanonicalAddress address)
        {
            if (!string.Equals(address.NamespaceId, NamespaceId, StringComparison.Ordinal))
                throw new ArgumentException("Address belongs to namespace '" + address.NamespaceId + "', expected '" + NamespaceId + "'.", nameof(address));
            return UnrankString(address.Index);
        }
    }

    /// <summary>
    /// Lazy variable-length finite namespace over strings of length [MinLength, MaxLength]
    /// using cumulative length offsets sum(K^j).
    /// </summary>
    public sealed class BoundedVariableLengthNamespace
    {
        public string NamespaceId { get; }
        public int AlphabetSize { get; }
        public int MinLength { get; }
        public int MaxLength { get; }
        public BigInteger SpaceSize { get; }

        readonly char[] _alphabet;
        readonly Dictionary<char, int> _lookup;

        public BoundedVariableLengthNamespace(string namespaceId, string alphabet, int minLength, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(namespaceId))
                throw new ArgumentException("Namespace id cannot be empty.", nameof(namespaceId));
            if (string.IsNullOrEmpty(alphabet) || alphabet.Length < 2)
                throw new ArgumentException("Alphabet must contain at least 2 symbols.", nameof(alphabet));
            if (minLength < 0)
                throw new ArgumentOutOfRangeException(nameof(minLength));
            if (maxLength < minLength)
                throw new ArgumentOutOfRangeException(nameof(maxLength));

            NamespaceId = namespaceId;
            AlphabetSize = alphabet.Length;
            MinLength = minLength;
            MaxLength = maxLength;
            _alphabet = alphabet.ToCharArray();
            _lookup = new Dictionary<char, int>(AlphabetSize);
            for (int i = 0; i < AlphabetSize; i++)
            {
                if (_lookup.ContainsKey(_alphabet[i]))
                    throw new ArgumentException("Alphabet symbols must be distinct.", nameof(alphabet));
                _lookup[_alphabet[i]] = i;
            }

            BigInteger total = BigInteger.Zero;
            BigInteger pow = BigInteger.Pow(AlphabetSize, MinLength);
            for (int len = MinLength; len <= MaxLength; len++)
            {
                total += pow;
                pow *= AlphabetSize;
            }
            SpaceSize = total;
        }

        public BigInteger RankString(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            if (text.Length < MinLength || text.Length > MaxLength)
                throw new ArgumentOutOfRangeException(nameof(text), "String length is outside bounded range.");

            BigInteger offset = BigInteger.Zero;
            BigInteger pow = BigInteger.Pow(AlphabetSize, MinLength);
            for (int len = MinLength; len < text.Length; len++)
            {
                offset += pow;
                pow *= AlphabetSize;
            }

            BigInteger baseK = AlphabetSize;
            BigInteger local = BigInteger.Zero;
            for (int i = 0; i < text.Length; i++)
            {
                if (!_lookup.TryGetValue(text[i], out int digit))
                    throw new ArgumentException("Symbol '" + text[i] + "' is not in the alphabet.", nameof(text));
                local = local * baseK + digit;
            }
            return offset + local;
        }

        public CanonicalAddress AddressOfString(string text) => new CanonicalAddress(NamespaceId, RankString(text));

        public string UnrankString(BigInteger index)
        {
            if (index < 0 || index >= SpaceSize)
                throw new ArgumentOutOfRangeException(nameof(index), "Index exceeds bounded variable-length space.");

            BigInteger remaining = index;
            BigInteger pow = BigInteger.Pow(AlphabetSize, MinLength);
            int targetLength = MinLength;
            while (targetLength <= MaxLength && remaining >= pow)
            {
                remaining -= pow;
                pow *= AlphabetSize;
                targetLength++;
            }

            if (targetLength == 0) return "";
            char[] chars = new char[targetLength];
            BigInteger baseK = AlphabetSize;
            for (int pos = targetLength - 1; pos >= 0; pos--)
            {
                remaining = BigInteger.DivRem(remaining, baseK, out BigInteger rem);
                chars[pos] = _alphabet[(int)rem];
            }
            return new string(chars);
        }
    }

    /// <summary>
    /// Separately named countably infinite namespace of all finite strings over an alphabet of size K >= 2.
    /// Elements are addressed strictly lazily; the space is never enumerated or exhausted.
    /// </summary>
    public sealed class UnboundedFiniteStringNamespace
    {
        public string NamespaceId { get; }
        public int AlphabetSize { get; }

        readonly char[] _alphabet;
        readonly Dictionary<char, int> _lookup;

        public UnboundedFiniteStringNamespace(string namespaceId, string alphabet)
        {
            if (string.IsNullOrWhiteSpace(namespaceId))
                throw new ArgumentException("Namespace id cannot be empty.", nameof(namespaceId));
            if (string.IsNullOrEmpty(alphabet) || alphabet.Length < 2)
                throw new ArgumentException("Alphabet must contain at least 2 symbols.", nameof(alphabet));

            NamespaceId = namespaceId;
            AlphabetSize = alphabet.Length;
            _alphabet = alphabet.ToCharArray();
            _lookup = new Dictionary<char, int>(AlphabetSize);
            for (int i = 0; i < AlphabetSize; i++)
            {
                if (_lookup.ContainsKey(_alphabet[i]))
                    throw new ArgumentException("Alphabet symbols must be distinct.", nameof(alphabet));
                _lookup[_alphabet[i]] = i;
            }
        }

        public BigInteger RankString(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            BigInteger offset = BigInteger.Zero;
            BigInteger pow = BigInteger.One;
            for (int len = 0; len < text.Length; len++)
            {
                offset += pow;
                pow *= AlphabetSize;
            }

            BigInteger baseK = AlphabetSize;
            BigInteger local = BigInteger.Zero;
            for (int i = 0; i < text.Length; i++)
            {
                if (!_lookup.TryGetValue(text[i], out int digit))
                    throw new ArgumentException("Symbol '" + text[i] + "' is not in the alphabet.", nameof(text));
                local = local * baseK + digit;
            }
            return offset + local;
        }

        public CanonicalAddress AddressOfString(string text) => new CanonicalAddress(NamespaceId, RankString(text));

        public string UnrankString(BigInteger index)
        {
            if (index < 0)
                throw new ArgumentOutOfRangeException(nameof(index), "Index must be non-negative.");

            BigInteger remaining = index;
            BigInteger pow = BigInteger.One;
            int length = 0;
            while (remaining >= pow)
            {
                remaining -= pow;
                pow *= AlphabetSize;
                length++;
            }

            if (length == 0) return "";
            char[] chars = new char[length];
            BigInteger baseK = AlphabetSize;
            for (int pos = length - 1; pos >= 0; pos--)
            {
                remaining = BigInteger.DivRem(remaining, baseK, out BigInteger rem);
                chars[pos] = _alphabet[(int)rem];
            }
            return new string(chars);
        }
    }

    /// <summary>
    /// Reversible zero-based alternating diagonal pairing on nonnegative integers (N x N <-> N)
    /// using exact BigInteger arithmetic (never floating-point sqrt). Kept distinct from finite
    /// dense rectangle indexing.
    /// </summary>
    public static class AlternatingDiagonalPairing
    {
        public static BigInteger Triangular(BigInteger s)
        {
            if (s < 0) throw new ArgumentOutOfRangeException(nameof(s));
            return (s * (s + BigInteger.One)) >> 1;
        }

        public static BigInteger Pair(BigInteger x, BigInteger y)
        {
            if (x < 0) throw new ArgumentOutOfRangeException(nameof(x), "Coordinates must be non-negative.");
            if (y < 0) throw new ArgumentOutOfRangeException(nameof(y), "Coordinates must be non-negative.");
            BigInteger s = x + y;
            return Triangular(s) + (s.IsEven ? x : y);
        }

        public static (BigInteger X, BigInteger Y) Unpair(BigInteger index)
        {
            if (index < 0) throw new ArgumentOutOfRangeException(nameof(index), "Pairing index must be non-negative.");
            BigInteger discriminant = (index << 3) + BigInteger.One;
            BigInteger root = IntegerSqrt(discriminant);
            BigInteger s = (root - BigInteger.One) >> 1;

            while (Triangular(s + BigInteger.One) <= index) s += BigInteger.One;
            while (Triangular(s) > index) s -= BigInteger.One;

            BigInteger offset = index - Triangular(s);
            return s.IsEven ? (offset, s - offset) : (s - offset, offset);
        }

        public static BigInteger PairTuple(params BigInteger[] coordinates)
        {
            if (coordinates == null || coordinates.Length == 0)
                throw new ArgumentException("At least one coordinate is required.", nameof(coordinates));
            for (int i = 0; i < coordinates.Length; i++)
            {
                if (coordinates[i] < 0)
                    throw new ArgumentOutOfRangeException(nameof(coordinates), "All coordinates must be non-negative.");
            }
            BigInteger acc = coordinates[coordinates.Length - 1];
            for (int i = coordinates.Length - 2; i >= 0; i--)
                acc = Pair(coordinates[i], acc);
            return acc;
        }

        public static BigInteger[] UnpairTuple(BigInteger index, int arity)
        {
            if (index < 0) throw new ArgumentOutOfRangeException(nameof(index));
            if (arity < 1) throw new ArgumentOutOfRangeException(nameof(arity));
            var result = new BigInteger[arity];
            BigInteger remaining = index;
            for (int i = 0; i < arity - 1; i++)
            {
                var pair = Unpair(remaining);
                result[i] = pair.X;
                remaining = pair.Y;
            }
            result[arity - 1] = remaining;
            return result;
        }

        /// <summary>
        /// Explicit dense finite-rectangle rank (row-major), separate from unbounded alternating diagonal pairing.
        /// </summary>
        public static BigInteger DenseRectangleRank(BigInteger x, BigInteger y, BigInteger width, BigInteger height)
        {
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
            if (x < 0 || x >= width) throw new ArgumentOutOfRangeException(nameof(x));
            if (y < 0 || y >= height) throw new ArgumentOutOfRangeException(nameof(y));
            return y * width + x;
        }

        public static (BigInteger X, BigInteger Y) DenseRectangleUnrank(BigInteger index, BigInteger width, BigInteger height)
        {
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
            BigInteger area = width * height;
            if (index < 0 || index >= area) throw new ArgumentOutOfRangeException(nameof(index));
            BigInteger y = BigInteger.DivRem(index, width, out BigInteger x);
            return (x, y);
        }

        /// <summary>
        /// Exact integer floor square root for arbitrary-precision BigInteger without floating point.
        /// Uses byte-array bit length estimation compatible with .NET Standard 2.1 and .NET 8.
        /// </summary>
        public static BigInteger IntegerSqrt(BigInteger value)
        {
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            if (value == BigInteger.Zero || value == BigInteger.One) return value;

            byte[] bytes = value.ToByteArray();
            int msb = bytes.Length - 1;
            while (msb > 0 && bytes[msb] == 0) msb--;
            int topByte = bytes[msb];
            int topBits = 0;
            while (topByte > 0)
            {
                topBits++;
                topByte >>= 1;
            }
            int bitLength = msb * 8 + topBits;
            BigInteger x = BigInteger.One << ((bitLength + 1) >> 1);
            while (true)
            {
                BigInteger next = (x + value / x) >> 1;
                if (next >= x) return x;
                x = next;
            }
        }
    }
}
