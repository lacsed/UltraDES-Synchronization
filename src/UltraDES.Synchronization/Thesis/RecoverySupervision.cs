using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// Supervisory control with a recovery-event alphabet, implemented on the public UltraDES API.
    /// Recovery events are uncontrollable for controllability and are deleted before the nonblocking
    /// and nonconflict tests.
    /// </summary>
    /// <remarks>
    /// Reference: Alves, thesis, 2020, Chapter 4. The same statements are Definitions 4.2.2, 4.2.3 and
    /// 4.3.1 and Corollary 5, which also appear in Alves and Pena, IEEE TASE 2022.
    /// </remarks>
    public static class RecoverySupervision
    {
        /// <summary>
        /// Synthesizes one monolithic supervisor for plants and specifications that already contain their
        /// recovery events.
        /// </summary>
        /// <param name="plants">Plant automata. Recovery events in their alphabets must be uncontrollable.</param>
        /// <param name="specifications">Specification automata, with the same requirement.</param>
        /// <param name="recoveryEvents">The recovery alphabet Σ_r.</param>
        /// <returns>
        /// The supervisor, or null when the supremal controllable sublanguage that is nonblocking once
        /// Σ_r is ignored is empty.
        /// </returns>
        /// <remarks>
        /// <para>
        /// UltraDES <see cref="DeterministicFiniteAutomaton.MonolithicSupervisor"/> is called with
        /// nonblocking turned off, so controllability sees Σ_r as uncontrollable (Definition 4.2.3,
        /// Corollary 5). The result is then trimmed by the fixpoint that deletes states which cannot
        /// reach a marked state without a recovery event (Definition 4.2.2) and states that would otherwise
        /// keep an uncontrollable transition into a deleted state. Complexity is that of the UltraDES
        /// synthesis plus O(|Q| |Σ| · |iterations|) for the trim.
        /// </para>
        /// </remarks>
        public static DeterministicFiniteAutomaton Monolithic(
            IEnumerable<DeterministicFiniteAutomaton> plants,
            IEnumerable<DeterministicFiniteAutomaton> specifications,
            IEnumerable<AbstractEvent> recoveryEvents)
        {
            var recovery = RecoverySet(recoveryEvents);
            var plantList = plants.ToList();
            var specList = specifications.ToList();
            EnsureUncontrollable(plantList, specList, recovery);
            var supervisor = DeterministicFiniteAutomaton.MonolithicSupervisor(plantList, specList, false);
            return TrimIgnoringRecovery(supervisor, recovery);
        }

        /// <summary>
        /// One local supervisor per specification, paired with the plants that share an event with it,
        /// each synthesized by <see cref="Monolithic"/>.
        /// </summary>
        /// <param name="plants">Plant automata.</param>
        /// <param name="specifications">Local specifications.</param>
        /// <param name="recoveryEvents">The recovery alphabet.</param>
        /// <returns>The local supervisors. A specification with no shared plant is omitted.</returns>
        /// <remarks>
        /// Reference: Alves, thesis, 2020, Corollary 2 and Section 4.3. The pairing is the local modular
        /// scheme of Queiroz and Cury (2002): a specification is composed only with the plants whose
        /// alphabets meet its alphabet. Complexity: one monolithic synthesis per specification.
        /// </remarks>
        public static IReadOnlyList<DeterministicFiniteAutomaton> LocalModular(
            IEnumerable<DeterministicFiniteAutomaton> plants,
            IEnumerable<DeterministicFiniteAutomaton> specifications,
            IEnumerable<AbstractEvent> recoveryEvents)
        {
            var plantList = plants.ToList();
            var supervisors = new List<DeterministicFiniteAutomaton>();
            foreach (var specification in specifications)
            {
                var shared = new HashSet<AbstractEvent>(specification.Events);
                var related = new List<DeterministicFiniteAutomaton>();
                foreach (var plant in plantList)
                {
                    foreach (var ev in plant.Events)
                    {
                        if (!shared.Contains(ev)) continue;
                        related.Add(plant);
                        break;
                    }
                }

                if (related.Count == 0) continue;
                var local = Monolithic(related, new[] { specification }, recoveryEvents);
                if (local != null) supervisors.Add(local);
            }

            return supervisors;
        }

        /// <summary>
        /// Definition 4.3.1: the supervisors are nonconflicting once every recovery event is deleted.
        /// </summary>
        /// <param name="supervisors">Local supervisors.</param>
        /// <param name="recoveryEvents">Events removed before the test.</param>
        /// <returns>True when the stripped supervisors are nonconflicting.</returns>
        /// <remarks>
        /// The stripped automata are passed to <see cref="DeterministicFiniteAutomaton.IsConflicting"/>.
        /// Complexity is that of the UltraDES nonconflict test.
        /// </remarks>
        public static bool AreNonconflictingIgnoringRecovery(
            IEnumerable<DeterministicFiniteAutomaton> supervisors,
            IEnumerable<AbstractEvent> recoveryEvents)
        {
            var recovery = RecoverySet(recoveryEvents);
            var stripped = new List<DeterministicFiniteAutomaton>();
            foreach (var supervisor in supervisors)
                stripped.Add(WithoutEvents(supervisor, recovery));
            return !DeterministicFiniteAutomaton.IsConflicting(stripped);
        }

        /// <summary>
        /// Definition 4.2.3. Recovery events must already be uncontrollable; UltraDES then treats
        /// Σ_nc ∪ Σ_r as the events the supervisor cannot disable.
        /// </summary>
        /// <param name="supervisor">The candidate supervisor.</param>
        /// <param name="plants">The plants whose parallel composition is G.</param>
        /// <returns>The value of <see cref="DeterministicFiniteAutomaton.IsControllable(DeterministicFiniteAutomaton[])"/>.</returns>
        public static bool IsControllableWithRecovery(
            this DeterministicFiniteAutomaton supervisor,
            params DeterministicFiniteAutomaton[] plants)
        {
            return supervisor.IsControllable(plants);
        }

        private static DeterministicFiniteAutomaton TrimIgnoringRecovery(
            DeterministicFiniteAutomaton supervisor,
            HashSet<AbstractEvent> recovery)
        {
            if (supervisor == null || supervisor.Size == 0 || supervisor.InitialState == null)
                return null;
            var indexed = IndexedAutomaton.Create(supervisor);
            var recoveryIndex = new HashSet<int>();
            var uncontrollable = new List<int>();
            for (var ev = 0; ev < indexed.EventCount; ev++)
            {
                if (recovery.Contains(indexed.Events[ev])) recoveryIndex.Add(ev);
                if (!indexed.Events[ev].IsControllable) uncontrollable.Add(ev);
            }

            var alive = new bool[indexed.StateCount];
            for (var i = 0; i < alive.Length; i++) alive[i] = true;
            var changed = true;
            while (changed)
            {
                changed = false;
                var coaccessible = Coaccessible(indexed, alive, recoveryIndex);
                for (var i = 0; i < alive.Length; i++)
                {
                    if (!alive[i] || coaccessible[i]) continue;
                    alive[i] = false;
                    changed = true;
                }

                for (var i = 0; i < alive.Length; i++)
                {
                    if (!alive[i]) continue;
                    foreach (var ev in uncontrollable)
                    {
                        if (!indexed.IsDefined(i, ev, null)) continue;
                        if (alive[indexed.Delta(i, ev)]) continue;
                        alive[i] = false;
                        changed = true;
                        break;
                    }
                }
            }

            var initial = indexed.IndexOf(supervisor.InitialState);
            if (!alive[initial]) return null;
            var transitions = new List<Transition>();
            foreach (var transition in supervisor.Transitions)
            {
                if (!indexed.TryIndex(transition.Origin, out var origin)) continue;
                if (!indexed.TryIndex(transition.Destination, out var destination)) continue;
                if (!alive[origin] || !alive[destination]) continue;
                transitions.Add(transition);
            }

            var required = new List<AbstractState>();
            for (var i = 0; i < alive.Length; i++)
            {
                if (alive[i]) required.Add(indexed.States[i]);
            }

            return AutomatonFactory.Build(transitions, supervisor.InitialState, supervisor.Name, required);
        }

        private static bool[] Coaccessible(IndexedAutomaton indexed, bool[] alive, HashSet<int> recoveryIndex)
        {
            var result = new bool[indexed.StateCount];
            var changed = true;
            for (var i = 0; i < indexed.StateCount; i++)
            {
                if (alive[i] && indexed.States[i].IsMarked) result[i] = true;
            }

            while (changed)
            {
                changed = false;
                for (var i = 0; i < indexed.StateCount; i++)
                {
                    if (!alive[i] || result[i]) continue;
                    for (var ev = 0; ev < indexed.EventCount; ev++)
                    {
                        if (recoveryIndex.Contains(ev) || !indexed.IsDefined(i, ev, null)) continue;
                        var destination = indexed.Delta(i, ev);
                        if (!alive[destination] || !result[destination]) continue;
                        result[i] = true;
                        changed = true;
                        break;
                    }
                }
            }

            return result;
        }

        private static DeterministicFiniteAutomaton WithoutEvents(
            DeterministicFiniteAutomaton automaton,
            HashSet<AbstractEvent> removed)
        {
            var transitions = new List<Transition>();
            foreach (var transition in automaton.Transitions)
            {
                if (!removed.Contains(transition.Trigger))
                    transitions.Add(transition);
            }

            return AutomatonFactory.Build(transitions, automaton.InitialState, automaton.Name, automaton.States);
        }

        private static HashSet<AbstractEvent> RecoverySet(IEnumerable<AbstractEvent> recoveryEvents)
        {
            if (recoveryEvents == null) throw new ArgumentNullException(nameof(recoveryEvents));
            return new HashSet<AbstractEvent>(recoveryEvents);
        }

        private static void EnsureUncontrollable(
            IEnumerable<DeterministicFiniteAutomaton> plants,
            IEnumerable<DeterministicFiniteAutomaton> specifications,
            HashSet<AbstractEvent> recovery)
        {
            foreach (var automaton in plants.Concat(specifications))
            {
                foreach (var ev in automaton.Events)
                {
                    if (recovery.Contains(ev) && ev.IsControllable)
                        throw new ArgumentException("Recovery event '" + ev + "' must be uncontrollable (Definition 4.2.3).");
                }
            }
        }
    }
}
