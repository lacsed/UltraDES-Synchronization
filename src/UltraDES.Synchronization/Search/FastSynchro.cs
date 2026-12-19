using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>Greedy reset using shortest pair distances.</summary>
    public static class FastSynchro
    {
        /// <summary>Finds a careful reset word by minimizing the sum of pair distances after one letter.</summary>
        /// <param name="automaton">The complete or partial automaton.</param>
        /// <param name="query">Optional source, alphabet and guard. The goal must be an arbitrary singleton.</param>
        /// <param name="cancellationToken">Cancels the search independently of the query token.</param>
        /// <returns>A reset word, or null if this heuristic cannot find one.</returns>
        /// <remarks>
        /// FastSynchro variant after Kudłacik, Roman and Wagner, “Effective synchronizing algorithms”,
        /// Expert Systems with Applications 39 (2012), 11746–11757. Alphabet order resolves ties. At a
        /// local minimum, append a shortest word for a closest pair. Thus either cardinality decreases or
        /// the nonnegative integer potential strictly decreases at fixed cardinality. This guarantees
        /// termination with a reset on complete synchronizing automata; a partial transition may block a merge.
        /// For k letters, t greedy rounds and L output letters, time is O(k n² (1 + t) + n L) and space
        /// is O(k n² + L), using a single reverse pair search.
        /// </remarks>
        public static IReadOnlyList<AbstractEvent> FastSynchroResetWord(
            this DeterministicFiniteAutomaton automaton,
            ResetQuery query = null,
            CancellationToken cancellationToken = default)
        {
            query ??= new ResetQuery();
            using var linked = ResetFrontier.Link(query, ref cancellationToken);
            if (!query.Singleton || query.Into != null)
                throw new ArgumentException("FastSynchro requires an unrestricted singleton goal.", nameof(query));

            var indexed = IndexedAutomaton.Create(automaton);
            var active = query.From == null ? indexed.AllStates() : indexed.SetOf(query.From);
            if (active.Count == 0) return null;
            if (active.Count == 1) return Array.Empty<AbstractEvent>();
            var alphabet = ResetFrontier.Alphabet(indexed, query);
            var graph = PairGraph.Build(indexed, alphabet, query.Enabled, cancellationToken);
            var word = new List<AbstractEvent>();
            var builder = new BitSet.Builder(indexed.StateCount);
            var merge = new List<int>();
            while (active.Count > 1)
            {
                var best = Potential(active, out var closest);
                if (best == long.MaxValue) return null;
                BitSet chosen = null;
                var letter = -1;
                foreach (var ev in alphabet)
                {
                    var defined = indexed.TryImage(active, ev, query.Enabled, builder);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!defined) continue;
                    var image = builder.ToSet();
                    var score = Potential(image, out _);
                    if (score >= best) continue;
                    chosen = image;
                    best = score;
                    letter = ev;
                    if (best == 0) break;
                }

                if (chosen != null)
                {
                    active = chosen;
                    word.Add(indexed.Events[letter]);
                    continue;
                }

                if (!graph.TryMergeWord(closest.Left, closest.Right, merge)) return null;
                foreach (var ev in merge)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!indexed.TryImage(active, ev, query.Enabled, builder)) return null;
                    active = builder.ToSet();
                    word.Add(indexed.Events[ev]);
                }
            }
            cancellationToken.ThrowIfCancellationRequested();
            return word;

            long Potential(BitSet set, out (int Left, int Right) pair)
            {
                var states = set.ToList();
                var minimum = int.MaxValue;
                pair = default;
                long total = 0;
                for (var i = 0; i < states.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    for (var j = i + 1; j < states.Count; j++)
                    {
                        var distance = graph.Distance(states[i], states[j]);
                        if (distance < 0) return long.MaxValue;
                        total += distance;
                        if (distance >= minimum) continue;
                        minimum = distance;
                        pair = (states[i], states[j]);
                    }
                }
                return total;
            }
        }
    }
}
