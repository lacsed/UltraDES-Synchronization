using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// Careful power-set breadth-first search for a shortest reset word, a shortest word into a
    /// subset, or a shortest word that resets a designated set of states.
    /// </summary>
    internal static class ResetSearch
    {
        public static WordSearchResult Shortest(DeterministicFiniteAutomaton automaton, ResetQuery query)
        {
            var indexed = IndexedAutomaton.Create(automaton);
            return Shortest(indexed, query);
        }

        public static WordSearchResult Shortest(IndexedAutomaton indexed, ResetQuery query)
        {
            if (query != null && !query.Singleton && query.Into == null)
                throw new ArgumentException("A word into a subset needs ResetQuery.Into.", nameof(query));

            var enabled = query?.Enabled;
            var alphabet = AlphabetIndices(indexed, query?.Alphabet);
            var source = query?.From == null ? indexed.AllStates() : indexed.SetOf(query.From);
            var into = query?.Into == null ? null : indexed.SetOf(query.Into);
            var singleton = query == null || query.Singleton;
            var budget = query?.NodeBudget;

            if (Goal(source, into, singleton))
                return new WordSearchResult(true, true, 1, Array.Empty<AbstractEvent>());

            var parent = new Dictionary<BitSet, Link>();
            parent[source] = Link.Start;
            var queue = new Queue<BitSet>();
            queue.Enqueue(source);
            var builder = new BitSet.Builder(indexed.StateCount);

            while (queue.Count > 0)
            {
                var set = queue.Dequeue();
                foreach (var ev in alphabet)
                {
                    if (ev < 0) continue;
                    if (!indexed.TryImage(set, ev, enabled, builder)) continue;
                    var next = builder.ToSet();
                    if (parent.ContainsKey(next)) continue;
                    parent[next] = new Link(set, ev);
                    if (Goal(next, into, singleton))
                        return new WordSearchResult(true, true, parent.Count, Word(indexed, parent, next));
                    if (budget.HasValue && parent.Count > budget.Value)
                        return new WordSearchResult(false, false, parent.Count, Array.Empty<AbstractEvent>());
                    queue.Enqueue(next);
                }
            }

            return new WordSearchResult(false, true, parent.Count, Array.Empty<AbstractEvent>());
        }

        private static bool Goal(BitSet set, BitSet into, bool singleton)
        {
            if (set.Count == 0) return false;
            if (into != null && !set.IsSubsetOf(into)) return false;
            if (singleton && set.Count != 1) return false;
            return true;
        }

        private static List<int> AlphabetIndices(IndexedAutomaton indexed, IEnumerable<AbstractEvent> alphabet)
        {
            var events = alphabet == null ? (IEnumerable<AbstractEvent>)indexed.Events : alphabet;
            var list = new List<int>();
            foreach (var ev in events)
                list.Add(indexed.EventIndex(ev));
            return list;
        }

        private static IReadOnlyList<AbstractEvent> Word(IndexedAutomaton indexed, Dictionary<BitSet, Link> parent, BitSet goal)
        {
            var letters = new List<AbstractEvent>();
            var current = goal;
            while (true)
            {
                var link = parent[current];
                if (link.Previous == null) break;
                letters.Add(indexed.Events[link.Event]);
                current = link.Previous;
            }

            letters.Reverse();
            return letters;
        }

        private sealed class Link
        {
            public static readonly Link Start = new Link(null, -1);

            public Link(BitSet previous, int ev)
            {
                Previous = previous;
                Event = ev;
            }

            public BitSet Previous { get; }

            public int Event { get; }
        }
    }
}
