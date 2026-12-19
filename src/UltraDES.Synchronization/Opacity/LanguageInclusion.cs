using UltraDES;

namespace UltraDES.Synchronization
{
    internal static class LanguageInclusion
    {
        public static InclusionResult Projected(
            IndexedAutomaton left,
            BitSet leftSeed,
            IndexedAutomaton right,
            BitSet rightSeed,
            IEnumerable<AbstractEvent> observable,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var obsSet = new HashSet<AbstractEvent>(observable ?? Array.Empty<AbstractEvent>());
            var observations = new List<AbstractEvent>();
            var seen = new HashSet<AbstractEvent>();
            foreach (var ev in obsSet)
            {
                if (!left.ContainsEvent(ev) && !right.ContainsEvent(ev)) continue;
                if (seen.Add(ev)) observations.Add(ev);
            }

            observations.Sort((a, b) => string.CompareOrdinal(a.ToString(), b.ToString()));

            var leftUnobs = Unobservable(left, obsSet);
            var rightUnobs = Unobservable(right, obsSet);
            var start = new SetPair(Close(left, leftSeed, leftUnobs, cancellationToken), Close(right, rightSeed, rightUnobs, cancellationToken));
            var parent = new Dictionary<SetPair, Parent>();
            parent[start] = Parent.Root;
            var queue = new Queue<SetPair>();
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var node = queue.Dequeue();
                if (node.A.Count > 0 && node.B.Count == 0)
                    return new InclusionResult(false, Path(parent, node));

                foreach (var ev in observations)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var leftImage = Move(left, node.A, ev);
                    if (leftImage.Count == 0) continue;
                    var rightImage = Move(right, node.B, ev);
                    var next = new SetPair(Close(left, leftImage, leftUnobs, cancellationToken), Close(right, rightImage, rightUnobs, cancellationToken));
                    if (parent.ContainsKey(next)) continue;
                    parent[next] = new Parent(node, ev);
                    queue.Enqueue(next);
                }
            }

            return new InclusionResult(true, Array.Empty<AbstractEvent>());
        }

        private static int[] Unobservable(IndexedAutomaton automaton, HashSet<AbstractEvent> observable)
        {
            var list = new List<int>();
            for (var i = 0; i < automaton.EventCount; i++)
            {
                if (!observable.Contains(automaton.Events[i]))
                    list.Add(i);
            }

            return list.ToArray();
        }

        private static BitSet Close(IndexedAutomaton automaton, BitSet seed, int[] unobservable, CancellationToken cancellationToken)
        {
            var seen = new bool[automaton.StateCount];
            var stack = seed.ToList();
            var builder = new BitSet.Builder(automaton.StateCount);
            foreach (var state in stack)
            {
                seen[state] = true;
                builder.Add(state);
            }

            for (var p = 0; p < stack.Count; p++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var state = stack[p];
                foreach (var ev in unobservable)
                {
                    if (!automaton.IsDefined(state, ev, null)) continue;
                    var next = automaton.Delta(state, ev);
                    if (seen[next]) continue;
                    seen[next] = true;
                    stack.Add(next);
                    builder.Add(next);
                }
            }

            return builder.ToSet();
        }

        private static BitSet Move(IndexedAutomaton automaton, BitSet set, AbstractEvent ev)
        {
            var builder = new BitSet.Builder(automaton.StateCount);
            var index = automaton.EventIndex(ev);
            if (index < 0) return builder.ToSet();
            foreach (var state in set.ToList())
            {
                if (!automaton.IsDefined(state, index, null)) continue;
                builder.Add(automaton.Delta(state, index));
            }

            return builder.ToSet();
        }

        private static IReadOnlyList<AbstractEvent> Path(Dictionary<SetPair, Parent> parent, SetPair node)
        {
            var word = new List<AbstractEvent>();
            var current = node;
            while (true)
            {
                var link = parent[current];
                if (link.Previous == null) break;
                word.Add(link.Event);
                current = link.Previous;
            }

            word.Reverse();
            return word;
        }

        private sealed class Parent
        {
            public static readonly Parent Root = new Parent(null, null);

            public Parent(SetPair previous, AbstractEvent ev)
            {
                Previous = previous;
                Event = ev;
            }

            public SetPair Previous { get; }

            public AbstractEvent Event { get; }
        }
    }
}
