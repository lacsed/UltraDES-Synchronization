using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// Roman's SynchroP and SynchroPL. Phase 1 stores a shortest careful merging word for every pair.
    /// Phase 2 repeatedly appends the merging word of the active pair whose cost is strictly smallest.
    /// </summary>
    internal static class SynchroHeuristics
    {
        public static IReadOnlyList<AbstractEvent> SynchroP(
            DeterministicFiniteAutomaton automaton,
            ResetQuery query,
            SynchroCost cost) =>
            Run(automaton, query, cost, lengthReward: false);

        public static IReadOnlyList<AbstractEvent> SynchroPL(
            DeterministicFiniteAutomaton automaton,
            ResetQuery query,
            SynchroCost cost) =>
            Run(automaton, query, cost, lengthReward: true);

        private static IReadOnlyList<AbstractEvent> Run(
            DeterministicFiniteAutomaton automaton,
            ResetQuery query,
            SynchroCost cost,
            bool lengthReward)
        {
            if (query != null && !query.Singleton)
                throw new ArgumentException("Reset heuristics produce a singleton image. Leave ResetQuery.Singleton at its default.", nameof(query));
            if (query != null && query.Into != null)
                throw new ArgumentException("Reset heuristics do not target a prescribed state. Use ShortestResetWord for ResetQuery.Into.", nameof(query));
            if (!Enum.IsDefined(typeof(SynchroCost), cost))
                throw new ArgumentOutOfRangeException(nameof(cost));

            var indexed = IndexedAutomaton.Create(automaton);
            var enabled = query?.Enabled;
            var alphabet = Alphabet(indexed, query?.Alphabet);
            var n = indexed.StateCount;
            var active = query?.From == null ? indexed.AllStates().ToList() : indexed.SetOf(query.From).ToList();
            SortByName(indexed, active);
            if (active.Count <= 1)
                return Array.Empty<AbstractEvent>();

            var table = MergeTable.Build(indexed, alphabet, enabled);
            if (table == null)
                return null;

            var word = new List<int>();
            var builder = new BitSet.Builder(n);
            var guard = n + 1;
            while (active.Count > 1)
            {
                if (--guard < 0)
                    return null;
                long bestCost = 0;
                int[] bestWord = null;
                var found = false;
                for (var a = 0; a < active.Count; a++)
                {
                    for (var b = a + 1; b < active.Count; b++)
                    {
                        var i = active[a];
                        var j = active[b];
                        var candidate = table.Word(i, j);
                        if (candidate == null || candidate.Length == 0)
                            continue;
                        if (!TryApply(indexed, active, candidate, enabled, builder, out var image))
                            continue;
                        long thisCost;
                        switch (cost)
                        {
                            case SynchroCost.PairwiseDelta:
                                thisCost = table.PairwiseDelta(active, candidate, i, j);
                                break;
                            case SynchroCost.ImagePotential:
                                thisCost = table.Phi(image);
                                break;
                            default:
                                throw new ArgumentOutOfRangeException(nameof(cost));
                        }

                        if (lengthReward)
                            thisCost += candidate.Length;
                        if (!found || thisCost < bestCost)
                        {
                            found = true;
                            bestCost = thisCost;
                            bestWord = candidate;
                        }
                    }
                }

                if (!found || !TryApply(indexed, active, bestWord, enabled, builder, out var next) || next.Count >= active.Count)
                    return null;
                word.AddRange(bestWord);
                SortByName(indexed, next);
                active = next;
            }

            var events = new AbstractEvent[word.Count];
            for (var i = 0; i < word.Count; i++)
                events[i] = indexed.Events[word[i]];
            return events;
        }

        private static void SortByName(IndexedAutomaton indexed, List<int> states)
        {
            states.Sort((left, right) =>
            {
                var byName = string.Compare(
                    indexed.States[left].ToString(),
                    indexed.States[right].ToString(),
                    StringComparison.Ordinal);
                return byName != 0 ? byName : left.CompareTo(right);
            });
        }

        private static bool TryApply(
            IndexedAutomaton indexed,
            IReadOnlyList<int> states,
            IReadOnlyList<int> word,
            Func<AbstractState, AbstractEvent, bool> enabled,
            BitSet.Builder builder,
            out List<int> image)
        {
            var current = BitSet.FromIndices(indexed.StateCount, states);
            foreach (var ev in word)
            {
                if (!indexed.TryImage(current, ev, enabled, builder))
                {
                    image = null;
                    return false;
                }

                current = builder.ToSet();
            }

            image = current.ToList();
            return true;
        }

        private static List<int> Alphabet(IndexedAutomaton indexed, IEnumerable<AbstractEvent> alphabet)
        {
            var events = alphabet == null ? (IEnumerable<AbstractEvent>)indexed.Events : alphabet;
            var list = new List<int>();
            foreach (var ev in events)
                list.Add(indexed.EventIndex(ev));
            return list;
        }

        /// <summary>
        /// Shortest careful merging words. Letters are tried in alphabet order, so an equal-length
        /// alternative is the one a forward breadth-first search discovers first.
        /// </summary>
        private sealed class MergeTable
        {
            private readonly IndexedAutomaton _indexed;
            private readonly int _n;
            private readonly int[] _distance;
            private readonly int[][] _word;

            private MergeTable(IndexedAutomaton indexed, int[] distance, int[][] word)
            {
                _indexed = indexed;
                _n = indexed.StateCount;
                _distance = distance;
                _word = word;
            }

            public static MergeTable Build(
                IndexedAutomaton indexed,
                IReadOnlyList<int> alphabet,
                Func<AbstractState, AbstractEvent, bool> enabled)
            {
                var n = indexed.StateCount;
                var distance = new int[n * n];
                var word = new int[n * n][];
                for (var i = 0; i < distance.Length; i++)
                    distance[i] = -1;
                for (var i = 0; i < n; i++)
                    distance[(i * n) + i] = 0;

                for (var i = 0; i < n; i++)
                {
                    for (var j = i + 1; j < n; j++)
                    {
                        var found = Shortest(indexed, alphabet, enabled, i, j);
                        if (found == null)
                            return null;
                        distance[(i * n) + j] = found.Length;
                        distance[(j * n) + i] = found.Length;
                        word[(i * n) + j] = found;
                        word[(j * n) + i] = found;
                    }
                }

                return new MergeTable(indexed, distance, word);
            }

            public int[] Word(int i, int j) => _word[(i * _n) + j];

            public long Phi(IReadOnlyList<int> states)
            {
                long total = 0;
                for (var a = 0; a < states.Count; a++)
                {
                    for (var b = a + 1; b < states.Count; b++)
                        total += _distance[(states[a] * _n) + states[b]];
                }

                return total;
            }

            public long PairwiseDelta(IReadOnlyList<int> states, IReadOnlyList<int> word, int chosenI, int chosenJ)
            {
                long total = 0;
                for (var a = 0; a < states.Count; a++)
                {
                    for (var b = a + 1; b < states.Count; b++)
                    {
                        var i = states[a];
                        var j = states[b];
                        if ((i == chosenI && j == chosenJ) || (i == chosenJ && j == chosenI))
                            continue;
                        var before = _distance[(i * _n) + j];
                        var left = i;
                        var right = j;
                        for (var k = 0; k < word.Count; k++)
                        {
                            left = _indexed.Delta(left, word[k]);
                            right = _indexed.Delta(right, word[k]);
                        }

                        var after = left == right ? 0 : _distance[(left * _n) + right];
                        total += after - before;
                    }
                }

                return total;
            }

            private static int[] Shortest(
                IndexedAutomaton indexed,
                IReadOnlyList<int> alphabet,
                Func<AbstractState, AbstractEvent, bool> enabled,
                int originI,
                int originJ)
            {
                var queue = new Queue<int>();
                var parentKey = new Dictionary<int, int>();
                var parentLetter = new Dictionary<int, int>();
                var start = Pack(originI, originJ);
                queue.Enqueue(start);
                parentKey[start] = -1;

                while (queue.Count > 0)
                {
                    var code = queue.Dequeue();
                    var left = code >> 16;
                    var right = code & 0xffff;
                    foreach (var ev in alphabet)
                    {
                        if (ev < 0) continue;
                        if (!indexed.IsDefined(left, ev, enabled) || !indexed.IsDefined(right, ev, enabled))
                            continue;
                        var nextLeft = indexed.Delta(left, ev);
                        var nextRight = indexed.Delta(right, ev);
                        if (nextLeft == nextRight)
                            return Reconstruct(parentKey, parentLetter, code, ev);
                        var child = Pack(Math.Min(nextLeft, nextRight), Math.Max(nextLeft, nextRight));
                        if (parentKey.ContainsKey(child))
                            continue;
                        parentKey[child] = code;
                        parentLetter[child] = ev;
                        queue.Enqueue(child);
                    }
                }

                return null;
            }

            private static int[] Reconstruct(Dictionary<int, int> parentKey, Dictionary<int, int> parentLetter, int at, int last)
            {
                var letters = new List<int>();
                var code = at;
                while (parentKey[code] != -1)
                {
                    letters.Add(parentLetter[code]);
                    code = parentKey[code];
                }

                letters.Reverse();
                letters.Add(last);
                return letters.ToArray();
            }

            private static int Pack(int i, int j) => (i << 16) | j;
        }
    }
}
