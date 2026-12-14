using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// Checks and witnesses from Chapter 3 of Alves, thesis, UFMG, 2020: when a product or a
    /// supervisor stays synchronizing with respect to the initial state.
    /// </summary>
    public static class SynchronizingSupervision
    {
        /// <summary>
        /// Shortest word of uncontrollable events that takes every state to the initial state.
        /// </summary>
        /// <param name="automaton">The automaton, usually G ‖ E before or after synthesis.</param>
        /// <returns>The word, or null when Σ_nc* contains no synchronizing word.</returns>
        /// <remarks>
        /// This is the hypothesis of Theorem 1 (Section 3.3): Σ_nc* ∩ Syn_q0(G ‖ E) is nonempty.
        /// When recovery events are uncontrollable it is also the hypothesis of Corollary 5.
        /// Complexity: the power-set reset restricted to the uncontrollable alphabet.
        /// </remarks>
        public static IReadOnlyList<AbstractEvent> ShortestUncontrollableResetToInitialState(
            this DeterministicFiniteAutomaton automaton)
        {
            var letters = new List<AbstractEvent>();
            foreach (var ev in automaton.Events)
            {
                if (!ev.IsControllable) letters.Add(ev);
            }

            return automaton.ShortestResetWord(new ResetQuery
            {
                Alphabet = letters,
                Into = new[] { automaton.InitialState },
                Singleton = true
            });
        }

        /// <summary>
        /// Searches the full synchronous product for a careful word that takes every state pair to the
        /// pair of initial states.
        /// </summary>
        /// <param name="first">First synchronizing automaton.</param>
        /// <param name="second">Second synchronizing automaton.</param>
        /// <returns>The search result. A found word witnesses Proposition 3.</returns>
        /// <remarks>
        /// <para>
        /// Proposition 3 (Section 3.2): G1 ‖ G2 is synchronizing with respect to the initial state when
        /// the inverse projections of the two synchronizing-word sets meet. A careful reset of the full
        /// product (inaccessible pairs included) to (q01, q02) is such a word: its projection on each
        /// alphabet is a synchronizing word of that component, because private events are self-loops
        /// for the other component (Lemma 1).
        /// </para>
        /// <para>Complexity: power-set search on a product of size |Q1| |Q2|.</para>
        /// </remarks>
        public static WordSearchResult ProductResetToInitialStates(
            DeterministicFiniteAutomaton first,
            DeterministicFiniteAutomaton second)
        {
            var product = SynchronousProduct.Compose(first, second);
            return product.TryShortestResetWord(new ResetQuery
            {
                Into = new[] { product.InitialState },
                Singleton = true
            });
        }

        /// <summary>
        /// Reduces <paramref name="supervisor"/> with the UltraDES implementation of Su and Wonham and
        /// reports whether the reduced supervisor is synchronizing with respect to its initial state.
        /// </summary>
        /// <param name="plant">The plant passed to <see cref="DeterministicFiniteAutomaton.ReduceSupervisor"/>.</param>
        /// <param name="supervisor">The monolithic supervisor.</param>
        /// <param name="resetsToInitial">True when the reduced automaton has a careful reset to its initial state.</param>
        /// <returns>The reduced supervisor.</returns>
        /// <remarks>
        /// <para>
        /// This is Theorem 1 of Alves and Pena, "On the Reduction and Localization of Synchronizing
        /// Supervisors", ACC 2021, which is Theorem 2 of the 2020 thesis (Section 3.5). The sufficient
        /// condition is that the reduced supervisor is normal and the monolithic initial state lies in
        /// only one cell of the control cover. UltraDES searches for a control congruence, which meets
        /// that condition. This method does not rebuild the cover; it calls
        /// <see cref="DeterministicFiniteAutomaton.ReduceSupervisor"/> and tests Definition 3.1.1.
        /// </para>
        /// </remarks>
        public static DeterministicFiniteAutomaton Reduce(
            DeterministicFiniteAutomaton plant,
            DeterministicFiniteAutomaton supervisor,
            out bool resetsToInitial)
        {
            var reduced = DeterministicFiniteAutomaton.ReduceSupervisor(plant, supervisor);
            resetsToInitial = reduced.ShortestResetToInitialState() != null;
            return reduced;
        }

        /// <summary>
        /// Localizes <paramref name="supervisor"/> onto <paramref name="agents"/> and reports whether
        /// every localized supervisor is synchronizing with respect to its own initial state.
        /// </summary>
        /// <param name="plant">The global plant passed to <see cref="DeterministicFiniteAutomaton.LocalizeSupervisor"/>.</param>
        /// <param name="supervisor">The monolithic supervisor.</param>
        /// <param name="agents">The component plants, one localized supervisor each.</param>
        /// <param name="allResetToInitial">True when every localized supervisor resets to its initial state.</param>
        /// <returns>The localized supervisors. Their order follows UltraDES and need not match <paramref name="agents"/>.</returns>
        /// <remarks>
        /// Theorem 2 of the ACC 2021 paper, which is Theorem 3 and Definition 3.6.1 of the thesis
        /// (Section 3.6). The same congruence hypothesis as <see cref="Reduce"/> applies to each
        /// local cover. The projection of a global synchronizing word onto a local alphabet is the
        /// word the paper denotes P(w).
        /// </remarks>
        public static IReadOnlyList<DeterministicFiniteAutomaton> Localize(
            DeterministicFiniteAutomaton plant,
            DeterministicFiniteAutomaton supervisor,
            IEnumerable<DeterministicFiniteAutomaton> agents,
            out bool allResetToInitial)
        {
            var localized = DeterministicFiniteAutomaton.LocalizeSupervisor(plant, supervisor, agents).ToList();
            allResetToInitial = true;
            foreach (var local in localized)
            {
                if (local.ShortestResetToInitialState() == null)
                    allResetToInitial = false;
            }

            return localized;
        }
    }
}
