using UltraDES;
using Triple = (int Left, int Middle, int Right);

namespace UltraDES.Synchronization
{
    /// <summary>Subset synchronization on a cyclic order by Natarajan's modified composition algorithm.</summary>
    public static class NatarajanReset
    {
        /// <summary>Runs Algorithm 2′, first trying a global reset and then searching for an interval witness.</summary>
        /// <param name="automaton">An automaton complete on the chosen letters.</param>
        /// <param name="query">The subset U in From (default: all states), alphabet and guard. The goal must be an arbitrary singleton.</param>
        /// <param name="cyclicOrder">A cyclic enumeration of all states, or null for indexed order, initial state first.</param>
        /// <param name="cancellationToken">Cancels the search independently of the query token.</param>
        /// <returns>A reset of U, or null on failure. The subset phase requires monotonicity in the supplied order.</returns>
        /// <remarks>
        /// B. K. Natarajan, “An algorithmic approach to the automated design of parts orienters”, FOCS 1986,
        /// Fig. 10 and Lemma 2, doi:10.1109/SFCS.1986.5. Algorithm 2 merges arbitrary pairs of the current
        /// range. Algorithm 2′ tries it on the entire state set, even for a proper U. If it fails, a path
        /// must merge two cyclically consecutive members of U while keeping an intervening nonmember distinct.
        /// Monotonicity then forces the complementary interval containing U to collapse. A multi-source BFS
        /// replaces the paper's path search without requiring a shortest global reset. For k letters the
        /// first stage takes O(k n⁴) time, the implicit triple search O(k n³), and space is O(k n² + n³).
        /// </remarks>
        public static IReadOnlyList<AbstractEvent> NatarajanAlgorithm2PrimeResetWord(
            this DeterministicFiniteAutomaton automaton,
            ResetQuery query = null,
            IReadOnlyList<AbstractState> cyclicOrder = null,
            CancellationToken cancellationToken = default)
        {
            query ??= new ResetQuery();
            using var linked = ResetFrontier.Link(query, ref cancellationToken);
            if (!query.Singleton || query.Into != null)
                throw new ArgumentException("Algorithm 2′ requires an unrestricted singleton goal.", nameof(query));

            var indexed = IndexedAutomaton.Create(automaton);
            var cycle = MonotonicReset.CycleOf(indexed, cyclicOrder);
            var subset = query.From == null ? indexed.AllStates() : indexed.SetOf(query.From);
            if (subset.Count == 0) return null;
            if (subset.Count == 1) return Array.Empty<AbstractEvent>();
            var alphabet = ResetFrontier.Alphabet(indexed, query);
            foreach (var ev in alphabet)
            {
                for (var state = 0; state < indexed.StateCount; state++)
                {
                    var defined = indexed.IsDefined(state, ev, query.Enabled);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!defined) return null;
                }
            }

            // The selected letters are total and enabled everywhere. Do not restrict Algorithm 2 to U.
            var global = automaton.NatarajanResetWord(new ResetQuery
            {
                Alphabet = alphabet.Select(ev => indexed.Events[ev]),
                CancellationToken = cancellationToken
            });
            if (global != null || subset.Count == cycle.Count) return global;
            if (!MonotonicReset.IsMonotonic(indexed, alphabet, cycle, null)) return null;

            var queue = new Queue<Triple>();
            var parent = new Dictionary<Triple, (Triple Previous, int Event)>();
            for (var i = 0; i < cycle.Count; i++)
            {
                if (!subset.Contains(cycle[i])) continue;
                var end = i + 1;
                while (!subset.Contains(cycle[end % cycle.Count])) end++;
                for (var j = i + 1; j < end; j++)
                {
                    Triple root = (cycle[i], cycle[j % cycle.Count], cycle[end % cycle.Count]);
                    parent.Add(root, (default, -1));
                    queue.Enqueue(root);
                }
            }

            while (queue.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var node = queue.Dequeue();
                foreach (var ev in alphabet)
                {
                    Triple next = (indexed.Delta(node.Left, ev), indexed.Delta(node.Middle, ev), indexed.Delta(node.Right, ev));
                    // Equal coordinates can never separate again.
                    if (next.Middle == next.Left || next.Middle == next.Right || parent.ContainsKey(next)) continue;
                    parent.Add(next, (node, ev));
                    if (next.Left == next.Right)
                    {
                        var word = new List<AbstractEvent>();
                        for (var link = parent[next]; link.Event >= 0; link = parent[link.Previous])
                            word.Add(indexed.Events[link.Event]);
                        word.Reverse();
                        return word;
                    }
                    queue.Enqueue(next);
                }
            }
            return null;
        }
    }
}
