namespace UltraDES.Synchronization
{
    // The same reach construction serves hidden observations and adversarial interleavings.
    // In reverse, edges prepend a letter and hidden reach collects predecessors.
    internal sealed class ClosedSubsetSearch
    {
        private readonly IndexedAutomaton _plant;
        private readonly int[] _letters;
        private readonly List<int>[] _hidden;
        private readonly bool _reverse;
        private readonly CancellationToken _token;

        internal ClosedSubsetSearch(IndexedAutomaton plant, int[] letters, CancellationToken token, bool reverse = false)
        {
            _plant = plant;
            _letters = letters;
            _reverse = reverse;
            _token = token;
            _hidden = new List<int>[plant.StateCount];
            foreach (var ev in Enumerable.Range(0, plant.EventCount).Except(letters))
            {
                token.ThrowIfCancellationRequested();
                for (var q = 0; q < plant.StateCount; q++)
                {
                    var dest = plant.Delta(q, ev);
                    if (dest < 0) continue;
                    (_hidden[reverse ? dest : q] ??= new List<int>()).Add(reverse ? q : dest);
                }
            }
        }

        internal bool Truncated { get; private set; }

        internal IEnumerable<Node> Explore(BitSet seed, bool careful = false, int? budget = null,
            int? maxDepth = null, Action<Node, int, Node> edge = null)
        {
            Truncated = false;
            var root = new Node(Close(seed), null, -1);
            if (root.Set.Count == 0) yield break;
            var seen = new Dictionary<BitSet, Node> { [root.Set] = root };
            var queue = new Queue<Node>();
            queue.Enqueue(root);
            yield return root;

            var image = new BitSet.Builder(_plant.StateCount);
            while (queue.Count > 0)
            {
                _token.ThrowIfCancellationRequested();
                var current = queue.Dequeue();
                if (current.Depth == maxDepth) continue;
                foreach (var ev in _letters)
                {
                    _token.ThrowIfCancellationRequested();
                    if (careful)
                    {
                        if (!_plant.TryImage(current.Set, ev, null, image)) continue;
                    }
                    else
                    {
                        image.Clear();
                        for (var q = 0; q < _plant.StateCount; q++)
                        {
                            var dest = _plant.Delta(q, ev);
                            if (dest >= 0 && current.Set.Contains(_reverse ? dest : q))
                                image.Add(_reverse ? q : dest);
                        }
                    }

                    var next = Close(image.ToSet());
                    if (next.Count == 0) continue;
                    if (!seen.TryGetValue(next, out var child))
                    {
                        if (seen.Count == budget)
                        {
                            Truncated = true;
                            yield break;
                        }

                        child = new Node(next, current, ev);
                        seen.Add(next, child);
                        queue.Enqueue(child);
                        yield return child;
                    }

                    edge?.Invoke(current, ev, child);
                }
            }
        }

        private BitSet Close(BitSet seed)
        {
            _token.ThrowIfCancellationRequested();
            if (seed.Count == 0 || seed.Count == _plant.StateCount || _letters.Length == _plant.EventCount)
                return seed;

            var states = seed.ToList();
            var seen = new bool[_plant.StateCount];
            foreach (var q in states) seen[q] = true;
            for (var i = 0; i < states.Count; i++)
            {
                var neighbors = _hidden[states[i]];
                if (neighbors == null) continue;
                foreach (var q in neighbors)
                {
                    if (seen[q]) continue;
                    seen[q] = true;
                    states.Add(q);
                }
            }

            return states.Count == seed.Count ? seed : BitSet.FromIndices(_plant.StateCount, states);
        }

        internal sealed class Node
        {
            private readonly Node _parent;
            private readonly int _ev;

            internal Node(BitSet set, Node parent, int ev)
            {
                Set = set;
                _parent = parent;
                _ev = ev;
                Depth = parent == null ? 0 : parent.Depth + 1;
            }

            internal BitSet Set { get; }
            internal int Depth { get; }

            internal AbstractEvent[] Word(IndexedAutomaton plant, bool reverse = false)
            {
                var word = new AbstractEvent[Depth];
                for (var n = this; n._parent != null; n = n._parent)
                    word[reverse ? Depth - n.Depth : n.Depth - 1] = plant.Events[n._ev];
                return word;
            }
        }
    }
}
