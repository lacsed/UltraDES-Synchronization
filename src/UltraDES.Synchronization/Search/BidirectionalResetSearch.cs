using UltraDES;
using Link = UltraDES.Synchronization.ResetSearch.Link;

namespace UltraDES.Synchronization
{
    /// <summary>Exact careful reset by forward images and backward preimages.</summary>
    public static class BidirectionalResetSearch
    {
        /// <summary>Finds a shortest careful word satisfying the reset query by bidirectional breadth-first search.</summary>
        /// <param name="automaton">The complete or partial automaton.</param>
        /// <param name="query">Source, alphabet, guard, target and search options. Null resets all states.</param>
        /// <param name="cancellationToken">Cancels the search independently of the query token.</param>
        /// <returns>A shortest word, possibly empty, or null if none exists. Ties may differ from forward search.</returns>
        /// <exception cref="SynchronizationBudgetException">The two parent maps exceeded the node budget.</exception>
        /// <remarks>
        /// Kisielewicz, Kowalski and Szykuła, “Computing the shortest reset words of synchronizing automata”
        /// (2013/2015). A backward set contains exactly the states admitting its suffix into the target.
        /// Undefined or disabled transitions contribute nothing to a preimage. Only minimal forward and
        /// maximal backward sets survive at each depth. With k letters and M stored nodes (at most twice
        /// 2^n), linear inclusion scans cost O(k n M²) time in the worst case, with O(k n M) working space.
        /// </remarks>
        public static IReadOnlyList<AbstractEvent> ShortestResetWordBidirectional(
            this DeterministicFiniteAutomaton automaton,
            ResetQuery query = null,
            CancellationToken cancellationToken = default)
        {
            query ??= new ResetQuery();
            using var linked = ResetFrontier.Link(query, ref cancellationToken);
            var indexed = IndexedAutomaton.Create(automaton);
            var search = new ResetFrontier(indexed, query, cancellationToken);
            if (search.Goal(search.Source)) return Array.Empty<AbstractEvent>();
            if (search.Source.Count == 0) return null;

            var forward = new Side(false);
            var backward = new Side(true);
            forward.Add(search.Source, Link.Start);
            foreach (var target in search.Targets())
            {
                cancellationToken.ThrowIfCancellationRequested();
                backward.Add(target, Link.Start);
                CheckBudget();
            }

            // Each step raises the sum of the two depths by one. A meeting with a shallower
            // opposite node would already have yielded a word at a smaller depth sum.
            var reverse = false;
            while (forward.Level.Count != 0 && backward.Level.Count != 0)
            {
                var side = reverse ? backward : forward;
                var opposite = reverse ? forward : backward;
                var distinct = new HashSet<BitSet>();
                var candidates = search.Expand(side.Level, reverse)
                    .Where(edge => !side.Parents.ContainsKey(edge.Set) && distinct.Add(edge.Set))
                    .OrderBy(edge => reverse ? -edge.Set.Count : edge.Set.Count);
                side.Level = new List<BitSet>();
                foreach (var (parent, ev, set) in candidates)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (side.Dominated(set, cancellationToken)) continue;
                    side.Add(set, new Link(parent, ev));
                    foreach (var other in opposite.Level)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var prefix = reverse ? other : set;
                        var suffix = reverse ? set : other;
                        if (prefix.Count > suffix.Count || !prefix.IsSubsetOf(suffix)) continue;
                        var word = ResetSearch.Word(indexed, forward.Parents, prefix);
                        for (var link = backward.Parents[suffix]; link.Previous != null; link = backward.Parents[link.Previous])
                            word.Add(indexed.Events[link.Event]);
                        return word;
                    }
                    CheckBudget();
                }

                // Alternate comparable levels, but avoid expanding a rapidly growing frontier
                // when the opposite direction can advance much more cheaply.
                if (forward.Level.Count > 2L * backward.Level.Count) reverse = true;
                else if (backward.Level.Count > 2L * forward.Level.Count) reverse = false;
                else reverse = !reverse;
            }
            return null;

            void CheckBudget()
            {
                var count = forward.Parents.Count + backward.Parents.Count;
                if (query.NodeBudget is int budget && count > budget)
                    throw new SynchronizationBudgetException(count, budget);
            }
        }

        private sealed class Side
        {
            private readonly bool _reverse;
            private readonly Dictionary<int, List<BitSet>> _bySize = new();
            internal readonly Dictionary<BitSet, Link> Parents = new();
            internal List<BitSet> Level = new();

            internal Side(bool reverse) => _reverse = reverse;

            internal void Add(BitSet set, Link link)
            {
                Level.Add(set);
                Parents.Add(set, link);
                if (!_bySize.TryGetValue(set.Count, out var bucket))
                    _bySize.Add(set.Count, bucket = new List<BitSet>());
                bucket.Add(set);
            }

            // Size order puts all possible dominators first, including those at equal depth.
            internal bool Dominated(BitSet set, CancellationToken token)
            {
                foreach (var bucket in _bySize)
                {
                    if (_reverse ? bucket.Key <= set.Count : bucket.Key >= set.Count) continue;
                    foreach (var prior in bucket.Value)
                    {
                        token.ThrowIfCancellationRequested();
                        if (_reverse ? set.IsSubsetOf(prior) : prior.IsSubsetOf(set)) return true;
                    }
                }
                return false;
            }
        }
    }
}
