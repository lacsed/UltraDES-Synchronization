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
            effective.CancellationToken.ThrowIfCancellationRequested();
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
            query?.CancellationToken.ThrowIfCancellationRequested();
            var indexed = IndexedAutomaton.Create(automaton);
            var alphabet = Alphabet(indexed, query?.Alphabet);
            var graph = PairGraph.Build(indexed, alphabet, query?.Enabled, query?.CancellationToken ?? default);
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
        /// <param name="cancellationToken">Cancels the power-set search.</param>
        /// <returns>The reset threshold, or null when the automaton is not carefully synchronizing.</returns>
        /// <exception cref="SynchronizationBudgetException">The budget was exceeded.</exception>
        /// <remarks>Complexity: the same power-set search as <see cref="ShortestResetWord"/>.</remarks>
        public static int? ResetThreshold(
            this DeterministicFiniteAutomaton automaton,
            int? nodeBudget = null,
            CancellationToken cancellationToken = default)
        {
            var word = automaton.ShortestResetWord(new ResetQuery { NodeBudget = nodeBudget, CancellationToken = cancellationToken });
            return word?.Count;
        }

        /// <summary>
        /// Returns a shortest careful word that maps every state to <see cref="DeterministicFiniteAutomaton.InitialState"/>.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="nodeBudget">Optional power-set node budget.</param>
        /// <param name="cancellationToken">Cancels the power-set search.</param>
        /// <returns>The word, or null when no such word exists.</returns>
        /// <remarks>
        /// This is synchronization with respect to the initial state (Alves and Pena, IEEE TASE 2022, Definition 4;
        /// arXiv:2008.13062). Complexity: power-set breadth-first search, O(|Σ| 2^n).
        /// </remarks>
        public static IReadOnlyList<AbstractEvent> ShortestResetToInitialState(
            this DeterministicFiniteAutomaton automaton,
            int? nodeBudget = null,
            CancellationToken cancellationToken = default)
        {
            return automaton.ShortestResetWord(new ResetQuery
            {
                Into = new[] { automaton.InitialState },
                Singleton = true,
                NodeBudget = nodeBudget,
                CancellationToken = cancellationToken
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
        /// Pair distances are a breadth-first forest, O(|Σ| n²). The image of every state under each pair word is
        /// then filled from that forest in O(n³), which is Eppstein's implementation of the loop. On a complete
        /// synchronizing automaton the constructed word has length at most (n³ − n) / 6. The pair chosen at each
        /// step is a closest pair; ties keep the least state indices.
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
        /// Trahtman's cycle modification of Eppstein's algorithm.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="query">Optional state set, alphabet, and enabled-guard.</param>
        /// <returns>A careful reset word, or null when this procedure cannot find one.</returns>
        /// <remarks>
        /// <para>
        /// The pair is chosen exactly as in <see cref="EppsteinResetWord"/>. Instead of appending its merging word
        /// w once, the method appends the power w^k for the smallest k at which the image size stops decreasing.
        /// This is not Roman's cycle rule, which keeps one state of the pair fixed.
        /// </para>
        /// <para>
        /// Reference: A. N. Trahtman, "An efficient algorithm finds noticeable trends and examples concerning the
        /// Černý conjecture", arXiv:0709.1197, 2007. The arXiv text is the version cited here; it notes that it
        /// differs from the MFCS 2006 paper.
        /// </para>
        /// </remarks>
        public static IReadOnlyList<AbstractEvent> CycleResetWord(this DeterministicFiniteAutomaton automaton, ResetQuery query = null)
        {
            return ResetHeuristics.Cycle(automaton, query);
        }

        /// <summary>
        /// Natarajan's greedy pair-merging reset word (Algorithm 2).
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="query">Optional state set, alphabet, and enabled-guard.</param>
        /// <returns>A careful reset word, or null when no pair in the current image can be merged.</returns>
        /// <remarks>
        /// <para>
        /// Algorithm 2 picks any two states in the current image and any word that merges them. The paper states
        /// no pair-selection rule and obtains the merging word by depth-first search, so the word depends on the
        /// order of the adjacency lists. This method is deterministic: it merges the least-index pair, in the
        /// indexed state order, by a shortest careful word. For the monotonic triple search see
        /// <see cref="NatarajanReset.NatarajanAlgorithm2PrimeResetWord"/>. On complete automata the
        /// pair construction and at most n merges take O(|Σ| n² + n⁴) time.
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
        /// SynchroP reset word. At each step the active pair of least cost is merged by its shortest word.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="query">Optional state set, alphabet, and enabled-guard.</param>
        /// <param name="cost">
        /// <see cref="SynchroCost.ImagePotential"/> (the default) or <see cref="SynchroCost.PairwiseDelta"/>.
        /// </param>
        /// <returns>A careful reset word, or null when some pair has no merging word.</returns>
        /// <remarks>
        /// <para>
        /// Phase 1 stores a shortest careful merging word of every pair. Letters are tried in alphabet order, so
        /// among equal-length words the one found first by that search is kept. Phase 2 appends the word of the
        /// active pair whose cost is strictly smallest. Ties keep the first pair when states are ordered by name,
        /// which is the numeric order 0, 1, 2, … of Roman's example.
        /// In SynchroPL the letter L is the length of that merging word, added to the cost. It is not a lookahead.
        /// Both procedures look exactly one merging word ahead.
        /// </para>
        /// <para>
        /// The default cost is the sum of merge distances over the unordered pairs of the image, from Roman,
        /// Applied Mathematics and Computation 209(1):125–136, 2009, doi:10.1016/j.amc.2008.06.019, as restated by
        /// Sarac, Altun, Atam, Karahoda, Kaya, and Yenigun, Expert Systems with Applications 168:114203, 2021,
        /// doi:10.1016/j.eswa.2020.114203. <see cref="SynchroCost.PairwiseDelta"/> is the 2007 sum of distance
        /// changes over the pairs that are active before the word is applied; the chosen pair contributes 0
        /// (Roman, Proceedings of WASET, 2007). On the 5-state example of that paper the two costs disagree.
        /// The same paper's Table IV prints 0 for the last step; the 2007 formula gives 5 there.
        /// </para>
        /// <para>Phase 1 uses reverse pair distances and parallel, alphabet-ordered reconstruction in
        /// O(|Σ| n² + n⁴) time. Phase 2 scores O(n³) candidates, each taking O(n L + n²) time for
        /// image potential or O(n² L) for pairwise delta, where L is the longest pair word.</para>
        /// </remarks>
        public static IReadOnlyList<AbstractEvent> SynchroPResetWord(
            this DeterministicFiniteAutomaton automaton,
            ResetQuery query = null,
            SynchroCost cost = SynchroCost.ImagePotential)
        {
            return SynchroHeuristics.SynchroP(automaton, query, cost);
        }

        /// <summary>
        /// SynchroPL reset word: <see cref="SynchroPResetWord"/> with the length of the merging word added to the cost.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="query">Optional state set, alphabet, and enabled-guard.</param>
        /// <param name="cost">
        /// <see cref="SynchroCost.ImagePotential"/> (the default) or <see cref="SynchroCost.PairwiseDelta"/>.
        /// </param>
        /// <returns>A careful reset word, or null when some pair has no merging word.</returns>
        /// <remarks>
        /// L is the length reward, not a lookahead. Same phases, tie break, costs, and citations as
        /// <see cref="SynchroPResetWord"/>, including its complexity. On Roman's 5-state example the default cost returns the word
        /// abbabbbababba of length 13, and the 2007 cost returns abbababbababba of length 14.
        /// </remarks>
        public static IReadOnlyList<AbstractEvent> SynchroPLResetWord(
            this DeterministicFiniteAutomaton automaton,
            ResetQuery query = null,
            SynchroCost cost = SynchroCost.ImagePotential)
        {
            return SynchroHeuristics.SynchroPL(automaton, query, cost);
        }

        /// <summary>
        /// Whether every letter preserves the cyclic order: after adjacent duplicates are removed, the image of the
        /// order is a subsequence of one rotation of that order.
        /// </summary>
        /// <param name="automaton">The automaton. A partial transition makes the result false.</param>
        /// <param name="cyclicOrder">
        /// The cyclic order. Null uses the indexed order, which places the initial state first.
        /// </param>
        /// <returns>True when the automaton is monotonic on <paramref name="cyclicOrder"/>.</returns>
        /// <remarks>
        /// Reference: D. Eppstein, SIAM Journal on Computing 19(3):500–510, 1990, the definition used for Theorem 1.
        /// </remarks>
        public static bool IsMonotonic(this DeterministicFiniteAutomaton automaton, IReadOnlyList<AbstractState> cyclicOrder = null)
        {
            var indexed = IndexedAutomaton.Create(automaton);
            var alphabet = new List<int>(indexed.EventCount);
            for (var i = 0; i < indexed.EventCount; i++)
                alphabet.Add(i);
            return MonotonicReset.IsMonotonic(indexed, alphabet, MonotonicReset.CycleOf(indexed, cyclicOrder), null);
        }

        /// <summary>
        /// Shortest careful reset of a monotonic automaton, by breadth-first search on cyclic intervals.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="query">Optional state set, alphabet, and enabled-guard. <see cref="ResetQuery.Into"/> is ignored.</param>
        /// <param name="cyclicOrder">
        /// The cyclic order. Null uses the indexed order, which places the initial state first.
        /// </param>
        /// <returns>
        /// A shortest reset word, or null when the automaton is not monotonic on the requested alphabet or no reset exists.
        /// The length is at most n² − 2n + 1 when a reset exists.
        /// </returns>
        /// <remarks>
        /// Reference: D. Eppstein, SIAM Journal on Computing 19(3):500–510, 1990, Theorem 1. Complexity O(|Σ| n²)
        /// after the preimage arcs are known.
        /// </remarks>
        public static IReadOnlyList<AbstractEvent> ShortestMonotonicResetWord(
            this DeterministicFiniteAutomaton automaton,
            ResetQuery query = null,
            IReadOnlyList<AbstractState> cyclicOrder = null)
        {
            query?.CancellationToken.ThrowIfCancellationRequested();
            var indexed = IndexedAutomaton.Create(automaton);
            var alphabet = new List<int>();
            var events = query?.Alphabet == null ? (IEnumerable<AbstractEvent>)indexed.Events : query.Alphabet;
            foreach (var ev in events)
                alphabet.Add(indexed.EventIndex(ev));
            var cycle = MonotonicReset.CycleOf(indexed, cyclicOrder);
            var start = query?.From == null ? indexed.AllStates().ToList() : indexed.SetOf(query.From).ToList();
            var word = MonotonicReset.ShortestWord(indexed, alphabet, cycle, start, query?.Enabled, query?.CancellationToken ?? default);
            if (word == null) return null;
            var result = new AbstractEvent[word.Count];
            for (var i = 0; i < word.Count; i++)
                result[i] = indexed.Events[word[i]];
            return result;
        }

        private static bool? Decide(DeterministicFiniteAutomaton automaton, ResetQuery query)
        {
            if (query.Into != null || !query.Singleton) return null;
            var indexed = IndexedAutomaton.Create(automaton);
            var alphabet = Alphabet(indexed, query.Alphabet);
            if (!Total(indexed, alphabet, query.Enabled)) return null;
            var graph = PairGraph.Build(indexed, alphabet, query.Enabled, query.CancellationToken);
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
