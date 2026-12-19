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

            var token = query?.CancellationToken ?? default;
            token.ThrowIfCancellationRequested();
            var indexed = IndexedAutomaton.Create(automaton);
            var enabled = query?.Enabled;
            var alphabet = Alphabet(indexed, query?.Alphabet);
            var n = indexed.StateCount;
            var active = query?.From == null ? indexed.AllStates().ToList() : indexed.SetOf(query.From).ToList();
            SortByName(indexed, active);
            if (active.Count <= 1)
                return Array.Empty<AbstractEvent>();

            var table = MergeTable.Build(indexed, alphabet, enabled, token);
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
                        token.ThrowIfCancellationRequested();
                        var i = active[a];
                        var j = active[b];
                        var candidate = table.Word(i, j);
                        if (candidate == null || candidate.Length == 0)
                            continue;
                        if (!TryApply(indexed, active, candidate, enabled, builder, token, out var image))
                            continue;
                        long thisCost;
                        switch (cost)
                        {
                            case SynchroCost.PairwiseDelta:
                                thisCost = table.PairwiseDelta(active, candidate, i, j, token);
                                break;
                            case SynchroCost.ImagePotential:
                                thisCost = table.Phi(image, token);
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

                if (!found || !TryApply(indexed, active, bestWord, enabled, builder, token, out var next) || next.Count >= active.Count)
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
            CancellationToken token,
            out List<int> image)
        {
            var current = BitSet.FromIndices(indexed.StateCount, states);
            foreach (var ev in word)
            {
                var defined = indexed.TryImage(current, ev, enabled, builder);
                token.ThrowIfCancellationRequested();
                if (!defined)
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
            private readonly PairGraph _graph;
            private readonly int[][] _word;

            private MergeTable(IndexedAutomaton indexed, PairGraph graph, int[][] word)
            {
                _indexed = indexed;
                _n = indexed.StateCount;
                _graph = graph;
                _word = word;
            }

            public static MergeTable Build(
                IndexedAutomaton indexed,
                IReadOnlyList<int> alphabet,
                Func<AbstractState, AbstractEvent, bool> enabled,
                CancellationToken token)
            {
                var n = indexed.StateCount;
                var graph = PairGraph.Build(indexed, alphabet, enabled, token);
                var first = new int[n * n];
                // A reverse BFS determines lengths, but its discovery order need not match
                // forward BFS. The first distance-decreasing letter gives exactly that tie break.
                for (var i = 0; i < n; i++)
                {
                    for (var j = i + 1; j < n; j++)
                    {
                        token.ThrowIfCancellationRequested();
                        var distance = graph.Distance(i, j);
                        if (distance < 0) return null;
                        foreach (var ev in alphabet)
                        {
                            if (ev < 0 || !indexed.IsDefined(i, ev, enabled) || !indexed.IsDefined(j, ev, enabled)) continue;
                            if (graph.Distance(indexed.Delta(i, ev), indexed.Delta(j, ev)) != distance - 1) continue;
                            first[i * n + j] = first[j * n + i] = ev;
                            break;
                        }
                    }
                }

                var word = new int[n * n][];
                Parallel.For(0, word.Length, new ParallelOptions { CancellationToken = token }, pair =>
                {
                    var i = pair / n;
                    var j = pair % n;
                    if (i >= j) return;
                    var letters = new int[graph.Distance(i, j)];
                    word[pair] = word[j * n + i] = letters;
                    for (var k = 0; k < letters.Length; k++)
                    {
                        token.ThrowIfCancellationRequested();
                        var ev = first[i * n + j];
                        letters[k] = ev;
                        i = indexed.Delta(i, ev);
                        j = indexed.Delta(j, ev);
                    }
                });
                return new MergeTable(indexed, graph, word);
            }

            public int[] Word(int i, int j) => _word[(i * _n) + j];

            public long Phi(IReadOnlyList<int> states, CancellationToken token)
            {
                long total = 0;
                for (var a = 0; a < states.Count; a++)
                {
                    token.ThrowIfCancellationRequested();
                    for (var b = a + 1; b < states.Count; b++)
                        total += _graph.Distance(states[a], states[b]);
                }

                return total;
            }

            public long PairwiseDelta(IReadOnlyList<int> states, IReadOnlyList<int> word, int chosenI, int chosenJ, CancellationToken token)
            {
                long total = 0;
                for (var a = 0; a < states.Count; a++)
                {
                    for (var b = a + 1; b < states.Count; b++)
                    {
                        token.ThrowIfCancellationRequested();
                        var i = states[a];
                        var j = states[b];
                        if ((i == chosenI && j == chosenJ) || (i == chosenJ && j == chosenI))
                            continue;
                        var before = _graph.Distance(i, j);
                        var left = i;
                        var right = j;
                        for (var k = 0; k < word.Count; k++)
                        {
                            left = _indexed.Delta(left, word[k]);
                            right = _indexed.Delta(right, word[k]);
                        }

                        var after = _graph.Distance(left, right);
                        total += after - before;
                    }
                }

                return total;
            }
        }
    }
}
