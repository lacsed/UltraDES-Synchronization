using UltraDES;
using Link = UltraDES.Synchronization.ResetSearch.Link;

namespace UltraDES.Synchronization
{
    /// <summary>Width-limited search for careful reset words.</summary>
    public static class BeamSearchReset
    {
        /// <summary>Searches successive power-set levels, keeping the smallest images at each depth.</summary>
        /// <param name="automaton">The complete or partial automaton.</param>
        /// <param name="beamWidth">Positive maximum number of subsets retained per level.</param>
        /// <param name="maxDepth">Inclusive word length limit, or null for no limit.</param>
        /// <param name="query">Source, alphabet, target, guard, node budget and parallel expansion options.</param>
        /// <param name="cancellationToken">Cancels the search independently of the query token.</param>
        /// <returns>A careful word or null if the beam fails. Neither optimality nor completeness is guaranteed.</returns>
        /// <exception cref="ArgumentOutOfRangeException">The width is not positive or the depth is negative.</exception>
        /// <exception cref="SynchronizationBudgetException">The retained parent map exceeded the query budget.</exception>
        /// <remarks>
        /// Forward adaptation of the bounded subset search of Roman and Szykuła, “Forward and backward
        /// synchronizing algorithms” (2015). Ties use indexed bit order, then discovery order for identical
        /// images. For d levels, width w and k letters, sorting costs O(d k w n log(1 + k w)) time;
        /// the parent map and one candidate level use O((d + k) w n) space.
        /// </remarks>
        public static IReadOnlyList<AbstractEvent> BeamSearchResetWord(
            this DeterministicFiniteAutomaton automaton,
            int beamWidth = 64,
            int? maxDepth = null,
            ResetQuery query = null,
            CancellationToken cancellationToken = default)
        {
            if (beamWidth < 1) throw new ArgumentOutOfRangeException(nameof(beamWidth));
            if (maxDepth < 0) throw new ArgumentOutOfRangeException(nameof(maxDepth));
            query ??= new ResetQuery();
            using var linked = ResetFrontier.Link(query, ref cancellationToken);
            var indexed = IndexedAutomaton.Create(automaton);
            var search = new ResetFrontier(indexed, query, cancellationToken);
            if (search.Goal(search.Source)) return Array.Empty<AbstractEvent>();

            var parents = new Dictionary<BitSet, Link> { [search.Source] = Link.Start };
            var level = new List<BitSet> { search.Source };
            for (var depth = 0; level.Count > 0 && (!maxDepth.HasValue || depth < maxDepth); depth++)
            {
                var candidates = new Dictionary<BitSet, Link>();
                foreach (var (parent, ev, set) in search.Expand(level))
                {
                    if (parents.ContainsKey(set) || candidates.ContainsKey(set)) continue;
                    var link = new Link(parent, ev);
                    if (search.Goal(set))
                    {
                        parents.Add(set, link);
                        return ResetSearch.Word(indexed, parents, set);
                    }
                    candidates.Add(set, link);
                }

                // Only retained sets become visited: a discarded set may be useful at a later depth.
                level = candidates.Keys.ToList();
                level.Sort(Compare);
                cancellationToken.ThrowIfCancellationRequested();
                if (level.Count > beamWidth) level.RemoveRange(beamWidth, level.Count - beamWidth);
                foreach (var set in level)
                {
                    parents.Add(set, candidates[set]);
                    if (query.NodeBudget is int budget && parents.Count > budget)
                        throw new SynchronizationBudgetException(parents.Count, budget);
                }
            }
            return null;
        }

        private static int Compare(BitSet left, BitSet right)
        {
            if (left.Count != right.Count) return left.Count.CompareTo(right.Count);
            for (var i = 0; i < left.Capacity; i++)
                if (left.Contains(i) != right.Contains(i)) return left.Contains(i) ? -1 : 1;
            return 0;
        }
    }
}
