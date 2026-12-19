namespace UltraDES.Synchronization
{
    /// <summary>
    /// Pair (square) automaton restricted to letters defined at both states.
    /// Distances are shortest careful words that merge a pair. Time and space are O(|Σ| n²).
    /// </summary>
    internal sealed class PairGraph
    {
        private readonly IndexedAutomaton _automaton;
        private readonly Func<UltraDES.AbstractState, UltraDES.AbstractEvent, bool> _enabled;
        private readonly int[] _distance;
        private readonly int[] _first;
        private readonly int _n;

        private PairGraph(
            IndexedAutomaton automaton,
            Func<UltraDES.AbstractState, UltraDES.AbstractEvent, bool> enabled,
            int[] distance,
            int[] first)
        {
            _automaton = automaton;
            _enabled = enabled;
            _distance = distance;
            _first = first;
            _n = automaton.StateCount;
        }

        public static PairGraph Build(
            IndexedAutomaton automaton,
            IReadOnlyList<int> alphabet,
            Func<UltraDES.AbstractState, UltraDES.AbstractEvent, bool> enabled,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var n = automaton.StateCount;
            var distance = new int[n * n];
            var first = new int[n * n];
            for (var i = 0; i < distance.Length; i++)
            {
                distance[i] = -1;
                first[i] = -1;
            }

            if (n <= 1 || alphabet.Count == 0)
                return new PairGraph(automaton, enabled, distance, first);

            var reverse = new List<Edge>[n * n];
            var queue = new Queue<int>();

            for (var p = 0; p < n; p++)
            {
                for (var r = p + 1; r < n; r++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    foreach (var ev in alphabet)
                    {
                        if (ev < 0) continue;
                        if (!automaton.IsDefined(p, ev, enabled) || !automaton.IsDefined(r, ev, enabled))
                            continue;
                        var a = automaton.Delta(p, ev);
                        var b = automaton.Delta(r, ev);
                        if (a == b)
                        {
                            if (distance[(p * n) + r] < 0)
                            {
                                Set(distance, first, n, p, r, 1, ev);
                                queue.Enqueue((p * n) + r);
                            }
                        }
                        else
                        {
                            AddReverse(reverse, (a * n) + b, p, r, ev);
                        }
                    }
                }
            }

            while (queue.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var code = queue.Dequeue();
                var a = code / n;
                var b = code % n;
                Relax(reverse, distance, first, queue, n, (a * n) + b, distance[code]);
                Relax(reverse, distance, first, queue, n, (b * n) + a, distance[code]);
            }

            cancellationToken.ThrowIfCancellationRequested();
            return new PairGraph(automaton, enabled, distance, first);
        }

        public bool AllPairsSynchronizable()
        {
            for (var p = 0; p < _n; p++)
            {
                for (var r = p + 1; r < _n; r++)
                {
                    if (_distance[(p * _n) + r] < 0) return false;
                }
            }

            return true;
        }

        public int Distance(int i, int j)
        {
            if (i == j) return 0;
            return _distance[(i * _n) + j];
        }

        /// <summary>
        /// Image of every state under the shortest merging word of every pair.
        /// Index (pair · n + state), with pair = i·n + j. A value of -1 means the word is undefined there.
        /// Built in O(n³) from the shortest-path forest, which is the second stage of Eppstein's O(n³ + |Σ| n²) bound.
        /// </summary>
        public int[] MaterializePairImages(CancellationToken cancellationToken = default)
        {
            var image = new int[_n * _n * _n];
            for (var i = 0; i < image.Length; i++)
                image[i] = -1;

            var pairs = new List<int>();
            for (var i = 0; i < _n; i++)
            {
                for (var j = i + 1; j < _n; j++)
                {
                    if (_distance[(i * _n) + j] > 0)
                        pairs.Add((i * _n) + j);
                }
            }

            pairs.Sort((left, right) =>
            {
                var byDistance = _distance[left].CompareTo(_distance[right]);
                return byDistance != 0 ? byDistance : left.CompareTo(right);
            });

            foreach (var code in pairs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var i = code / _n;
                var j = code % _n;
                var ev = _first[code];
                if (ev < 0) continue;
                var nextI = _automaton.Delta(i, ev);
                var nextJ = _automaton.Delta(j, ev);
                for (var state = 0; state < _n; state++)
                {
                    if (!_automaton.IsDefined(state, ev, _enabled))
                        continue;
                    var mid = _automaton.Delta(state, ev);
                    var dest = nextI == nextJ ? mid : image[((nextI * _n) + nextJ) * _n + mid];
                    image[(code * _n) + state] = dest;
                    image[(((j * _n) + i) * _n) + state] = dest;
                }
            }

            return image;
        }

        public bool TryMergeWord(int i, int j, List<int> letters)
        {
            letters.Clear();
            if (i == j) return true;
            if (_distance[(i * _n) + j] < 0) return false;
            var guard = _n * _n + 2;
            while (i != j)
            {
                if (--guard < 0) return false;
                var ev = _first[(i * _n) + j];
                if (ev < 0) return false;
                if (!_automaton.IsDefined(i, ev, _enabled) || !_automaton.IsDefined(j, ev, _enabled))
                    return false;
                letters.Add(ev);
                i = _automaton.Delta(i, ev);
                j = _automaton.Delta(j, ev);
            }

            return true;
        }

        private static void Set(int[] distance, int[] first, int n, int p, int r, int dist, int ev)
        {
            distance[(p * n) + r] = dist;
            distance[(r * n) + p] = dist;
            first[(p * n) + r] = ev;
            first[(r * n) + p] = ev;
        }

        private static void AddReverse(List<Edge>[] reverse, int code, int p, int r, int ev)
        {
            var list = reverse[code];
            if (list == null)
            {
                list = new List<Edge>();
                reverse[code] = list;
            }

            list.Add(new Edge(p, r, ev));
        }

        private static void Relax(List<Edge>[] reverse, int[] distance, int[] first, Queue<int> queue, int n, int imageCode, int imageDistance)
        {
            var list = reverse[imageCode];
            if (list == null) return;
            foreach (var edge in list)
            {
                var code = (edge.P * n) + edge.R;
                if (distance[code] >= 0) continue;
                Set(distance, first, n, edge.P, edge.R, imageDistance + 1, edge.Event);
                queue.Enqueue(code);
            }
        }

        private readonly struct Edge
        {
            public Edge(int p, int r, int ev)
            {
                P = p;
                R = r;
                Event = ev;
            }

            public int P { get; }

            public int R { get; }

            public int Event { get; }
        }
    }
}
