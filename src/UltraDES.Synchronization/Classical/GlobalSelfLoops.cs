using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// Events that are a self-loop in every state of a supervisor. Under synchronous composition
    /// such an event never disables a plant transition and never changes the supervisor state, so
    /// it can be dropped from the supervisor or added back without changing the closed loop.
    /// Lucas Alves pointed this out for the extra transitions UltraDES keeps on the ACC 2021 supervisors.
    /// </summary>
    public static class GlobalSelfLoops
    {
        /// <summary>
        /// Removes every event that labels a self-loop at every state, and drops that event from the alphabet.
        /// </summary>
        /// <param name="automaton">The automaton, typically a reduced or localized supervisor.</param>
        /// <returns>
        /// A copy on the smaller alphabet. States are kept even when every one of their transitions was a
        /// removed self-loop. The original is not modified.
        /// </returns>
        /// <remarks>
        /// <para>
        /// Let e be a self-loop at every state of a supervisor S, and let G be a plant. In G ‖ S the event
        /// e is either private to S, in which case it is a self-loop of the closed loop, or shared, in which
        /// case S accepts e whenever G does and stays in the same state. Deleting e from S leaves both cases
        /// with the same plant state, the same supervisor state, and the same enabled plant events. Adding
        /// the self-loops back with <see cref="AddGlobalSelfLoops"/> restores the previous supervisor.
        /// </para>
        /// <para>
        /// An event that is missing at even one state is kept: it restricts the plant there. The bookkeeping
        /// self-loop τ is kept as well, and a state that would otherwise have no transition receives one,
        /// so the state is not dropped by the automaton constructor. Complexity: O(|Q| |Σ| + |δ|).
        /// </para>
        /// </remarks>
        public static DeterministicFiniteAutomaton RemoveGlobalSelfLoops(this DeterministicFiniteAutomaton automaton)
        {
            if (automaton == null) throw new ArgumentNullException(nameof(automaton));
            var indexed = IndexedAutomaton.Create(automaton);
            var drop = new HashSet<AbstractEvent>();
            for (var ev = 0; ev < indexed.EventCount; ev++)
            {
                if (IsGlobalSelfLoop(indexed, ev))
                    drop.Add(indexed.Events[ev]);
            }

            if (drop.Count == 0) return automaton;
            var transitions = new List<Transition>();
            foreach (var transition in automaton.Transitions)
            {
                if (!drop.Contains(transition.Trigger))
                    transitions.Add(transition);
            }

            return AutomatonFactory.Build(transitions, automaton.InitialState, automaton.Name, indexed.States);
        }

        /// <summary>
        /// Adds a self-loop on each event of <paramref name="events"/> at every state.
        /// </summary>
        /// <param name="automaton">The automaton that will own the new events.</param>
        /// <param name="events">Events to add. Each one must not already label a transition to a different state.</param>
        /// <returns>A copy that contains those global self-loops.</returns>
        /// <exception cref="ArgumentException">An event already leaves some state for a different state.</exception>
        /// <remarks>
        /// This is the inverse of <see cref="RemoveGlobalSelfLoops"/> on the events it removed. The closed loop
        /// with a plant is unchanged, for the same reason: the new event never disables a plant transition and
        /// never changes the supervisor state. Complexity: O(|δ| + |Q| |events|).
        /// </remarks>
        public static DeterministicFiniteAutomaton AddGlobalSelfLoops(
            this DeterministicFiniteAutomaton automaton,
            IEnumerable<AbstractEvent> events)
        {
            if (automaton == null) throw new ArgumentNullException(nameof(automaton));
            if (events == null) throw new ArgumentNullException(nameof(events));
            var indexed = IndexedAutomaton.Create(automaton);
            var transitions = new List<Transition>(automaton.Transitions);
            var added = new HashSet<AbstractEvent>();
            foreach (var ev in events)
            {
                if (ev == null) throw new ArgumentNullException(nameof(events));
                if (!added.Add(ev)) continue;
                var index = indexed.EventIndex(ev);
                if (index >= 0 && !IsGlobalSelfLoop(indexed, index))
                    throw new ArgumentException("Event '" + ev + "' is not a self-loop at every state.");
                if (index >= 0) continue;
                foreach (var state in indexed.States)
                    transitions.Add(new Transition(state, ev, state));
            }

            return new DeterministicFiniteAutomaton(transitions, automaton.InitialState, automaton.Name);
        }

        private static bool IsGlobalSelfLoop(IndexedAutomaton indexed, int ev)
        {
            if (indexed.StateCount == 0) return false;
            if (indexed.Events[ev].Equals(AutomatonFactory.RetentionEvent)) return false;
            for (var state = 0; state < indexed.StateCount; state++)
            {
                if (!indexed.IsDefined(state, ev, null)) return false;
                if (indexed.Delta(state, ev) != state) return false;
            }

            return true;
        }
    }
}
