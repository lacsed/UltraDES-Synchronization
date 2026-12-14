using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// Weak initial-state and initial-and-final-state opacity, and the theorems that careful
    /// synchronization enforces them.
    /// </summary>
    /// <remarks>
    /// Reference: J. A. Dulce-Galindo, L. V. R. Alves, G. V. Raffo and P. N. Pena, "Enforcing
    /// State-Based Opacity using Synchronizing Automata", 60th IEEE Conference on Decision and
    /// Control, 2021, doi:10.1109/CDC45484.2021.9683204. Definitions 5 and 6 and Theorems 1–3.
    /// Strong initial-state opacity (their Definition 3) is
    /// <see cref="OpacityExtensions.IsInitialStateOpaque"/>.
    /// </remarks>
    public static class WeakStateOpacity
    {
        /// <summary>
        /// Definition 5: some nonempty observation is produced both from a secret initial state and
        /// from a non-secret initial state.
        /// </summary>
        /// <param name="automaton">The system.</param>
        /// <param name="secret">Secret initial states Q_S.</param>
        /// <param name="nonSecret">Non-secret initial states Q_NS.</param>
        /// <param name="observable">
        /// Events the intruder sees. Null means every event is observable (the full-observation case
        /// of the paper, which the theorems also cover).
        /// </param>
        /// <returns>
        /// True when a nonempty observable word lies in both projected languages. The empty word is
        /// not a witness: it belongs to every generated language.
        /// </returns>
        /// <remarks>
        /// Complexity: O(|Q_S| |Q_NS| |Q|^2 |Σ|) for the joint search of one secret run and one
        /// non-secret run. Unobservable events may be taken by either run alone; an observable event
        /// is taken by both.
        /// </remarks>
        public static bool IsWeaklyInitialStateOpaque(
            this DeterministicFiniteAutomaton automaton,
            IEnumerable<AbstractState> secret,
            IEnumerable<AbstractState> nonSecret,
            IEnumerable<AbstractEvent> observable = null)
        {
            return FindSharedRun(automaton, secret, nonSecret, null, null, observable, requireFinalPairs: false);
        }

        /// <summary>
        /// Definition 6: some nonempty observation labels a path that realizes a secret
        /// initial-and-final pair and a path that realizes a non-secret pair.
        /// </summary>
        /// <param name="automaton">The system.</param>
        /// <param name="secretPairs">Secret pairs (q0, qf).</param>
        /// <param name="nonSecretPairs">Non-secret pairs (q'0, q'f).</param>
        /// <param name="observable">Events the intruder sees. Null means full observation.</param>
        /// <returns>True when such a pair of paths exists.</returns>
        /// <remarks>Complexity: the same joint search as <see cref="IsWeaklyInitialStateOpaque"/>.</remarks>
        public static bool IsWeaklyInitialAndFinalStateOpaque(
            this DeterministicFiniteAutomaton automaton,
            IEnumerable<(AbstractState Initial, AbstractState Final)> secretPairs,
            IEnumerable<(AbstractState Initial, AbstractState Final)> nonSecretPairs,
            IEnumerable<AbstractEvent> observable = null)
        {
            var secretList = secretPairs.ToList();
            var nonSecretList = nonSecretPairs.ToList();
            var secretStarts = secretList.Select(pair => pair.Initial).Distinct();
            var nonSecretStarts = nonSecretList.Select(pair => pair.Initial).Distinct();
            return FindSharedRun(
                automaton,
                secretStarts,
                nonSecretStarts,
                secretList,
                nonSecretList,
                observable,
                requireFinalPairs: true);
        }

        /// <summary>
        /// Theorem 2: a careful synchronizing automaton is weakly initial-state opaque whenever both
        /// the secret and the non-secret sets are nonempty.
        /// </summary>
        /// <param name="automaton">The candidate automaton.</param>
        /// <param name="secret">Secret initial states.</param>
        /// <param name="nonSecret">Non-secret initial states.</param>
        /// <returns>
        /// True when a careful reset word exists and both sets are nonempty. The witness is that
        /// reset word, which is defined from every state.
        /// </returns>
        /// <remarks>
        /// Corollary 1.1 is the complete case: a complete synchronizing automaton is initial-state
        /// opaque already by Theorem 1, since the language from every state is Σ*. Theorem 1 itself
        /// is checked by <see cref="OpacityExtensions.IsInitialStateOpaque"/> on a complete automaton.
        /// </remarks>
        public static bool CarefulSynchronizationEnforcesWeakInitialStateOpacity(
            this DeterministicFiniteAutomaton automaton,
            IEnumerable<AbstractState> secret,
            IEnumerable<AbstractState> nonSecret)
        {
            if (!secret.Any() || !nonSecret.Any()) return false;
            return automaton.IsSynchronizing();
        }

        /// <summary>
        /// Theorem 3: a careful synchronizing word that ends at q_f enforces weak initial-and-final-state
        /// opacity when some secret pair and some non-secret pair both end at q_f.
        /// </summary>
        /// <param name="automaton">The candidate automaton.</param>
        /// <param name="secretPairs">Secret pairs.</param>
        /// <param name="nonSecretPairs">Non-secret pairs.</param>
        /// <returns>
        /// True when a careful reset word exists and its image state is the final state of at least
        /// one secret pair and one non-secret pair.
        /// </returns>
        /// <remarks>
        /// Corollary 3.1: if the automaton is also strongly connected
        /// (<see cref="IsStronglyConnected"/>), every state is reachable by extending a synchronizing
        /// word, so the set of possible final states is the whole state set.
        /// </remarks>
        public static bool CarefulSynchronizationEnforcesWeakInitialAndFinalStateOpacity(
            this DeterministicFiniteAutomaton automaton,
            IEnumerable<(AbstractState Initial, AbstractState Final)> secretPairs,
            IEnumerable<(AbstractState Initial, AbstractState Final)> nonSecretPairs)
        {
            var word = automaton.ShortestResetWord();
            if (word == null) return false;
            var image = automaton.Image(word);
            if (image == null || image.Count != 1) return false;
            var final = image.First();
            return secretPairs.Any(pair => pair.Final.Equals(final))
                && nonSecretPairs.Any(pair => pair.Final.Equals(final));
        }

        /// <summary>
        /// Every state can reach every state along defined transitions.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <returns>True when the automaton is strongly connected.</returns>
        /// <remarks>
        /// Used by Corollary 3.1 of the CDC 2021 paper. Complexity: O(|Q| (|Q| + |δ|)).
        /// </remarks>
        public static bool IsStronglyConnected(this DeterministicFiniteAutomaton automaton)
        {
            var indexed = IndexedAutomaton.Create(automaton);
            if (indexed.StateCount <= 1) return true;
            for (var start = 0; start < indexed.StateCount; start++)
            {
                var seen = new bool[indexed.StateCount];
                var stack = new List<int> { start };
                seen[start] = true;
                for (var p = 0; p < stack.Count; p++)
                {
                    var state = stack[p];
                    for (var ev = 0; ev < indexed.EventCount; ev++)
                    {
                        if (!indexed.IsDefined(state, ev, null)) continue;
                        var next = indexed.Delta(state, ev);
                        if (seen[next]) continue;
                        seen[next] = true;
                        stack.Add(next);
                    }
                }

                for (var state = 0; state < indexed.StateCount; state++)
                {
                    if (!seen[state]) return false;
                }
            }

            return true;
        }

        /// <summary>
        /// States q such that the word is defined at q and ends in <paramref name="finalState"/>.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="finalState">The state observed after the word.</param>
        /// <param name="word">The observed word, read forward.</param>
        /// <returns>The set of consistent initial states. This is the backward execution used in Section V.</returns>
        /// <remarks>Complexity: O(|Q| |word|).</remarks>
        public static IReadOnlyCollection<AbstractState> StatesLeadingTo(
            this DeterministicFiniteAutomaton automaton,
            AbstractState finalState,
            IEnumerable<AbstractEvent> word)
        {
            var list = word.ToList();
            var found = new List<AbstractState>();
            foreach (var state in automaton.States)
            {
                var image = automaton.Image(list, new[] { state });
                if (image != null && image.Count == 1 && image.First().Equals(finalState))
                    found.Add(state);
            }

            return found;
        }

        private static bool FindSharedRun(
            DeterministicFiniteAutomaton automaton,
            IEnumerable<AbstractState> secret,
            IEnumerable<AbstractState> nonSecret,
            List<(AbstractState Initial, AbstractState Final)> secretPairs,
            List<(AbstractState Initial, AbstractState Final)> nonSecretPairs,
            IEnumerable<AbstractEvent> observable,
            bool requireFinalPairs)
        {
            var indexed = IndexedAutomaton.Create(automaton);
            var observableEvents = new HashSet<AbstractEvent>(observable ?? indexed.Events);
            var secretIndex = secret.Select(indexed.IndexOf).Distinct().ToList();
            var nonSecretIndex = nonSecret.Select(indexed.IndexOf).Distinct().ToList();
            if (secretIndex.Count == 0 || nonSecretIndex.Count == 0) return false;

            var unobservable = new List<int>();
            var observed = new List<int>();
            for (var ev = 0; ev < indexed.EventCount; ev++)
            {
                if (observableEvents.Contains(indexed.Events[ev])) observed.Add(ev);
                else unobservable.Add(ev);
            }

            var seen = new HashSet<RunNode>();
            var queue = new Queue<RunNode>();
            foreach (var s in secretIndex)
            {
                foreach (var n in nonSecretIndex)
                {
                    var node = new RunNode(s, n, s, n);
                    if (seen.Add(node)) queue.Enqueue(node);
                }
            }

            while (queue.Count > 0)
            {
                var node = queue.Dequeue();
                foreach (var ev in unobservable)
                {
                    if (indexed.IsDefined(node.Secret, ev, null)
                        && Step(indexed, seen, queue, node, indexed.Delta(node.Secret, ev), node.NonSecret, secretPairs, nonSecretPairs, requireFinalPairs, false))
                        return true;
                    if (indexed.IsDefined(node.NonSecret, ev, null)
                        && Step(indexed, seen, queue, node, node.Secret, indexed.Delta(node.NonSecret, ev), secretPairs, nonSecretPairs, requireFinalPairs, false))
                        return true;
                }

                foreach (var ev in observed)
                {
                    if (!indexed.IsDefined(node.Secret, ev, null) || !indexed.IsDefined(node.NonSecret, ev, null))
                        continue;
                    if (Step(
                        indexed,
                        seen,
                        queue,
                        node,
                        indexed.Delta(node.Secret, ev),
                        indexed.Delta(node.NonSecret, ev),
                        secretPairs,
                        nonSecretPairs,
                        requireFinalPairs,
                        true))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool Step(
            IndexedAutomaton indexed,
            HashSet<RunNode> seen,
            Queue<RunNode> queue,
            RunNode node,
            int secret,
            int nonSecret,
            List<(AbstractState Initial, AbstractState Final)> secretPairs,
            List<(AbstractState Initial, AbstractState Final)> nonSecretPairs,
            bool requireFinalPairs,
            bool observableStep)
        {
            if (observableStep && !requireFinalPairs) return true;
            if (observableStep
                && requireFinalPairs
                && PairsMatch(indexed, node.SecretStart, secret, node.NonSecretStart, nonSecret, secretPairs, nonSecretPairs))
                return true;

            var next = new RunNode(node.SecretStart, node.NonSecretStart, secret, nonSecret);
            if (seen.Add(next)) queue.Enqueue(next);
            return false;
        }

        private static bool PairsMatch(
            IndexedAutomaton indexed,
            int secretStart,
            int secretNow,
            int nonSecretStart,
            int nonSecretNow,
            List<(AbstractState Initial, AbstractState Final)> secretPairs,
            List<(AbstractState Initial, AbstractState Final)> nonSecretPairs)
        {
            var secretOk = false;
            foreach (var pair in secretPairs)
            {
                if (pair.Initial.Equals(indexed.States[secretStart]) && pair.Final.Equals(indexed.States[secretNow]))
                {
                    secretOk = true;
                    break;
                }
            }

            if (!secretOk) return false;
            foreach (var pair in nonSecretPairs)
            {
                if (pair.Initial.Equals(indexed.States[nonSecretStart]) && pair.Final.Equals(indexed.States[nonSecretNow]))
                    return true;
            }

            return false;
        }

        private readonly struct RunNode
        {
            public RunNode(int secretStart, int nonSecretStart, int secret, int nonSecret)
            {
                SecretStart = secretStart;
                NonSecretStart = nonSecretStart;
                Secret = secret;
                NonSecret = nonSecret;
            }

            public int SecretStart { get; }

            public int NonSecretStart { get; }

            public int Secret { get; }

            public int NonSecret { get; }

            public override bool Equals(object obj)
            {
                if (!(obj is RunNode other)) return false;
                return SecretStart == other.SecretStart
                    && NonSecretStart == other.NonSecretStart
                    && Secret == other.Secret
                    && NonSecret == other.NonSecret;
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    var hash = SecretStart;
                    hash = (hash * 397) ^ NonSecretStart;
                    hash = (hash * 397) ^ Secret;
                    hash = (hash * 397) ^ NonSecret;
                    return hash;
                }
            }
        }
    }
}
