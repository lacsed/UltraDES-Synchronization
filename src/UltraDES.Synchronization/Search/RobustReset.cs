namespace UltraDES.Synchronization
{
    /// <summary>Shortest open-loop command words under adversarial uncontrollable interleaving.</summary>
    public static class RobustReset
    {
        /// <summary>
        /// Finds a shortest robust reset from all plant states, using UltraDES controllability labels.
        /// </summary>
        /// <param name="automaton">The possibly partial plant.</param>
        /// <param name="targetStates">Required final region, or null to require a singleton.</param>
        /// <param name="nodeBudget">Positive maximum number of stored subsets, including the initial one.</param>
        /// <param name="cancellationToken">Cancels the search by throwing an operation cancellation exception.</param>
        /// <returns>A shortest command word, possibly empty. Failure proves impossibility only if exhausted.</returns>
        /// <remarks>
        /// <para>Every finite uncontrollable sequence, including the empty one, is possible before,
        /// between and after commands. Unlike a nominal reset, each command must be enabled even
        /// at states reached by these intervening events. The final set is closed, so no subsequent
        /// uncontrollable sequence can leave it. No progress under infinite preemption is assumed.</para>
        /// <para>Reference: open-loop extension of the atomicity discussion in Alves, TAC manuscript.
        /// Closed-subset BFS takes O(n(1+m) + R(1+c)(n+h)) time and O(n(1+m+R)) space for n states,
        /// m events, c commands, h uncontrollable transitions and R ≤ 2^n stored subsets.</para>
        /// </remarks>
        public static WordSearchResult ShortestRobustResetWord(
            this DeterministicFiniteAutomaton automaton,
            ISet<AbstractState> targetStates = null,
            int nodeBudget = 200_000,
            CancellationToken cancellationToken = default)
        {
            if (automaton == null) throw new ArgumentNullException(nameof(automaton));
            return automaton.ShortestRobustResetWord(automaton.Events.Where(ev => ev.IsControllable),
                targetStates, nodeBudget, cancellationToken);
        }

        /// <summary>Finds a shortest robust word with an explicit partition of the plant alphabet.</summary>
        /// <param name="automaton">The plant, initially in any of its states.</param>
        /// <param name="controllableEvents">Commands in search order. All other plant events are uncontrollable, regardless of labels.</param>
        /// <param name="targetStates">Required final region, or null for a single stable state.</param>
        /// <param name="nodeBudget">Positive maximum number of stored subsets, including the initial one.</param>
        /// <param name="cancellationToken">Token for canceling the search.</param>
        /// <returns>A shortest word, an exhausted negative result, or an inconclusive budget stop.</returns>
        /// <remarks>
        /// <para>Open-loop extension of Alves, TAC manuscript, discussion of non-atomic resets.
        /// Starting at UR(Q) = Q, BFS follows S → UR(δ(S,c)) only if c is enabled throughout S.
        /// UR includes all finite uncontrollable interleavings, including after the last command.</para>
        /// <para>Complexity: O(n(1+m) + R(1+c)(n+h)) time and O(n(1+m+R)) space for n states,
        /// m events, c commands, h uncontrollable transitions and R ≤ 2^n stored subsets.</para>
        /// </remarks>
        public static WordSearchResult ShortestRobustResetWord(
            this DeterministicFiniteAutomaton automaton,
            IEnumerable<AbstractEvent> controllableEvents,
            ISet<AbstractState> targetStates = null,
            int nodeBudget = 200_000,
            CancellationToken cancellationToken = default)
        {
            if (controllableEvents == null) throw new ArgumentNullException(nameof(controllableEvents));
            if (nodeBudget < 1) throw new ArgumentOutOfRangeException(nameof(nodeBudget));
            cancellationToken.ThrowIfCancellationRequested();
            var plant = IndexedAutomaton.Create(automaton);
            var commands = controllableEvents.Select(plant.EventIndex).Distinct().ToArray();
            if (commands.Contains(-1))
                throw new ArgumentException("A command is not in the plant alphabet.", nameof(controllableEvents));

            var target = targetStates == null ? null : plant.SetOf(targetStates);
            var search = new ClosedSubsetSearch(plant, commands, cancellationToken);
            var nodes = 0;
            foreach (var node in search.Explore(plant.AllStates(), careful: true, budget: nodeBudget))
            {
                nodes++;
                if (target == null ? node.Set.Count == 1 : node.Set.IsSubsetOf(target))
                    return new WordSearchResult(true, true, nodes, node.Word(plant));
            }

            return new WordSearchResult(false, !search.Truncated, nodes, Array.Empty<AbstractEvent>());
        }
    }
}
