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

        public static IReadOnlyList<AbstractEvent> SynchroP(DeterministicFiniteAutomaton automaton, ResetQuery query) =>
            Run(automaton, query, Strategy.SynchroP);

        public static IReadOnlyList<AbstractEvent> SynchroPL(DeterministicFiniteAutomaton automaton, ResetQuery query) =>
            Run(automaton, query, Strategy.SynchroPL);

        private enum Strategy
        {
            Eppstein,
            Greedy,
            Cycle,
            Natarajan,
            SynchroP,
            SynchroPL
        }

        private static IReadOnlyList<AbstractEvent> Run(DeterministicFiniteAutomaton automaton, ResetQuery query, Strategy strategy)
        {
            if (query != null && !query.Singleton)
                throw new ArgumentException("Reset heuristics produce a singleton image. Leave ResetQuery.Singleton at its default.", nameof(query));
            if (query != null && query.Into != null)
                throw new ArgumentException("Reset heuristics do not target a prescribed state. Use ShortestResetWord for ResetQuery.Into.", nameof(query));

            var indexed = IndexedAutomaton.Create(automaton);
            var enabled = query?.Enabled;
            var alphabet = Alphabet(indexed, query?.Alphabet);
            var graph = PairGraph.Build(indexed, alphabet, enabled);
            var set = query?.From == null ? indexed.AllStates() : indexed.SetOf(query.From);
            if (set.Count <= 1)
                return Array.Empty<AbstractEvent>();

            var word = new List<int>();
            var seen = new HashSet<BitSet> { set };
            var guard = indexed.StateCount * indexed.StateCount + indexed.StateCount + 2;
            var builder = new BitSet.Builder(indexed.StateCount);
            while (set.Count > 1)
            {
                if (--guard < 0)
                    throw new InvalidOperationException("The reset heuristic did not reduce the image.");
                List<int> step;
                switch (strategy)
                {
                    case Strategy.Eppstein:
                        step = EppsteinStep(indexed, graph, set, enabled);
                        break;
                    case Strategy.Natarajan:
                        step = NatarajanStep(indexed, graph, set, enabled);
                        break;
                    case Strategy.Greedy:
                        step = OneLetter(indexed, set, alphabet, enabled, builder) ?? EppsteinStep(indexed, graph, set, enabled);
                        break;
                    case Strategy.Cycle:
                        step = OneLetter(indexed, set, alphabet, enabled, builder)
                            ?? CycleStep(indexed, set, alphabet, enabled, builder)
                            ?? EppsteinStep(indexed, graph, set, enabled);
                        break;
                    case Strategy.SynchroP:
                        step = PotentialStep(indexed, graph, set, alphabet, enabled, builder, lookahead: false)
                            ?? EppsteinStep(indexed, graph, set, enabled);
                        break;
                    default:
                        step = PotentialStep(indexed, graph, set, alphabet, enabled, builder, lookahead: true)
                            ?? EppsteinStep(indexed, graph, set, enabled);
                        break;
                }

                if (step == null || !TryApply(indexed, set, step, enabled, builder, out var next))
                    return null;
                var progressed = next.Count < set.Count || (next.Count == set.Count && !seen.Contains(next));
                if (!progressed)
                {
                    if (strategy == Strategy.Eppstein || strategy == Strategy.Natarajan)
                        return null;
                    step = EppsteinStep(indexed, graph, set, enabled);
                    if (step == null || !TryApply(indexed, set, step, enabled, builder, out next) || next.Count >= set.Count)
                        return null;
                }

                seen.Add(next);
                word.AddRange(step);
                set = next;
            }

            var events = new AbstractEvent[word.Count];
            for (var i = 0; i < word.Count; i++)
                events[i] = indexed.Events[word[i]];
            return events;
        }

        private static List<int> EppsteinStep(IndexedAutomaton indexed, PairGraph graph, BitSet set, Func<AbstractState, AbstractEvent, bool> enabled)
        {
            var states = set.ToList();
            var best = int.MaxValue;
            var pairs = new List<(int dist, int i, int j)>();
            for (var a = 0; a < states.Count; a++)
            {
                for (var b = a + 1; b < states.Count; b++)
                {
                    var dist = graph.Distance(states[a], states[b]);
                    if (dist < 0) continue;
                    pairs.Add((dist, states[a], states[b]));
                    if (dist < best) best = dist;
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
            var builder = new BitSet.Builder(indexed.StateCount);
            foreach (var pair in pairs)
            {
                if (!graph.TryMergeWord(pair.i, pair.j, letters)) continue;
                if (TryApply(indexed, set, letters, enabled, builder, out var next) && next.Count < set.Count)
                    return new List<int>(letters);
            }

            return null;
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

        private static List<int> CycleStep(
            IndexedAutomaton indexed,
            BitSet set,
            IReadOnlyList<int> alphabet,
            Func<AbstractState, AbstractEvent, bool> enabled,
            BitSet.Builder builder)
        {
            List<int> best = null;
            foreach (var rotate in alphabet)
            {
                if (rotate < 0) continue;
                var current = set;
                var prefix = new List<int>();
                for (var k = 1; k <= indexed.StateCount; k++)
                {
                    if (!indexed.TryImage(current, rotate, enabled, builder)) break;
                    current = builder.ToSet();
                    prefix.Add(rotate);
                    if (current.Count < set.Count)
                    {
                        Consider(prefix, ref best);
                        break;
                    }

                    foreach (var reduce in alphabet)
                    {
                        if (reduce < 0) continue;
                        if (!indexed.TryImage(current, reduce, enabled, builder)) continue;
                        if (builder.ToSet().Count >= current.Count) continue;
                        var candidate = new List<int>(prefix) { reduce };
                        Consider(candidate, ref best);
                    }

                    if (current.Equals(set)) break;
                }
            }

            return best;
        }

        private static List<int> PotentialStep(
            IndexedAutomaton indexed,
            PairGraph graph,
            BitSet set,
            IReadOnlyList<int> alphabet,
            Func<AbstractState, AbstractEvent, bool> enabled,
            BitSet.Builder builder,
            bool lookahead)
        {
            var currentPhi = Phi(graph, set, indexed.StateCount);
            List<int> bestWord = null;
            var bestPhi = currentPhi;
            var bestSize = set.Count;

            void Consider(List<int> letters, BitSet image)
            {
                if (image.Count > set.Count || image.Equals(set)) return;
                var phi = Phi(graph, image, indexed.StateCount);
                if (image.Count == set.Count && phi >= currentPhi) return;
                var better = bestWord == null
                    || image.Count < bestSize
                    || (image.Count == bestSize && phi < bestPhi)
                    || (image.Count == bestSize && phi == bestPhi && letters.Count < bestWord.Count);
                if (!better) return;
                bestPhi = phi;
                bestSize = image.Count;
                bestWord = new List<int>(letters);
            }

            foreach (var first in alphabet)
            {
                if (first < 0) continue;
                if (!indexed.TryImage(set, first, enabled, builder)) continue;
                var once = builder.ToSet();
                Consider(new List<int> { first }, once);
                if (!lookahead) continue;
                foreach (var second in alphabet)
                {
                    if (second < 0) continue;
                    if (!indexed.TryImage(once, second, enabled, builder)) continue;
                    Consider(new List<int> { first, second }, builder.ToSet());
                }
            }

            return bestWord;
        }

        private static long Phi(PairGraph graph, BitSet set, int n)
        {
            var states = set.ToList();
            var sentinel = (long)n * n + 5;
            long total = 0;
            for (var a = 0; a < states.Count; a++)
            {
                for (var b = a + 1; b < states.Count; b++)
                {
                    var dist = graph.Distance(states[a], states[b]);
                    total += dist < 0 ? sentinel : dist;
                }
            }

            return total;
        }

        private static void Consider(List<int> candidate, ref List<int> best)
        {
            if (best == null || candidate.Count < best.Count)
                best = new List<int>(candidate);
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
