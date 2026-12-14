using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// Operations from Chapter 5 of Alves, "Aplicação de autômatos sincronizáveis na segurança de
    /// sistemas a eventos discretos", PhD thesis, UFMG, 2020: completion by self-loops, the
    /// resynchronization search, and the reconfiguration search.
    /// </summary>
    public static class LegacySynchronization
    {
        /// <summary>
        /// Completes a partial automaton by a self-loop wherever an event of <paramref name="alphabet"/>
        /// is undefined. Events outside the automaton's own alphabet are the private events of the other
        /// components and become self-loops as well.
        /// </summary>
        /// <param name="automaton">The partial component or closed loop.</param>
        /// <param name="alphabet">
        /// The alphabet of the completed automaton. Null uses <see cref="DeterministicFiniteAutomaton.Events"/>.
        /// </param>
        /// <returns>A complete automaton on that alphabet. The original is not modified.</returns>
        /// <remarks>
        /// <para>
        /// This is Definition 5.1.1 (a component against the global alphabet) and Definition 5.2.1
        /// (the closed loop K_C). A self-loop is a false event: the implementation ignores it and the
        /// state does not change. Complexity: O(|Q| |Σ| + |δ|).
        /// </para>
        /// </remarks>
        public static DeterministicFiniteAutomaton CompleteWithSelfLoops(
            this DeterministicFiniteAutomaton automaton,
            IEnumerable<AbstractEvent> alphabet = null)
        {
            if (automaton == null) throw new ArgumentNullException(nameof(automaton));
            var events = new List<AbstractEvent>();
            var seen = new HashSet<AbstractEvent>();
            foreach (var ev in alphabet ?? automaton.Events)
            {
                if (seen.Add(ev)) events.Add(ev);
            }

            foreach (var ev in automaton.Events)
            {
                if (seen.Add(ev)) events.Add(ev);
            }

            var transitions = new List<Transition>();
            var defined = new HashSet<StateEvent>();
            foreach (var transition in automaton.Transitions)
            {
                transitions.Add(transition);
                defined.Add(new StateEvent(transition.Origin, transition.Trigger));
            }

            foreach (var state in automaton.States)
            {
                foreach (var ev in events)
                {
                    if (defined.Add(new StateEvent(state, ev)))
                        transitions.Add(new Transition(state, ev, state));
                }
            }

            return new DeterministicFiniteAutomaton(transitions, automaton.InitialState, automaton.Name + "+complete");
        }

        /// <summary>
        /// Algorithm 1 of the thesis: breadth-first search on the power automaton for a word that drives
        /// every state into <paramref name="synchronizedStates"/>.
        /// </summary>
        /// <param name="automaton">The complete system T. Self-loops should already have been added.</param>
        /// <param name="synchronizedStates">The safe set Q_s. The search stops when the image is contained in this set.</param>
        /// <param name="alphabet">Letters in the order they are tried. Null uses the automaton alphabet.</param>
        /// <param name="useHeuristic">
        /// When true, a successor is kept only when its match |image ∩ Q_s| / |image| does not fall.
        /// The thesis notes that the heuristic can miss a word; pass false to explore every reachable subset.
        /// </param>
        /// <param name="maxFrontier">
        /// Optional cap on the frontier, as suggested in Section 5.1.2. Null means no cap.
        /// </param>
        /// <returns>
        /// A resynchronization word. <see cref="WordSearchResult.Nodes"/> is the number of subsets stored.
        /// <see cref="WordSearchResult.Exhausted"/> is false when the frontier cap stops the search.
        /// </returns>
        /// <remarks>
        /// <para>
        /// Reference: Alves, thesis, 2020, Definition 5.1.3, Definition 5.1.4 and Algorithm 1
        /// (Section 5.1.1). The same search was presented at the IFAC World Congress 2020.
        /// Match is compared by cross-multiplication, so the test <c>match_d &lt; match_o</c> does not use
        /// floating point. The frontier is a list in insertion order and the first accepted letter wins.
        /// Complexity: O(|Σ| · |subsets visited| · |Q|) time. Without the heuristic every reachable subset
        /// is eligible, at most 2^|Q| − 1 of them.
        /// </para>
        /// </remarks>
        public static WordSearchResult ResynchronizationWord(
            this DeterministicFiniteAutomaton automaton,
            IEnumerable<AbstractState> synchronizedStates,
            IEnumerable<AbstractEvent> alphabet = null,
            bool useHeuristic = true,
            int? maxFrontier = null)
        {
            if (automaton == null) throw new ArgumentNullException(nameof(automaton));
            var indexed = IndexedAutomaton.Create(automaton);
            var safe = indexed.SetOf(synchronizedStates);
            var letters = LetterIndices(indexed, alphabet);
            var start = indexed.AllStates();
            if (start.Count == 0)
                return new WordSearchResult(false, true, 0, Array.Empty<AbstractEvent>());
            if (Contained(start, safe))
                return new WordSearchResult(true, true, 1, Array.Empty<AbstractEvent>());

            return FrontierSearch(indexed, letters, start, safe, useHeuristic, target: null, synchronization: false, maxFrontier);
        }

        /// <summary>
        /// Algorithm 2 of the thesis: breadth-first search on the power automaton for a word that collapses
        /// every state to a single state. The optional target asks for that particular state (for example the
        /// initial state of a reconfiguration).
        /// </summary>
        /// <param name="automaton">The complete automaton K_C.</param>
        /// <param name="alphabet">Letters in the order they are tried. Null uses the automaton alphabet.</param>
        /// <param name="target">
        /// When set, the search returns only a word whose image is this state. The size heuristic is then
        /// turned off, because it returns the first singleton it sees and can discard the path to
        /// <paramref name="target"/>.
        /// </param>
        /// <param name="useHeuristic">
        /// When true, a successor is kept only while its cardinality does not exceed the smallest cardinality
        /// accepted so far, and that minimum is updated immediately (Algorithm 2, line 18). The thesis warns
        /// that this branch-and-bound can miss a synchronizing word.
        /// </param>
        /// <param name="maxFrontier">Optional frontier cap from Section 5.1.2.</param>
        /// <returns>A synchronizing word of the completed automaton, or a failed search.</returns>
        /// <remarks>
        /// <para>
        /// Reference: Alves, thesis, 2020, Definition 5.2.2 and Algorithm 2 (Section 5.2.1). Presented at
        /// WODES 2020. Complexity: O(|Σ| · |subsets visited| · |Q|). The exact power-set reset already in
        /// <see cref="SynchronizationExtensions.ShortestResetWord"/> is the fallback the thesis points to
        /// when the heuristic fails.
        /// </para>
        /// </remarks>
        public static WordSearchResult SynchronizationWord(
            this DeterministicFiniteAutomaton automaton,
            IEnumerable<AbstractEvent> alphabet = null,
            AbstractState target = null,
            bool useHeuristic = true,
            int? maxFrontier = null)
        {
            if (automaton == null) throw new ArgumentNullException(nameof(automaton));
            var indexed = IndexedAutomaton.Create(automaton);
            var letters = LetterIndices(indexed, alphabet);
            var start = indexed.AllStates();
            int? targetIndex = null;
            if (target != null) targetIndex = indexed.IndexOf(target);
            if (start.Count <= 1 && (targetIndex == null || (start.Count == 1 && start.Contains(targetIndex.Value))))
                return new WordSearchResult(true, true, 1, Array.Empty<AbstractEvent>());

            var heuristic = useHeuristic && targetIndex == null;
            return FrontierSearch(indexed, letters, start, safe: null, heuristic, targetIndex, synchronization: true, maxFrontier);
        }

        private static WordSearchResult FrontierSearch(
            IndexedAutomaton indexed,
            IReadOnlyList<int> letters,
            BitSet start,
            BitSet safe,
            bool useHeuristic,
            int? target,
            bool synchronization,
            int? maxFrontier)
        {
            var path = new Dictionary<BitSet, List<int>> { [start] = new List<int>() };
            var frontier = new List<BitSet> { start };
            var builder = new BitSet.Builder(indexed.StateCount);
            var minSize = start.Count;
            var capped = false;

            while (frontier.Count > 0)
            {
                var nextFrontier = new List<BitSet>();
                foreach (var origin in frontier)
                {
                    var originMatch = safe == null ? 0 : Overlap(origin, safe);
                    foreach (var ev in letters)
                    {
                        if (ev < 0 || !indexed.TryImage(origin, ev, null, builder)) continue;
                        var destination = builder.ToSet();
                        if (destination.Count == 0 || path.ContainsKey(destination)) continue;

                        if (synchronization)
                        {
                            if (useHeuristic && destination.Count > minSize) continue;
                            if (useHeuristic && destination.Count < minSize) minSize = destination.Count;
                        }
                        else if (useHeuristic && safe != null && !MatchDoesNotFall(origin, originMatch, destination, safe))
                        {
                            continue;
                        }

                        var word = new List<int>(path[origin]) { ev };
                        path[destination] = word;
                        if (IsGoal(destination, safe, target, synchronization))
                        {
                            return new WordSearchResult(true, true, path.Count, Materialize(indexed, word));
                        }

                        if (maxFrontier.HasValue && nextFrontier.Count >= maxFrontier.Value)
                        {
                            capped = true;
                            continue;
                        }

                        nextFrontier.Add(destination);
                    }
                }

                frontier = nextFrontier;
            }

            return new WordSearchResult(false, !capped, path.Count, Array.Empty<AbstractEvent>());
        }

        private static bool IsGoal(BitSet destination, BitSet safe, int? target, bool synchronization)
        {
            if (synchronization)
            {
                if (destination.Count != 1) return false;
                if (target == null) return true;
                return destination.Contains(target.Value);
            }

            return Contained(destination, safe);
        }

        private static bool Contained(BitSet set, BitSet safe)
        {
            return set.Count > 0 && set.IsSubsetOf(safe);
        }

        private static bool MatchDoesNotFall(BitSet origin, int originOverlap, BitSet destination, BitSet safe)
        {
            var destinationOverlap = Overlap(destination, safe);
            return (long)destinationOverlap * origin.Count >= (long)originOverlap * destination.Count;
        }

        private static int Overlap(BitSet set, BitSet safe)
        {
            var count = 0;
            foreach (var bit in set.ToList())
            {
                if (safe.Contains(bit)) count++;
            }

            return count;
        }

        private static List<int> LetterIndices(IndexedAutomaton indexed, IEnumerable<AbstractEvent> alphabet)
        {
            var list = new List<int>();
            foreach (var ev in alphabet ?? (IEnumerable<AbstractEvent>)indexed.Events)
                list.Add(indexed.EventIndex(ev));
            return list;
        }

        private static IReadOnlyList<AbstractEvent> Materialize(IndexedAutomaton indexed, List<int> word)
        {
            var events = new AbstractEvent[word.Count];
            for (var i = 0; i < word.Count; i++)
                events[i] = indexed.Events[word[i]];
            return events;
        }

        private readonly struct StateEvent
        {
            public StateEvent(AbstractState state, AbstractEvent ev)
            {
                State = state;
                Event = ev;
            }

            private AbstractState State { get; }

            private AbstractEvent Event { get; }

            public override bool Equals(object obj)
            {
                if (!(obj is StateEvent other)) return false;
                return State.Equals(other.State) && Event.Equals(other.Event);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    return (State.GetHashCode() * 397) ^ Event.GetHashCode();
                }
            }
        }
    }
}
