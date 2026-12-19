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
            query?.CancellationToken.ThrowIfCancellationRequested();
            var indexed = IndexedAutomaton.Create(automaton);
            return Shortest(indexed, query);
        }

        public static WordSearchResult Shortest(IndexedAutomaton indexed, ResetQuery query)
        {
            query ??= new ResetQuery();
            var frontier = new ResetFrontier(indexed, query, query.CancellationToken);
            var source = frontier.Source;
            var budget = query.NodeBudget;
            if (frontier.Goal(source))
                return new WordSearchResult(true, true, 1, Array.Empty<AbstractEvent>());

            var parent = new Dictionary<BitSet, Link>();
            parent[source] = Link.Start;
            var level = new List<BitSet> { source };
            while (level.Count > 0)
            {
                var following = new List<BitSet>();
                foreach (var (set, ev, next) in frontier.Expand(level))
                {
                    if (parent.ContainsKey(next)) continue;
                    parent[next] = new Link(set, ev);
                    if (frontier.Goal(next))
                        return new WordSearchResult(true, true, parent.Count, Word(indexed, parent, next));
                    if (budget.HasValue && parent.Count > budget.Value)
                        return new WordSearchResult(false, false, parent.Count, Array.Empty<AbstractEvent>());
                    following.Add(next);
                }
                level = following;
            }

            return new WordSearchResult(false, true, parent.Count, Array.Empty<AbstractEvent>());
        }

        internal static List<AbstractEvent> Word(IndexedAutomaton indexed, Dictionary<BitSet, Link> parent, BitSet goal)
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

        internal sealed class Link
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
