namespace UltraDES.Synchronization
{
    /// <summary>
    /// Immutable bit vector used as a power-set node. Equality compares capacity and set bits.
    /// </summary>
    public sealed class BitSet
    {
        private readonly ulong[] _words;
        private readonly int _hash;

        /// <summary>Gets the number of set bits.</summary>
        public int Count { get; }

        /// <summary>Gets the exclusive upper bound on bit indices.</summary>
        public int Capacity { get; }

        private BitSet(ulong[] words, int count, int capacity, int hash)
        {
            _words = words;
            Count = count;
            Capacity = capacity;
            _hash = hash;
        }

        /// <summary>Creates a set from zero-based indices, ignoring duplicates.</summary>
        public static BitSet FromIndices(int capacity, IEnumerable<int> indices)
        {
            if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            if (indices == null) throw new ArgumentNullException(nameof(indices));
            var builder = new Builder(capacity);
            foreach (var i in indices)
            {
                if ((uint)i >= (uint)capacity) throw new ArgumentOutOfRangeException(nameof(indices));
                builder.Add(i);
            }
            return builder.ToSet();
        }

        /// <summary>Tests whether the specified bit is set.</summary>
        public bool Contains(int bit)
        {
            if ((uint)bit >= (uint)Capacity) throw new ArgumentOutOfRangeException(nameof(bit));
            return (_words[bit >> 6] & (1UL << (bit & 63))) != 0;
        }

        /// <summary>Tests inclusion in another set of the same capacity.</summary>
        public bool IsSubsetOf(BitSet other)
        {
            CheckCapacity(other);
            var n = _words.Length;
            for (var i = 0; i < n; i++)
            {
                if ((_words[i] & ~other._words[i]) != 0)
                    return false;
            }

            return true;
        }

        /// <summary>Counts the bits set in either of two sets of the same capacity.</summary>
        public int UnionCount(BitSet other)
        {
            CheckCapacity(other);
            var n = _words.Length;
            var count = 0;
            for (var i = 0; i < n; i++)
                count += Pop(_words[i] | other._words[i]);
            return count;
        }

        private void CheckCapacity(BitSet other)
        {
            if (other == null) throw new ArgumentNullException(nameof(other));
            if (Capacity != other.Capacity) throw new ArgumentException("Set capacities must match.", nameof(other));
        }

        /// <summary>Returns the set indices in ascending order.</summary>
        public List<int> ToList()
        {
            var list = new List<int>(Count);
            for (var w = 0; w < _words.Length; w++)
            {
                var word = _words[w];
                while (word != 0)
                {
                    var bit = TrailingZero(word);
                    list.Add((w << 6) + bit);
                    word &= word - 1;
                }
            }

            return list;
        }

        /// <inheritdoc/>
        public override bool Equals(object obj)
        {
            if (ReferenceEquals(this, obj)) return true;
            var other = obj as BitSet;
            if (other == null || _hash != other._hash || Count != other.Count || Capacity != other.Capacity)
                return false;
            for (var i = 0; i < _words.Length; i++)
            {
                if (_words[i] != other._words[i]) return false;
            }

            return true;
        }

        /// <inheritdoc/>
        public override int GetHashCode() => _hash;

        private static int Pop(ulong x)
        {
            var n = 0;
            while (x != 0)
            {
                x &= x - 1;
                n++;
            }

            return n;
        }

        private static int TrailingZero(ulong x)
        {
            var n = 0;
            while ((x & 1UL) == 0)
            {
                x >>= 1;
                n++;
            }

            return n;
        }

        private static int HashOf(ulong[] words)
        {
            unchecked
            {
                var hash = 17;
                for (var i = 0; i < words.Length; i++)
                    hash = (hash * 31) ^ words[i].GetHashCode();
                return hash;
            }
        }

        internal sealed class Builder
        {
            private readonly ulong[] _words;
            private readonly int _capacity;
            private int _count;

            public Builder(int capacity)
            {
                _capacity = capacity;
                _words = new ulong[((long)capacity + 63) >> 6];
            }

            public void Clear()
            {
                Array.Clear(_words, 0, _words.Length);
                _count = 0;
            }

            public void Add(int bit)
            {
                var mask = 1UL << (bit & 63);
                var index = bit >> 6;
                if ((_words[index] & mask) == 0)
                {
                    _words[index] |= mask;
                    _count++;
                }
            }

            public BitSet ToSet()
            {
                var copy = new ulong[_words.Length];
                Array.Copy(_words, copy, _words.Length);
                return new BitSet(copy, _count, _capacity, HashOf(copy));
            }
        }
    }

    internal sealed class SetPair
    {
        public SetPair(BitSet a, BitSet b)
        {
            A = a;
            B = b;
            unchecked
            {
                Hash = (a.GetHashCode() * 397) ^ b.GetHashCode();
            }
        }

        public BitSet A { get; }

        public BitSet B { get; }

        public int Hash { get; }

        public override bool Equals(object obj)
        {
            var other = obj as SetPair;
            return other != null && Hash == other.Hash && A.Equals(other.A) && B.Equals(other.B);
        }

        public override int GetHashCode() => Hash;
    }

    internal sealed class IntMap
    {
        public IntMap(int[] map)
        {
            Map = map;
            unchecked
            {
                var hash = 17;
                for (var i = 0; i < map.Length; i++)
                    hash = (hash * 31) ^ map[i];
                Hash = hash;
            }
        }

        public int[] Map { get; }

        public int Hash { get; }

        public override bool Equals(object obj)
        {
            var other = obj as IntMap;
            if (other == null || other.Hash != Hash || other.Map.Length != Map.Length)
                return false;
            for (var i = 0; i < Map.Length; i++)
            {
                if (Map[i] != other.Map[i]) return false;
            }

            return true;
        }

        public override int GetHashCode() => Hash;
    }
}
