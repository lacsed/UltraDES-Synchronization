using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>Outcome of a constructive reset or adaptive experiment search.</summary>
    public enum SearchStatus
    {
        /// <summary>A witness was constructed.</summary>
        Found,

        /// <summary>No witness exists under the algorithm's hypotheses.</summary>
        NotFound,

        /// <summary>The node limit prevented a decision.</summary>
        BudgetExceeded
    }

    /// <summary>Result of a constructive reset algorithm. The witness need not be shortest.</summary>
    public sealed class ResetSearchResult
    {
        internal ResetSearchResult(IndexedAutomaton indexed, List<int> word)
        {
            Status = word == null ? SearchStatus.NotFound : SearchStatus.Found;
            Word = word == null ? Array.Empty<AbstractEvent>() : word.ConvertAll(e => indexed.Events[e]).AsReadOnly();
        }

        /// <summary>Gets the outcome of the construction.</summary>
        public SearchStatus Status { get; }

        /// <summary>Gets whether the word resets the entire automaton.</summary>
        public bool Found => Status == SearchStatus.Found;

        /// <summary>Gets the reset word, empty on failure or for a single state.</summary>
        public IReadOnlyList<AbstractEvent> Word { get; }

        /// <summary>Gets the number of input events in the word.</summary>
        public int Length => Word.Count;
    }

    /// <summary>Transition monoid recognition and Trahtman's aperiodic reset construction.</summary>
    public static class AperiodicReset
    {
        /// <summary>Tests whether every word transformation has only fixed points as cycles.</summary>
        /// <param name="automaton">A complete deterministic automaton.</param>
        /// <param name="maxMonoidSize">Positive limit on distinct transformations, including the identity.</param>
        /// <param name="cancellationToken">Token used to interrupt enumeration.</param>
        /// <returns>False on a nontrivial cycle; true only after enumerating the entire monoid.</returns>
        /// <exception cref="ArgumentException">The transition function is partial.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The limit is not positive.</exception>
        /// <exception cref="SynchronizationBudgetException">Another distinct transformation is needed beyond the limit.</exception>
        /// <remarks>
        /// Schützenberger, "On finite monoids having only trivial subgroups" (1965); Cho and Huynh,
        /// "Finite-automaton aperiodicity is PSPACE-complete" (1991). Breadth-first enumeration of m
        /// transformations takes expected O((k+1)nm) time and O(n(m+k)) space for n states and k letters.
        /// </remarks>
        public static bool IsAperiodic(this DeterministicFiniteAutomaton automaton, int maxMonoidSize = 4096,
            CancellationToken cancellationToken = default)
        {
            if (maxMonoidSize < 1) throw new ArgumentOutOfRangeException(nameof(maxMonoidSize));
            cancellationToken.ThrowIfCancellationRequested();
            var indexed = Complete(automaton);
            var identity = Enumerable.Range(0, indexed.StateCount).ToArray();
            var seen = new HashSet<IntMap> { new IntMap(identity) };
            var queue = new Queue<int[]>();
            queue.Enqueue(identity);
            while (queue.Count != 0)
            {
                var map = queue.Dequeue();
                for (var e = 0; e < indexed.EventCount; e++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var next = new int[map.Length];
                    for (var q = 0; q < map.Length; q++) next[q] = indexed.Delta(map[q], e);
                    if (!seen.Add(new IntMap(next))) continue;
                    if (seen.Count > maxMonoidSize)
                        throw new SynchronizationBudgetException(seen.Count, maxMonoidSize);
                    if (HasCycle(next)) return false;
                    queue.Enqueue(next);
                }
            }

            return true;
        }

        private static bool HasCycle(int[] map)
        {
            var visit = new int[map.Length];
            for (var start = 0; start < map.Length; start++)
            {
                var q = start;
                while (visit[q] == 0)
                {
                    visit[q] = start + 1;
                    q = map[q];
                }

                if (visit[q] == start + 1 && map[q] != q) return true;
            }

            return false;
        }

        private static IndexedAutomaton Complete(DeterministicFiniteAutomaton automaton)
        {
            var indexed = IndexedAutomaton.Create(automaton);
            if (!indexed.IsComplete(null))
                throw new ArgumentException("A complete automaton is required.", nameof(automaton));
            return indexed;
        }

        /// <summary>Constructs a reset word of length at most n(n−1)/2 for a synchronizing aperiodic DFA.</summary>
        /// <param name="automaton">A complete DFA, assumed aperiodic. Use <see cref="IsAperiodic"/> to check separately.</param>
        /// <param name="cancellationToken">Token used to interrupt the construction.</param>
        /// <returns>A reset witness, or <see cref="SearchStatus.NotFound"/> if there is no unique sink component.</returns>
        /// <exception cref="ArgumentException">The DFA is partial or the pair order exposes a violation of aperiodicity.</exception>
        /// <remarks>
        /// A. N. Trahtman, "The Černý conjecture for aperiodic automata" (2007), Lemmas 5–6 and
        /// Theorems 1–2. Route the image into the sink SCC, then contract stable orders from sink SCCs
        /// of the off-diagonal square. For n states and k letters, O((k+1)n³) time and O((k+1)n²)
        /// space, including the quotient stack. This does not enumerate the transition monoid.
        /// </remarks>
        public static ResetSearchResult AperiodicResetWord(this DeterministicFiniteAutomaton automaton,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var indexed = Complete(automaton);
            var n = indexed.StateCount;
            var k = indexed.EventCount;
            if (n == 0) return new ResetSearchResult(indexed, null);
            var sink = SinkComponent(n, k, indexed.Delta, cancellationToken);
            var inside = new bool[n];
            foreach (var q in sink) inside[q] = true;

            // With m active states outside the sink, a shortest path from any of them
            // to the sink uses at most n - |sink| - m + 1 edges and removes at least one.
            var word = new List<int>();
            var outside = Enumerable.Range(0, n).Where(q => !inside[q]).ToArray();
            while (outside.Length > 0)
            {
                var path = ShortestPath(n, k, indexed.Delta, outside, inside, cancellationToken);
                if (path == null) return new ResetSearchResult(indexed, null);
                word.AddRange(path);
                outside = outside.Select(q => Follow(q, path, indexed.Delta)).Where(q => !inside[q]).Distinct().ToArray();
            }

            var local = new int[n];
            for (var i = 0; i < sink.Count; i++) local[sink[i]] = i;
            var delta = new int[sink.Count, k];
            for (var i = 0; i < sink.Count; i++)
                for (var e = 0; e < k; e++)
                    delta[i, e] = local[indexed.Delta(sink[i], e)];

            ResetComponent(delta, word, cancellationToken);
            return new ResetSearchResult(indexed, word);
        }

        private static int Follow(int q, List<int> word, Func<int, int, int> delta)
        {
            foreach (var e in word) q = delta(q, e);
            return q;
        }

        private static List<int> ShortestPath(int n, int k, Func<int, int, int> delta,
            IEnumerable<int> starts, bool[] target, CancellationToken token)
        {
            var parent = Enumerable.Repeat(-1, n).ToArray();
            var letter = new int[n];
            var queue = new Queue<int>(starts);
            foreach (var q in queue) parent[q] = q;
            while (queue.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                var q = queue.Dequeue();
                if (target[q])
                {
                    var path = new List<int>();
                    while (parent[q] != q)
                    {
                        path.Add(letter[q]);
                        q = parent[q];
                    }

                    path.Reverse();
                    return path;
                }

                for (var e = 0; e < k; e++)
                {
                    var next = delta(q, e);
                    if (parent[next] != -1) continue;
                    parent[next] = q;
                    letter[next] = e;
                    queue.Enqueue(next);
                }
            }

            return null;
        }

        // The last DFS root in the transpose lies in a sink SCC of the original graph.
        // All and only its component members are reachable from that root (Kosaraju).
        private static List<int> SinkComponent(int n, int k, Func<int, int, int> delta, CancellationToken token)
        {
            var reverse = new List<int>[n];
            for (var q = 0; q < n; q++) reverse[q] = new List<int>();
            for (var q = 0; q < n; q++)
            {
                token.ThrowIfCancellationRequested();
                for (var e = 0; e < k; e++)
                {
                    var next = delta(q, e);
                    if (next >= 0) reverse[next].Add(q);
                }
            }

            var seen = new bool[n];
            var stack = new Stack<int>();
            var root = 0;
            for (var i = 0; i < n; i++)
            {
                if (seen[i]) continue;
                root = i;
                seen[i] = true;
                stack.Push(i);
                while (stack.Count > 0)
                {
                    token.ThrowIfCancellationRequested();
                    foreach (var q in reverse[stack.Pop()])
                    {
                        if (seen[q]) continue;
                        seen[q] = true;
                        stack.Push(q);
                    }
                }
            }

            var component = new List<int> { root };
            Array.Clear(seen, 0, n);
            seen[root] = true;
            for (var i = 0; i < component.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                for (var e = 0; e < k; e++)
                {
                    var next = delta(component[i], e);
                    if (next < 0 || seen[next]) continue;
                    seen[next] = true;
                    component.Add(next);
                }
            }

            return component;
        }

        private static void ResetComponent(int[,] delta, List<int> word, CancellationToken token)
        {
            var layers = new Stack<Order>();
            var k = delta.GetLength(1);
            while (delta.GetLength(0) > 1)
            {
                var order = new Order(delta, token);
                layers.Push(order);
                var quotient = new int[order.ClassCount, k];
                for (var q = 0; q < delta.GetLength(0); q++)
                    for (var e = 0; e < k; e++)
                        quotient[order.Class[q], e] = order.Class[delta[q, e]];
                delta = quotient;
            }

            // The quotient word sends the entire layer into one congruence class.
            // On lifting, synchronize that class and pass its image to the next layer.
            var target = 0;
            while (layers.Count > 0) target = layers.Pop().Collapse(target, word, token);
        }

        private sealed class Order
        {
            private readonly int[,] _delta;
            private readonly bool[] _minimal;
            private readonly bool[] _maximal;
            internal readonly int[] Class;
            internal readonly int ClassCount;

            internal Order(int[,] delta, CancellationToken token)
            {
                _delta = delta;
                var n = delta.GetLength(0);
                // Encode ordered pairs in rows of n-1 entries, skipping the diagonal.
                int Left(int pair) => pair / (n - 1);
                int Right(int pair)
                {
                    var j = pair % (n - 1);
                    return j < Left(pair) ? j : j + 1;
                }

                int Step(int pair, int e)
                {
                    var a = delta[Left(pair), e];
                    var b = delta[Right(pair), e];
                    return a == b ? -1 : a * (n - 1) + (b < a ? b : b - 1);
                }

                // Each edge of this relation maps to another edge or collapses.
                // Its transitive closure is a stable order; its undirected components
                // form a congruence. Neither closure needs to be materialized.
                var pairs = SinkComponent(checked(n * (n - 1)), delta.GetLength(1), Step, token);
                var neighbors = new List<int>[n];
                for (var i = 0; i < n; i++) neighbors[i] = new List<int>();
                _minimal = Enumerable.Repeat(true, n).ToArray();
                _maximal = Enumerable.Repeat(true, n).ToArray();
                foreach (var pair in pairs)
                {
                    var a = Left(pair);
                    var b = Right(pair);
                    neighbors[a].Add(b);
                    neighbors[b].Add(a);
                    _minimal[b] = _maximal[a] = false;
                }

                Class = Enumerable.Repeat(-1, n).ToArray();
                var stack = new Stack<int>();
                for (var i = 0; i < n; i++)
                {
                    if (Class[i] >= 0) continue;
                    Class[i] = ClassCount;
                    stack.Push(i);
                    while (stack.Count > 0)
                    {
                        foreach (var q in neighbors[stack.Pop()])
                        {
                            if (Class[q] >= 0) continue;
                            Class[q] = ClassCount;
                            stack.Push(q);
                        }
                    }

                    ClassCount++;
                }
            }

            private int Step(int q, int e) => _delta[q, e];

            internal int Collapse(int target, List<int> word, CancellationToken token)
            {
                var members = Enumerable.Range(0, Class.Length).Where(q => Class[q] == target).ToArray();
                if (members.Length == 1) return members[0];
                var low = members.Where(q => _minimal[q]).ToArray();
                var high = members.Where(q => _maximal[q]).ToArray();
                var sources = low.Length <= high.Length ? low : high;
                var goals = low.Length <= high.Length ? _maximal : _minimal;

                // Send each original minimum to a global maximum (or dually).
                // Its entire upper cone then coalesces permanently. These cones
                // cover the connected class and overlap along every connecting chain.
                // At most floor(|class|/2) paths of length at most n-1 are needed.
                for (var s = 0; s < sources.Length; s++)
                {
                    var path = ShortestPath(Class.Length, _delta.GetLength(1), Step, new[] { sources[s] }, goals, token);
                    word.AddRange(path);
                    for (var i = 0; i < members.Length; i++) members[i] = Follow(members[i], path, Step);
                    if (members.All(p => p == members[0])) return members[0];
                    for (var i = s + 1; i < sources.Length; i++) sources[i] = Follow(sources[i], path, Step);
                }

                throw new ArgumentException("The pair relation is not an aperiodic order.", "automaton");
            }
        }
    }
}
