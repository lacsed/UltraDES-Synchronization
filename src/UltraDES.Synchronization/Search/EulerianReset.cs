using System.Numerics;
using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>Eulerian digraph recognition and Kari's uniform-weight reset construction.</summary>
    public static class EulerianReset
    {
        /// <summary>Tests completeness, strong connectivity and equality of in-degree and out-degree.</summary>
        /// <param name="automaton">The automaton, with one edge per state and defined input.</param>
        /// <returns>True if the transition digraph is Eulerian and every input is total.</returns>
        /// <remarks>
        /// J. Kari, "Synchronizing finite automata on Eulerian digraphs", Theoretical Computer Science
        /// 295(1–3), 223–232 (2003). Complexity: O(n(k+1)) time and space including the index,
        /// for n states and k letters.
        /// </remarks>
        public static bool IsEulerian(this DeterministicFiniteAutomaton automaton)
        {
            return IsEulerian(IndexedAutomaton.Create(automaton));
        }

        private static bool IsEulerian(IndexedAutomaton indexed)
        {
            var n = indexed.StateCount;
            if (n == 0) return false;
            var incoming = new int[n];
            for (var q = 0; q < n; q++)
            {
                for (var e = 0; e < indexed.EventCount; e++)
                {
                    var next = indexed.Delta(q, e);
                    if (next < 0) return false;
                    incoming[next]++;
                }
            }

            if (incoming.Any(count => count != indexed.EventCount)) return false;

            // In a balanced graph every cut has equal flow in both directions.
            // Thus the SCC containing 0 cannot reach another SCC without a return path.
            var seen = new bool[n];
            seen[0] = true;
            var reached = new List<int> { 0 };
            for (var i = 0; i < reached.Count; i++)
            {
                for (var e = 0; e < indexed.EventCount; e++)
                {
                    var next = indexed.Delta(reached[i], e);
                    if (seen[next]) continue;
                    seen[next] = true;
                    reached.Add(next);
                }
            }

            return reached.Count == n;
        }

        /// <summary>Constructs a reset word of length at most n² − 3n + 3 for a synchronizing Eulerian DFA.</summary>
        /// <param name="automaton">A complete, strongly connected, balanced DFA.</param>
        /// <param name="cancellationToken">Token used to interrupt the construction.</param>
        /// <returns>A reset witness, or <see cref="SearchStatus.NotFound"/> if the DFA does not synchronize.</returns>
        /// <exception cref="ArgumentException">The automaton is not Eulerian.</exception>
        /// <remarks>
        /// J. Kari, "Synchronizing finite automata on Eulerian digraphs", Theoretical Computer Science
        /// 295(1–3), 223–232 (2003). Start with a one-letter collision. Each strict increase in
        /// preimage weight costs at most n−1 letters, so the total is at most 1 + (n−2)(n−1).
        /// With k letters, at most n−2 expansions each test O(kn) vectors by exact elimination:
        /// O(kn⁴) integer arithmetic operations and O(n² + kn) stored numbers.
        /// </remarks>
        public static ResetSearchResult EulerianResetWord(this DeterministicFiniteAutomaton automaton,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var indexed = IndexedAutomaton.Create(automaton);
            if (!IsEulerian(indexed)) throw new ArgumentException("An Eulerian DFA is required.", nameof(automaton));
            var n = indexed.StateCount;
            var reversed = new List<int>();
            if (n == 1) return new ResetSearchResult(indexed, reversed);

            // Choose a singleton with a growing one-letter preimage. If no such
            // singleton exists, all the letters are permutations.
            var target = -1;
            for (var e = 0; e < indexed.EventCount && target < 0; e++)
            {
                var seen = new bool[n];
                for (var q = 0; q < n; q++)
                {
                    var next = indexed.Delta(q, e);
                    if (seen[next])
                    {
                        target = next;
                        break;
                    }

                    seen[next] = true;
                }
            }

            if (target < 0) return new ResetSearchResult(indexed, null);
            var set = BitSet.FromIndices(n, new[] { target });
            while (set.Count < n)
            {
                set = Expand(indexed, set, reversed, cancellationToken);
                if (set == null) return new ResetSearchResult(indexed, null);
            }

            reversed.Reverse();
            return new ResetSearchResult(indexed, reversed);
        }

        private static BitSet Expand(IndexedAutomaton indexed, BitSet start, List<int> reversed, CancellationToken token)
        {
            var n = indexed.StateCount;
            var basis = new BigInteger[n][];
            AddIndependent(basis, start);
            var nodes = new List<(BitSet Set, int Parent, int Letter)> { (start, -1, -1) };
            var builder = new BitSet.Builder(n);
            for (var i = 0; i < nodes.Count; i++)
            {
                var current = nodes[i].Set;
                for (var e = 0; e < indexed.EventCount; e++)
                {
                    token.ThrowIfCancellationRequested();
                    builder.Clear();
                    for (var q = 0; q < n; q++)
                        if (current.Contains(indexed.Delta(q, e))) builder.Add(q);
                    var next = builder.ToSet();
                    if (next.Count > start.Count)
                    {
                        var offset = reversed.Count;
                        reversed.Add(e);
                        for (var p = i; p > 0; p = nodes[p].Parent) reversed.Add(nodes[p].Letter);
                        reversed.Reverse(offset, reversed.Count - offset);
                        return next;
                    }

                    // Uniform stationarity: the mean preimage size over all letters
                    // equals the current size. A decrease guarantees a growing sibling.
                    if (next.Count == start.Count && AddIndependent(basis, next)) nodes.Add((next, i, e));
                }
            }

            // The span is invariant under every letter and has zero coordinate sum.
            // A reset would give this proper nonempty set a preimage of size zero or n.
            return null;
        }

        // Preimages act linearly on n*indicator(S) - |start|*ones. Until growth,
        // all retained vectors lie in a hyperplane of dimension n-1. Keep original
        // sets for witnesses and primitive integer rows for exact independence tests.
        private static bool AddIndependent(BigInteger[][] basis, BitSet set)
        {
            var n = basis.Length;
            var row = new BigInteger[n];
            for (var q = 0; q < n; q++) row[q] = (set.Contains(q) ? n : 0) - set.Count;
            for (var i = 0; i < n; i++)
            {
                if (row[i].IsZero) continue;
                var pivot = basis[i];
                if (pivot == null)
                {
                    basis[i] = row;
                    return true;
                }

                var factor = row[i];
                var gcd = BigInteger.Zero;
                for (var j = i; j < n; j++)
                {
                    row[j] = pivot[i] * row[j] - factor * pivot[j];
                    gcd = BigInteger.GreatestCommonDivisor(gcd, row[j]);
                }

                if (gcd > BigInteger.One)
                    for (var j = i + 1; j < n; j++) row[j] /= gcd;
            }

            return false;
        }
    }
}
