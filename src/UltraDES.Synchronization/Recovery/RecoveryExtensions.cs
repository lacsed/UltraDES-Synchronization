using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// Recovery events that turn a plant into an automaton synchronizing with respect to its initial state.
    /// </summary>
    /// <remarks>
    /// Reference: L. V. R. Alves and P. N. Pena, "Secure Recovery Procedure for Manufacturing Systems Using
    /// Synchronizing Automata and Supervisory Control Theory", IEEE Transactions on Automation Science and
    /// Engineering 19(1):486–496, 2022. doi:10.1109/TASE.2020.3041207. arXiv:2008.13062, Section IV-D.
    /// The IFAC World Congress 2020 paper "Synchronism recovery of discrete event systems"
    /// (IFAC-PapersOnLine 53(2):10474–10479) is the conference version of the same construction.
    /// </remarks>
    public static class RecoveryExtensions
    {
        /// <summary>
        /// Adds <paramref name="recovery"/> from every state to <paramref name="target"/>, including the self-loop
        /// at the target. The resulting automaton reads that one letter from any state and lands on the target.
        /// </summary>
        /// <param name="automaton">The plant or specification.</param>
        /// <param name="recovery">
        /// The recovery event. Alves and Pena put recovery events in a third class Σ_r: uncontrollable for the
        /// controllability test, and ignored by the nonblocking test. Pass an uncontrollable event when the
        /// UltraDES controllability check should treat it that way.
        /// </param>
        /// <param name="target">The state the event resets to. Null means <see cref="DeterministicFiniteAutomaton.InitialState"/>.</param>
        /// <returns>A new automaton. The original is not modified.</returns>
        /// <exception cref="InvalidOperationException">The automaton already has a different transition on <paramref name="recovery"/>.</exception>
        /// <remarks>
        /// Reference: Alves and Pena, TASE 2022, Section IV-D1. Complexity: O(|Q| + |δ|).
        /// </remarks>
        public static DeterministicFiniteAutomaton WithRecoveryEvent(
            this DeterministicFiniteAutomaton automaton,
            AbstractEvent recovery,
            AbstractState target = null)
        {
            if (automaton == null) throw new ArgumentNullException(nameof(automaton));
            if (recovery == null) throw new ArgumentNullException(nameof(recovery));
            target = target ?? automaton.InitialState;
            var transitions = new List<Transition>();
            foreach (var transition in automaton.Transitions)
            {
                if (transition.Trigger.Equals(recovery) && !transition.Destination.Equals(target))
                    throw new InvalidOperationException("A different recovery transition is already present at '" + transition.Origin + "'.");
                if (!transition.Trigger.Equals(recovery))
                    transitions.Add(transition);
            }

            foreach (var state in automaton.States)
                transitions.Add(new Transition(state, recovery, target));
            if (!automaton.States.Contains(target) && !target.Equals(automaton.InitialState))
                transitions.Add(new Transition(target, recovery, target));

            return new DeterministicFiniteAutomaton(transitions, automaton.InitialState, automaton.Name);
        }

        /// <summary>
        /// Nonblocking test that ignores <paramref name="ignored"/>, the recovery alphabet Σ_r.
        /// </summary>
        /// <param name="automaton">The automaton, usually after <see cref="WithRecoveryEvent"/>.</param>
        /// <param name="ignored">Events deleted before the test. Pass the recovery events.</param>
        /// <returns>
        /// True when every state reachable without those events can reach a marked state without those events.
        /// </returns>
        /// <remarks>
        /// <para>
        /// This is Definition 6 of Alves and Pena, TASE 2022: L(G) ∩ (Σ \ Σ_r)* equals the prefix-closure of
        /// L_m(G) ∩ (Σ \ Σ_r)*. The implementation deletes the recovery transitions and compares the accessible
        /// part with the trim part, which is exactly the language equality for the remaining alphabet.
        /// </para>
        /// <para>
        /// Definition 7 (controllability with Σ_u ∪ Σ_r) is the ordinary UltraDES controllability test once each
        /// recovery event is uncontrollable: call <see cref="DeterministicFiniteAutomaton.IsControllable(DeterministicFiniteAutomaton[])"/>
        /// on the supervisor. Definition 8, the nonconflict test that ignores recovery inside a modular
        /// composition, is not implemented here.
        /// </para>
        /// <para>
        /// Corollary 5 says that a supervisor synthesized under that modified controllability and nonblocking
        /// test is synchronizing with respect to the initial state. Wiring the modification into
        /// <see cref="DeterministicFiniteAutomaton.MonolithicSupervisor(System.Collections.Generic.IEnumerable{DeterministicFiniteAutomaton}, System.Collections.Generic.IEnumerable{DeterministicFiniteAutomaton}, bool)"/>
        /// would mean changing UltraDES, which this library does not do.
        /// </para>
        /// </remarks>
        public static bool IsNonblockingIgnoringEvents(
            this DeterministicFiniteAutomaton automaton,
            IEnumerable<AbstractEvent> ignored)
        {
            var skip = new HashSet<AbstractEvent>(ignored ?? Array.Empty<AbstractEvent>());
            var transitions = new List<Transition>();
            foreach (var transition in automaton.Transitions)
            {
                if (!skip.Contains(transition.Trigger))
                    transitions.Add(transition);
            }

            var reduced = new DeterministicFiniteAutomaton(transitions, automaton.InitialState, automaton.Name);
            return reduced.AccessiblePart.Size == reduced.Trim.Size;
        }

        /// <summary>
        /// Determines whether <paramref name="word"/> is a permutation of <paramref name="recovery"/> (each event
        /// once) and resets every state to the initial state.
        /// </summary>
        /// <param name="automaton">The automaton, typically a product of components that each own one recovery event.</param>
        /// <param name="word">The candidate word.</param>
        /// <param name="recovery">The recovery alphabet.</param>
        /// <returns>True when Definition 5 applies to this particular word.</returns>
        /// <remarks>
        /// Reference: Alves and Pena, TASE 2022, Definition 5 and Corollary 4. Any permutation of the private
        /// recovery events resets the full synchronous product to the tuple of initial states. Complexity:
        /// O(|word| n) to evaluate the image.
        /// </remarks>
        public static bool IsRecoveryPermutationReset(
            this DeterministicFiniteAutomaton automaton,
            IReadOnlyList<AbstractEvent> word,
            IEnumerable<AbstractEvent> recovery)
        {
            var alphabet = new List<AbstractEvent>(recovery ?? Array.Empty<AbstractEvent>());
            if (word == null || word.Count != alphabet.Count) return false;
            var used = new HashSet<AbstractEvent>();
            foreach (var ev in word)
            {
                if (!alphabet.Contains(ev) || !used.Add(ev)) return false;
            }

            var image = automaton.Image(word);
            if (image == null || image.Count != 1) return false;
            foreach (var state in image)
                return state.Equals(automaton.InitialState);
            return false;
        }
    }
}
