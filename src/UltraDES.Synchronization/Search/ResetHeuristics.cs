using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// Reset-word heuristics. Each one returns some careful reset word of the requested state set,
    /// not necessarily a shortest one. They assume the caller wants an arbitrary singleton image.
    /// </summary>
    internal static class ResetHeuristics
    {
        public static IReadOnlyList<AbstractEvent> Eppstein(DeterministicFiniteAutomaton automaton, ResetQuery query) =>
            Run(automaton, query, Strategy.Eppstein);

        public static IReadOnlyList<AbstractEvent> Greedy(DeterministicFiniteAutomaton automaton, ResetQuery query) =>
            Run(automaton, query, Strategy.Greedy);

        public static IReadOnlyList<AbstractEvent> Cycle(DeterministicFiniteAutomaton automaton, ResetQuery query) =>
            Run(automaton, query, Strategy.Cycle);

        public static IReadOnlyList<AbstractEvent> Natarajan(DeterministicFiniteAutomaton automaton, ResetQuery query) =>
            Run(automaton, query, Strategy.Natarajan);

        private enum Strategy
        {
            Eppstein,
            Greedy,
            Cycle,
            Natarajan
        }

        private static IReadOnlyList<AbstractEvent> Run(DeterministicFiniteAutomaton automaton, ResetQuery query, Strategy strategy)
        {
            if (query != null && !query.Singleton)
                throw new ArgumentException("Reset heuristics produce a singleton image. Leave ResetQuery.Singleton at its default.", nameof(query));
            if (query != null && query.Into != null)
                throw new ArgumentException("Reset heuristics do not target a prescribed state. Use ShortestResetWord for ResetQuery.Into.", nameof(query));

            var token = query?.CancellationToken ?? default;
            token.ThrowIfCancellationRequested();
            var indexed = IndexedAutomaton.Create(automaton);
            var enabled = query?.Enabled;
            var alphabet = Alphabet(indexed, query?.Alphabet);
            var graph = PairGraph.Build(indexed, alphabet, enabled, token);
            var set = query?.From == null ? indexed.AllStates() : indexed.SetOf(query.From);
            if (set.Count <= 1)
                return Array.Empty<AbstractEvent>();

            var word = new List<int>();
            var seen = new HashSet<BitSet> { set };
            var guard = indexed.StateCount * indexed.StateCount + indexed.StateCount + 2;
            var builder = new BitSet.Builder(indexed.StateCount);
            var pairImages = graph.MaterializePairImages(token);
            while (set.Count > 1)
            {
                token.ThrowIfCancellationRequested();
                if (--guard < 0)
                    throw new InvalidOperationException("The reset heuristic did not reduce the image.");
                List<int> step;
                switch (strategy)
                {
                    case Strategy.Eppstein:
                        step = EppsteinStep(indexed, graph, pairImages, set);
                        break;
                    case Strategy.Natarajan:
                        step = NatarajanStep(indexed, graph, set, enabled);
                        break;
                    case Strategy.Greedy:
                        step = OneLetter(indexed, set, alphabet, enabled, builder)
                            ?? EppsteinStep(indexed, graph, pairImages, set);
                        break;
                    case Strategy.Cycle:
                        step = TrahtmanCycle(indexed, graph, pairImages, set, enabled);
                        break;
                    default:
                        throw new InvalidOperationException("Unknown reset heuristic.");
                }

                if (step == null || !TryApply(indexed, set, step, enabled, builder, out var next))
                    return null;
                var progressed = next.Count < set.Count || (next.Count == set.Count && !seen.Contains(next));
                if (!progressed)
                {
                    if (strategy == Strategy.Eppstein || strategy == Strategy.Natarajan)
                        return null;
                    step = EppsteinStep(indexed, graph, pairImages, set);
                    if (step == null || !TryApply(indexed, set, step, enabled, builder, out next) || next.Count >= set.Count)
                        return null;
                }

                token.ThrowIfCancellationRequested();
                seen.Add(next);
                word.AddRange(step);
                set = next;
            }

            var events = new AbstractEvent[word.Count];
            for (var i = 0; i < word.Count; i++)
                events[i] = indexed.Events[word[i]];
            return events;
        }

        private static List<int> EppsteinStep(
            IndexedAutomaton indexed,
            PairGraph graph,
            int[] pairImages,
            BitSet set)
        {
            var states = set.ToList();
            var pairs = new List<(int dist, int i, int j)>();
            for (var a = 0; a < states.Count; a++)
            {
                for (var b = a + 1; b < states.Count; b++)
                {
                    var dist = graph.Distance(states[a], states[b]);
                    if (dist < 0) continue;
                    pairs.Add((dist, states[a], states[b]));
                }
            }

            pairs.Sort((x, y) =>
            {
                var c = x.dist.CompareTo(y.dist);
                if (c != 0) return c;
                c = x.i.CompareTo(y.i);
                return c != 0 ? c : x.j.CompareTo(y.j);
            });

            var letters = new List<int>();
            var n = indexed.StateCount;
            foreach (var pair in pairs)
            {
                if (!graph.TryMergeWord(pair.i, pair.j, letters)) continue;
                if (!TryPairImage(pairImages, n, set, pair.i, pair.j, out var next)) continue;
                if (next.Count < set.Count)
                    return new List<int>(letters);
            }

            return null;
        }

        private static List<int> TrahtmanCycle(
            IndexedAutomaton indexed,
            PairGraph graph,
            int[] pairImages,
            BitSet set,
            Func<AbstractState, AbstractEvent, bool> enabled)
        {
            var once = EppsteinStep(indexed, graph, pairImages, set);
            if (once == null) return null;
            var letters = new List<int>();
            var current = set;
            var builder = new BitSet.Builder(indexed.StateCount);
            while (current.Count > 1)
            {
                if (!TryApply(indexed, current, once, enabled, builder, out var next) || next.Count >= current.Count)
                    break;
                letters.AddRange(once);
                current = next;
            }

            return letters.Count == 0 ? null : letters;
        }

        private static bool TryPairImage(int[] pairImages, int n, BitSet set, int i, int j, out BitSet next)
        {
            var builder = new BitSet.Builder(n);
            var row = ((i * n) + j) * n;
            foreach (var state in set.ToList())
            {
                var dest = pairImages[row + state];
                if (dest < 0)
                {
                    next = null;
                    return false;
                }

                builder.Add(dest);
            }

            next = builder.ToSet();
            return true;
        }

        private static List<int> NatarajanStep(IndexedAutomaton indexed, PairGraph graph, BitSet set, Func<AbstractState, AbstractEvent, bool> enabled)
        {
            var states = set.ToList();
            var letters = new List<int>();
            var builder = new BitSet.Builder(indexed.StateCount);
            for (var a = 0; a < states.Count; a++)
            {
                for (var b = a + 1; b < states.Count; b++)
                {
                    if (!graph.TryMergeWord(states[a], states[b], letters)) continue;
                    if (TryApply(indexed, set, letters, enabled, builder, out var next) && next.Count < set.Count)
                        return new List<int>(letters);
                }
            }

            return null;
        }

        private static List<int> OneLetter(
            IndexedAutomaton indexed,
            BitSet set,
            IReadOnlyList<int> alphabet,
            Func<AbstractState, AbstractEvent, bool> enabled,
            BitSet.Builder builder)
        {
            var best = set.Count;
            var chosen = -1;
            foreach (var ev in alphabet)
            {
                if (ev < 0) continue;
                if (!indexed.TryImage(set, ev, enabled, builder)) continue;
                var image = builder.ToSet();
                if (image.Count < best)
                {
                    best = image.Count;
                    chosen = ev;
                }
            }

            if (chosen < 0) return null;
            return new List<int> { chosen };
        }

        private static bool TryApply(
            IndexedAutomaton indexed,
            BitSet set,
            IReadOnlyList<int> word,
            Func<AbstractState, AbstractEvent, bool> enabled,
            BitSet.Builder builder,
            out BitSet result)
        {
            var current = set;
            result = set;
            foreach (var ev in word)
            {
                if (!indexed.TryImage(current, ev, enabled, builder))
                {
                    result = null;
                    return false;
                }

                current = builder.ToSet();
            }

            result = current;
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
    }
}
