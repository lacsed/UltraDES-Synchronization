using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// Classical synchronizing-word operations on an UltraDES <see cref="DeterministicFiniteAutomaton"/>.
    /// Missing transitions are undefined. A careful word is one that is defined at every state it is applied to.
    /// </summary>
    public static class SynchronizationExtensions
    {
        /// <summary>
        /// Determines whether every state has a transition for every event.
        /// </summary>
        /// <param name="automaton">The automaton to test.</param>
        /// <returns>True when the transition function is total.</returns>
        /// <remarks>Complexity: O(|Q| |Σ|) time.</remarks>
        public static bool IsComplete(this DeterministicFiniteAutomaton automaton)
        {
            return IndexedAutomaton.Create(automaton).IsComplete(null);
        }

        /// <summary>
        /// Determines whether a careful reset word exists for every state, or for <see cref="ResetQuery.From"/>
        /// when a query is supplied.
        /// </summary>
        /// <param name="automaton">The automaton to test.</param>
        /// <param name="query">
        /// Optional restrictions. When the automaton is complete for the letters being used, the test is the
        /// pair automaton and runs in O(|Σ| n²) time. A partial transition function, or
        /// <see cref="ResetQuery.Enabled"/>, is decided by a power-set search.
        /// </param>
        /// <returns>True when a careful reset word exists.</returns>
        /// <exception cref="SynchronizationBudgetException">The power-set search exceeded <see cref="ResetQuery.NodeBudget"/>.</exception>
        /// <remarks>
        /// <para>
        /// On a complete automaton the pair test is necessary and sufficient (Černý's characterization: every pair
        /// of states can be merged). On a partial automaton it is only necessary; pairwise careful merges need not
        /// concatenate to one word defined on every state. This method therefore uses the power set whenever the
        /// automaton is not total for the chosen letters.
        /// </para>
        /// <para>
        /// Reference: J. Černý, "Poznámka k homogénnym experimentom s konečnými automatmi", Matematicko-fyzikálny
        /// časopis 14, 1964. The quadratic pair construction is the one in D. Eppstein, "Reset sequences for
        /// monotonic automata", SIAM Journal on Computing 19(3):500–510, 1990. doi:10.1137/0219033.
        /// Careful synchronization of partial automata is used by Alves in the TAC manuscript on initial-state opacity.
        /// </para>
        /// </remarks>
        public static bool IsSynchronizing(this DeterministicFiniteAutomaton automaton, ResetQuery query = null)
        {
            var effective = query ?? new ResetQuery();
            var result = Decide(automaton, effective);
            if (result.HasValue) return result.Value;
            var search = ResetSearch.Shortest(automaton, effective);
            if (!search.Exhausted)
                throw new SynchronizationBudgetException(search.Nodes, effective.NodeBudget.Value);
            return search.Found;
        }

        /// <summary>
        /// Determines whether every pair of states (in <see cref="ResetQuery.From"/>, or in the whole state set)
        /// has a word, defined at both states, that merges the pair.
        /// </summary>
        /// <param name="automaton">The automaton to test.</param>
        /// <param name="query">Optional alphabet, state set, and enabled-guard.</param>
        /// <returns>True when every pair is carefully mergeable.</returns>
        /// <remarks>
        /// Complexity: O(|Σ| n²) time and space. This is necessary for careful synchronization and, when every
        /// chosen letter is defined at every chosen state, also sufficient.
        /// </remarks>
        public static bool IsPairSynchronizable(this DeterministicFiniteAutomaton automaton, ResetQuery query = null)
        {
            var indexed = IndexedAutomaton.Create(automaton);
            var alphabet = Alphabet(indexed, query?.Alphabet);
            var graph = PairGraph.Build(indexed, alphabet, query?.Enabled);
            var states = query?.From == null ? indexed.AllStates().ToList() : indexed.SetOf(query.From).ToList();
            for (var i = 0; i < states.Count; i++)
            {
                for (var j = i + 1; j < states.Count; j++)
                {
                    if (graph.Distance(states[i], states[j]) < 0) return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Returns a shortest careful reset word, or null when none exists.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="query">
        /// States, letters, target set, supervisor guard, and node budget. Null asks for a shortest careful
        /// reset word of the whole state set.
        /// </param>
        /// <returns>The word, an empty list when the state set is already a singleton, or null when no word exists.</returns>
        /// <exception cref="SynchronizationBudgetException">The power-set search exceeded the node budget.</exception>
        /// <remarks>
        /// <para>
        /// Breadth-first search on the subsets reachable by letters defined on the whole current image.
        /// Complexity: O(|Σ| 2^n) time in the worst case, cut off by <see cref="ResetQuery.NodeBudget"/>.
        /// The number of stored nodes is at most 2^n.
        /// </para>
        /// <para>
        /// Set <see cref="ResetQuery.From"/> for subset synchronization (a word that merges a designated set).
        /// Set <see cref="ResetQuery.Into"/> and leave <see cref="ResetQuery.Singleton"/> true to reset into a
        /// named state, in particular the initial state (Alves and Pena, Definition 4). Set
        /// <see cref="ResetQuery.Singleton"/> false to ask only that the image land inside <see cref="ResetQuery.Into"/>.
        /// Set <see cref="ResetQuery.Enabled"/> to treat supervisor-disabled events as undefined transitions.
        /// </para>
        /// </remarks>
        public static IReadOnlyList<AbstractEvent> ShortestResetWord(this DeterministicFiniteAutomaton automaton, ResetQuery query = null)
        {
            var search = automaton.TryShortestResetWord(query);
            if (!search.Exhausted)
                throw new SynchronizationBudgetException(search.Nodes, (query ?? new ResetQuery()).NodeBudget.Value);
            return search.Found ? search.Word : null;
        }

        /// <summary>
        /// Runs the same search as <see cref="ShortestResetWord"/> and also reports the node count and whether
        /// the budget stopped the search.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="query">The query. Null resets every state.</param>
        /// <returns>The search outcome. <see cref="WordSearchResult.Found"/> is false when no word exists or the budget stopped the search.</returns>
        public static WordSearchResult TryShortestResetWord(this DeterministicFiniteAutomaton automaton, ResetQuery query = null)
        {
            return ResetSearch.Shortest(automaton, query ?? new ResetQuery());
        }

        /// <summary>
        /// Returns the length of a shortest careful reset word of every state, or null when none exists.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="nodeBudget">Optional power-set node budget.</param>
        /// <returns>The reset threshold, or null when the automaton is not carefully synchronizing.</returns>
        /// <exception cref="SynchronizationBudgetException">The budget was exceeded.</exception>
        /// <remarks>Complexity: the same power-set search as <see cref="ShortestResetWord"/>.</remarks>
        public static int? ResetThreshold(this DeterministicFiniteAutomaton automaton, int? nodeBudget = null)
        {
            var word = automaton.ShortestResetWord(new ResetQuery { NodeBudget = nodeBudget });
            return word?.Count;
        }

        /// <summary>
        /// Returns a shortest careful word that maps every state to <see cref="DeterministicFiniteAutomaton.InitialState"/>.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="nodeBudget">Optional power-set node budget.</param>
        /// <returns>The word, or null when no such word exists.</returns>
        /// <remarks>
        /// This is synchronization with respect to the initial state (Alves and Pena, IEEE TASE 2022, Definition 4;
        /// arXiv:2008.13062). Complexity: power-set breadth-first search, O(|Σ| 2^n).
        /// </remarks>
        public static IReadOnlyList<AbstractEvent> ShortestResetToInitialState(this DeterministicFiniteAutomaton automaton, int? nodeBudget = null)
        {
            return automaton.ShortestResetWord(new ResetQuery
            {
                Into = new[] { automaton.InitialState },
                Singleton = true,
                NodeBudget = nodeBudget
            });
        }

        /// <summary>
        /// Returns the set of states reached by reading <paramref name="word"/> from <paramref name="from"/>
        /// (every state when <paramref name="from"/> is null).
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="word">The word to apply.</param>
        /// <param name="from">The states to start from. Null means every state.</param>
        /// <returns>The image, or null when the word is undefined at one of the states.</returns>
        /// <remarks>Complexity: O(|word| |from|) transition lookups.</remarks>
        public static IReadOnlyCollection<AbstractState> Image(
            this DeterministicFiniteAutomaton automaton,
            IEnumerable<AbstractEvent> word,
            IEnumerable<AbstractState> from = null)
        {
            var indexed = IndexedAutomaton.Create(automaton);
            var set = from == null ? indexed.AllStates() : indexed.SetOf(from);
            var builder = new BitSet.Builder(indexed.StateCount);
            foreach (var ev in word ?? Array.Empty<AbstractEvent>())
            {
                var index = indexed.EventIndex(ev);
                if (index < 0 || !indexed.TryImage(set, index, null, builder)) return null;
                set = builder.ToSet();
            }

            return indexed.Materialize(set);
        }

        /// <summary>
        /// Returns the rank of <paramref name="word"/>, that is the number of states in its image from every state.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="word">The word. It must be defined at every state.</param>
        /// <returns>The cardinality of the image.</returns>
        /// <exception cref="InvalidOperationException">The word is undefined at some state.</exception>
        /// <remarks>A reset word has rank 1. Complexity: O(|word| n).</remarks>
        public static int Rank(this DeterministicFiniteAutomaton automaton, IEnumerable<AbstractEvent> word)
        {
            var image = automaton.Image(word);
            if (image == null)
                throw new InvalidOperationException("The word is not defined at every state.");
            return image.Count;
        }

        /// <summary>
        /// Eppstein's closest-pair reset word: while more than one state remains, append a shortest word that
        /// merges a closest pair inside the current image.
        /// </summary>
        /// <param name="automaton">A complete or partial automaton.</param>
        /// <param name="query">Optional state set, alphabet, and enabled-guard. <see cref="ResetQuery.Into"/> is not supported.</param>
        /// <returns>A careful reset word, or null when this procedure cannot find one.</returns>
        /// <remarks>
        /// <para>
        /// Pair distances are precomputed in O(|Σ| n²). On a complete synchronizing automaton the constructed word
        /// has length at most (n³ − n) / 6.
        /// </para>
        /// <para>
        /// Reference: D. Eppstein, "Reset sequences for monotonic automata", SIAM Journal on Computing 19(3):500–510,
        /// 1990. doi:10.1137/0219033. On a partial automaton the pair word is applied only when it is defined on the
        /// whole current image (the careful variant).
        /// </para>
        /// </remarks>
        public static IReadOnlyList<AbstractEvent> EppsteinResetWord(this DeterministicFiniteAutomaton automaton, ResetQuery query = null)
        {
            return ResetHeuristics.Eppstein(automaton, query);
        }

        /// <summary>
        /// Greedy reset word: append a letter that minimizes the image, and fall back to one Eppstein pair merge
        /// when no letter shrinks the image.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="query">Optional state set, alphabet, and enabled-guard.</param>
        /// <returns>A careful reset word, or null when this procedure cannot find one.</returns>
        /// <remarks>
        /// Ties keep the earliest letter of the alphabet. Complexity: O(|Σ| n²) for the pair graph, then O(|Σ| n)
        /// per reduction. The fallback is what keeps a permutation letter from looping.
        /// </remarks>
        public static IReadOnlyList<AbstractEvent> GreedyResetWord(this DeterministicFiniteAutomaton automaton, ResetQuery query = null)
        {
            return ResetHeuristics.Greedy(automaton, query);
        }

        /// <summary>
        /// Cycle reset word in the style of Trahtman's cycle heuristic.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="query">Optional state set, alphabet, and enabled-guard.</param>
        /// <returns>A careful reset word, or null when this procedure cannot find one.</returns>
        /// <remarks>
        /// <para>
        /// A letter that shrinks the image is taken immediately. When every defined letter permutes the image, the
        /// procedure looks for a short power of one letter followed by a letter that shrinks the rotated image, and
        /// otherwise falls back to one Eppstein pair merge.
        /// </para>
        /// <para>
        /// Reference: A. N. Trahtman, "A package TESTAS for checking some kinds of automata", and the cycle method
        /// compared in A. Roman, "Synchronizing finite automata with short reset words", Applied Mathematics and
        /// Computation 209(1):125–136, 2009. doi:10.1016/j.amc.2008.06.019. The published pseudocode was not
        /// re-read line by line; the rotation step is the cycle idea those comparisons describe.
        /// </para>
        /// </remarks>
        public static IReadOnlyList<AbstractEvent> CycleResetWord(this DeterministicFiniteAutomaton automaton, ResetQuery query = null)
        {
            return ResetHeuristics.Cycle(automaton, query);
        }

        /// <summary>
        /// Pair-merging reset word that always merges the least-index pair still in the image.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="query">Optional state set, alphabet, and enabled-guard.</param>
        /// <returns>A careful reset word, or null when this procedure cannot find one.</returns>
        /// <remarks>
        /// <para>
        /// Eppstein (1990) describes Natarajan's 1986 algorithm as repeated merging of pairs, and improves it by
        /// always merging a closest pair. This method is that earlier scheme: the pair is the least-index pair
        /// whose shortest merge word is defined on the current image. It is not a transcription of the FOCS paper,
        /// which was not available line by line.
        /// </para>
        /// <para>
        /// Reference: B. K. Natarajan, "An algorithmic approach to the automated design of parts orienters",
        /// 27th FOCS, 1986, pp. 132–142. doi:10.1109/SFCS.1986.5.
        /// </para>
        /// </remarks>
        public static IReadOnlyList<AbstractEvent> NatarajanResetWord(this DeterministicFiniteAutomaton automaton, ResetQuery query = null)
        {
            return ResetHeuristics.Natarajan(automaton, query);
        }

        /// <summary>
        /// SynchroP-style reset word. The potential of a set is the sum of the shortest pair-merge distances inside it.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="query">Optional state set, alphabet, and enabled-guard.</param>
        /// <returns>A careful reset word, or null when this procedure cannot find one.</returns>
        /// <remarks>
        /// <para>
        /// At each step the letter that most reduces the potential is appended. A letter that reduces neither the
        /// potential nor the image size is replaced by one Eppstein pair merge, so the loop terminates.
        /// Ties follow the alphabet order.
        /// </para>
        /// <para>
        /// Reference: A. Roman, "Synchronizing finite automata with short reset words", Applied Mathematics and
        /// Computation 209(1):125–136, 2009. doi:10.1016/j.amc.2008.06.019. The article is paywalled and was not
        /// re-read; this is the sum-of-pairwise-distances heuristic in that style, with the fallback above.
        /// </para>
        /// </remarks>
        public static IReadOnlyList<AbstractEvent> SynchroPResetWord(this DeterministicFiniteAutomaton automaton, ResetQuery query = null)
        {
            return ResetHeuristics.SynchroP(automaton, query);
        }

        /// <summary>
        /// SynchroPL-style reset word: the same potential as <see cref="SynchroPResetWord"/> with a one-letter lookahead.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="query">Optional state set, alphabet, and enabled-guard.</param>
        /// <returns>A careful reset word, or null when this procedure cannot find one.</returns>
        /// <remarks>
        /// The chosen move is the length-1 or length-2 word of least potential that strictly improves the potential
        /// or the image size. Otherwise one Eppstein pair merge is used. Same citation and the same caveat as
        /// <see cref="SynchroPResetWord"/>.
        /// </remarks>
        public static IReadOnlyList<AbstractEvent> SynchroPLResetWord(this DeterministicFiniteAutomaton automaton, ResetQuery query = null)
        {
            return ResetHeuristics.SynchroPL(automaton, query);
        }

        private static bool? Decide(DeterministicFiniteAutomaton automaton, ResetQuery query)
        {
            if (query.Into != null || !query.Singleton) return null;
            var indexed = IndexedAutomaton.Create(automaton);
            var alphabet = Alphabet(indexed, query.Alphabet);
            if (!Total(indexed, alphabet, query.Enabled)) return null;
            var graph = PairGraph.Build(indexed, alphabet, query.Enabled);
            var states = query.From == null ? indexed.AllStates().ToList() : indexed.SetOf(query.From).ToList();
            for (var i = 0; i < states.Count; i++)
            {
                for (var j = i + 1; j < states.Count; j++)
                {
                    if (graph.Distance(states[i], states[j]) < 0) return false;
                }
            }

            return true;
        }

        private static bool Total(IndexedAutomaton indexed, List<int> alphabet, Func<AbstractState, AbstractEvent, bool> enabled)
        {
            if (alphabet.Count == 0) return indexed.StateCount <= 1;
            foreach (var ev in alphabet)
            {
                if (ev < 0) return false;
                for (var state = 0; state < indexed.StateCount; state++)
                {
                    if (!indexed.IsDefined(state, ev, enabled)) return false;
                }
            }

            return true;
        }

        private static List<int> Alphabet(IndexedAutomaton indexed, IEnumerable<AbstractEvent> alphabet)
        {
            var list = new List<int>();
            var events = alphabet ?? (IEnumerable<AbstractEvent>)indexed.Events;
            foreach (var ev in events)
                list.Add(indexed.EventIndex(ev));
            return list;
        }

    }
}
