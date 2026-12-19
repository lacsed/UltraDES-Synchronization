using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// Reset words that enforce initial-state opacity, as defined by Alves in the TAC manuscript
    /// "Hiding the Initial State" and its companion <c>resetopacity.py</c>. The earlier multi-agent
    /// write-up is "Enforcing Initial-State Opacity in Multi-Agent Systems Using Synchronizing Automata".
    /// </summary>
    public static class OpacityExtensions
    {
        /// <summary>
        /// Breadth-first search of Algorithm 1 for Γ_INC, Γ_SYN, or Γ_PUB.
        /// </summary>
        /// <param name="plant">The partial or complete plant.</param>
        /// <param name="secret">Secret initial states QS. The enumeration order is kept for the node identity of Γ_INC only as a set.</param>
        /// <param name="nonSecret">Non-secret initial states QNS.</param>
        /// <param name="forcible">Letters the search may append, in the order they are tried. The order selects which shortest word is returned.</param>
        /// <param name="goal">Γ_INC, Γ_SYN, or Γ_PUB.</param>
        /// <param name="observable">Observation map. Required for <see cref="OpacityGoal.Public"/>.</param>
        /// <param name="nodeBudget">Optional cap on stored nodes, matching <c>max_nodes</c>.</param>
        /// <param name="cancellationToken">Cancels the search, including any nested inclusion tests.</param>
        /// <returns>
        /// The shortest admissible word for that goal, together with the number of stored nodes.
        /// Γ_SYN uses the pair nodes (A, B) of Algorithm 1, not the subset optimization, so the node count
        /// matches the companion code.
        /// </returns>
        /// <remarks>
        /// <para>
        /// A letter is applied only when it is defined on every state of A ∪ B (careful). The inclusion goal is
        /// δ(QS, w) ⊆ δ(QNS, w), the containment certificate. The synchronization goal is |δ(QS, w) ∪ δ(QNS, w)| = 1.
        /// The public goal is initial-state opacity of the plant for the current images, which holds in particular
        /// when the certificate holds.
        /// </para>
        /// <para>
        /// Complexity: O(M |Σ_f| |Q0|) transitions for Γ_INC and Γ_SYN, where M ≤ 4^|Q| is the number of image pairs,
        /// and each Γ_PUB goal test is one projected inclusion. With Γ_SYN the same shortest word can be computed
        /// on the subsets δ(Q0, u) in O(|Σ_f| 2^|Q|) ; use <see cref="SynchronizationExtensions.ShortestResetWord"/>
        /// for that search. This method keeps the pair search so that node counts stay comparable to Algorithm 1.
        /// </para>
        /// <para>
        /// Reference: Alves, "Hiding the Initial State: Synchronizing Words for Publicly and Privately Safe
        /// Enforcement of Initial-State Opacity", Algorithm 1 and Theorems 6–8 of the TAC manuscript
        /// (companion file <c>3.TAC-full.tex</c>).
        /// </para>
        /// </remarks>
        public static WordSearchResult SynthesizeOpacityReset(
            this DeterministicFiniteAutomaton plant,
            IEnumerable<AbstractState> secret,
            IEnumerable<AbstractState> nonSecret,
            IEnumerable<AbstractEvent> forcible,
            OpacityGoal goal,
            IEnumerable<AbstractEvent> observable = null,
            int? nodeBudget = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return OpacityEngine.Synthesize(
                plant,
                secret.ToList(),
                nonSecret.ToList(),
                forcible.ToList(),
                goal,
                observable,
                nodeBudget,
                cancellationToken);
        }

        /// <summary>
        /// Shortest careful word such that every secret initial state shares its image with at least
        /// <paramref name="anonymity"/> non-secret initial states.
        /// </summary>
        /// <param name="plant">The plant.</param>
        /// <param name="secret">Secret initials, in the order stored in the image map.</param>
        /// <param name="nonSecret">Non-secret initials, appended after <paramref name="secret"/> in the image map.</param>
        /// <param name="forcible">Letters, in the order they are tried.</param>
        /// <param name="anonymity">The margin k. Must be at least 1.</param>
        /// <param name="nodeBudget">Optional cap on stored image maps.</param>
        /// <param name="cancellationToken">Cancels the search, including any nested inclusion tests.</param>
        /// <returns>The shortest k-anonymous word and the number of image maps stored.</returns>
        /// <remarks>
        /// <para>
        /// The search state is the tuple (δ(i, u)) for i in QS then QNS, as in the companion
        /// <c>synthesize_anonymous</c>. Node counts therefore depend on that order and on the letter order.
        /// Complexity: at most |Q|^|Q0| nodes, each expanded in O(|Σ_f| |Q0|) transitions.
        /// </para>
        /// <para>
        /// Reference: Alves, TAC manuscript, the k-anonymity definition and the proposition that a k-anonymous
        /// word is PP-safe and every secret observation keeps at least k non-secret initials in the estimate.
        /// 1-anonymity is the containment certificate.
        /// </para>
        /// </remarks>
        public static WordSearchResult ShortestAnonymousWord(
            this DeterministicFiniteAutomaton plant,
            IEnumerable<AbstractState> secret,
            IEnumerable<AbstractState> nonSecret,
            IEnumerable<AbstractEvent> forcible,
            int anonymity,
            int? nodeBudget = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return OpacityEngine.Anonymous(
                plant,
                secret.ToList(),
                nonSecret.ToList(),
                forcible.ToList(),
                anonymity,
                nodeBudget,
                cancellationToken);
        }

        /// <summary>
        /// Decides whether the projection of L(left) from <paramref name="leftInitial"/> is contained in the
        /// projection of L(right) from <paramref name="rightInitial"/>.
        /// </summary>
        /// <param name="left">Automaton generating the left language.</param>
        /// <param name="leftInitial">Possible initial states of the left language.</param>
        /// <param name="right">Automaton generating the right language.</param>
        /// <param name="rightInitial">Possible initial states of the right language.</param>
        /// <param name="observable">Events the observer sees. Every other event of each automaton is unobservable.</param>
        /// <param name="cancellationToken">Cancels the search, including any nested inclusion tests.</param>
        /// <returns>The decision and, when the inclusion fails, a shortest offending observation.</returns>
        /// <remarks>
        /// <para>
        /// Subset construction on the pair (unobservable closure of the left estimate, unobservable closure of the
        /// right estimate). Observable letters are tried in ordinal order of their names, matching
        /// <c>proj_inclusion</c> in <c>resetopacity.py</c>.
        /// </para>
        /// <para>Complexity: exponential in |Q| in the worst case (determinization).</para>
        /// </remarks>
        public static InclusionResult ProjectedInclusion(
            DeterministicFiniteAutomaton left,
            IEnumerable<AbstractState> leftInitial,
            DeterministicFiniteAutomaton right,
            IEnumerable<AbstractState> rightInitial,
            IEnumerable<AbstractEvent> observable,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var leftIndex = IndexedAutomaton.Create(left);
            var rightIndex = IndexedAutomaton.Create(right);
            return LanguageInclusion.Projected(
                leftIndex,
                leftIndex.SetOf(leftInitial),
                rightIndex,
                rightIndex.SetOf(rightInitial),
                observable, cancellationToken);
        }

        /// <summary>
        /// Strong initial-state opacity: P_o(L(G, QS)) is contained in P_o(L(G, QNS)).
        /// </summary>
        /// <param name="plant">The plant.</param>
        /// <param name="secret">Secret initial states.</param>
        /// <param name="nonSecret">Non-secret initial states.</param>
        /// <param name="observable">Events the intruder observes.</param>
        /// <param name="cancellationToken">Cancels the search, including any nested inclusion tests.</param>
        /// <returns>The inclusion decision and a shortest observation that reveals the secret, if any.</returns>
        /// <remarks>
        /// Reference: Alves, TAC manuscript, the definition of strong initial-state opacity.
        /// Complexity: one projected inclusion.
        /// </remarks>
        public static InclusionResult IsInitialStateOpaque(
            this DeterministicFiniteAutomaton plant,
            IEnumerable<AbstractState> secret,
            IEnumerable<AbstractState> nonSecret,
            IEnumerable<AbstractEvent> observable,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ProjectedInclusion(plant, secret, plant, nonSecret, observable, cancellationToken);
        }

        /// <summary>
        /// Whether δ(secret, word) is contained in δ(nonSecret, word). Both images must be defined.
        /// </summary>
        /// <param name="plant">The plant.</param>
        /// <param name="word">The candidate word.</param>
        /// <param name="secret">Secret initials.</param>
        /// <param name="nonSecret">Non-secret initials.</param>
        /// <returns>True when the containment certificate holds.</returns>
        /// <remarks>
        /// Complexity: O(|word| |Q0|). Reference: Alves, TAC manuscript, Corollary on the certificate
        /// δ(QS, w) ⊆ δ(QNS, w), which implies the reset is PP-safe for every observation map.
        /// </remarks>
        public static bool SatisfiesContainment(
            this DeterministicFiniteAutomaton plant,
            IEnumerable<AbstractEvent> word,
            IEnumerable<AbstractState> secret,
            IEnumerable<AbstractState> nonSecret)
        {
            var secretList = secret.ToList();
            var nonSecretList = nonSecret.ToList();
            var left = plant.Image(word, secretList);
            var right = plant.Image(word, nonSecretList);
            if (left == null || right == null) return false;
            var rightSet = new HashSet<AbstractState>(right);
            foreach (var state in left)
            {
                if (!rightSet.Contains(state)) return false;
            }

            return true;
        }

        /// <summary>
        /// Whether <paramref name="word"/> is defined at every state in <paramref name="initials"/>.
        /// </summary>
        /// <param name="plant">The plant.</param>
        /// <param name="word">The word.</param>
        /// <param name="initials">The states that must admit the word.</param>
        /// <returns>True when the word is admissible for those states.</returns>
        public static bool IsAdmissible(
            this DeterministicFiniteAutomaton plant,
            IEnumerable<AbstractEvent> word,
            IEnumerable<AbstractState> initials)
        {
            return plant.Image(word, initials) != null;
        }

        /// <summary>
        /// Public safety of the forced prefix: the closed loop is initial-state opaque for (QS, QNS).
        /// </summary>
        /// <param name="plant">The plant that executes the prefix.</param>
        /// <param name="word">The forced word.</param>
        /// <param name="secret">Secret initials.</param>
        /// <param name="nonSecret">Non-secret initials.</param>
        /// <param name="observable">Events the intruder observes.</param>
        /// <param name="cancellationToken">Cancels the search, including any nested inclusion tests.</param>
        /// <returns>True when the mechanism is publicly safe.</returns>
        /// <remarks>
        /// Reference: Alves, TAC manuscript, public safety of R_w. The closed loop runs <paramref name="word"/>
        /// and then behaves as the plant. Complexity: one exponential projected inclusion.
        /// </remarks>
        public static bool IsPubliclySafe(
            this DeterministicFiniteAutomaton plant,
            IReadOnlyList<AbstractEvent> word,
            IEnumerable<AbstractState> secret,
            IEnumerable<AbstractState> nonSecret,
            IEnumerable<AbstractEvent> observable,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var loop = plant.ForcedPrefix(word);
            var secretList = secret.ToList();
            var nonSecretList = nonSecret.ToList();
            return ProjectedInclusion(
                loop.Automaton,
                secretList.Select(state => loop.InitialOf[state]),
                loop.Automaton,
                nonSecretList.Select(state => loop.InitialOf[state]),
                observable, cancellationToken).Included;
        }

        /// <summary>
        /// Private safety of the forced prefix: every observation of the closed loop from Q0 is an observation
        /// the original plant can produce from a non-secret initial state.
        /// </summary>
        /// <param name="plant">The plant.</param>
        /// <param name="word">The forced word.</param>
        /// <param name="initials">Q0, the initials the intruder considers. Typically QS ∪ QNS.</param>
        /// <param name="nonSecret">Non-secret initials of the original plant.</param>
        /// <param name="observable">Events the intruder observes.</param>
        /// <param name="cancellationToken">Cancels the search, including any nested inclusion tests.</param>
        /// <returns>True when the mechanism is privately safe.</returns>
        /// <remarks>Reference: Alves, TAC manuscript, private safety of R_w. Complexity: one exponential projected inclusion.</remarks>
        public static bool IsPrivatelySafe(
            this DeterministicFiniteAutomaton plant,
            IReadOnlyList<AbstractEvent> word,
            IEnumerable<AbstractState> initials,
            IEnumerable<AbstractState> nonSecret,
            IEnumerable<AbstractEvent> observable,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var loop = plant.ForcedPrefix(word);
            var initialList = initials.ToList();
            return ProjectedInclusion(
                loop.Automaton,
                initialList.Select(state => loop.InitialOf[state]),
                plant,
                nonSecret,
                observable, cancellationToken).Included;
        }

        /// <summary>
        /// Builds the closed loop that executes <paramref name="word"/> from every plant state and then follows
        /// <paramref name="post"/> (the plant itself when <paramref name="post"/> is null).
        /// </summary>
        /// <param name="plant">The automaton that executes the prefix.</param>
        /// <param name="word">The forced word. A letter undefined at a state simply has no transition there.</param>
        /// <param name="post">Behavior after the prefix. Null means <paramref name="plant"/>.</param>
        /// <returns>The closed loop and the map from each plant state to the state where its prefix starts.</returns>
        /// <remarks>
        /// Reference: Alves, TAC manuscript, the construction G_w, including the post-automaton used for a fresh
        /// reset event (the prefix runs on the augmented plant and the suffix runs on the original plant).
        /// </remarks>
        public static ClosedLoopResult ForcedPrefix(
            this DeterministicFiniteAutomaton plant,
            IReadOnlyList<AbstractEvent> word,
            DeterministicFiniteAutomaton post = null)
        {
            return OpacityEngine.ForcedPrefix(plant, word ?? Array.Empty<AbstractEvent>(), post);
        }

        /// <summary>
        /// Output-channel prefix: the observer sees <paramref name="prefix"/> while the plant state stays put,
        /// and the plant then runs unchanged.
        /// </summary>
        /// <param name="plant">The plant.</param>
        /// <param name="prefix">The inserted observation. It is enabled from every pre-state, even where the plant has no such transition.</param>
        /// <returns>The insertion automaton.</returns>
        /// <remarks>
        /// Reference: Alves, TAC manuscript, the fixed-prefix comparison with Ji, Yin, and Lafortune. Public safety
        /// of this mechanism is equivalent to the plant already being initial-state opaque.
        /// </remarks>
        public static ClosedLoopResult PrefixOutputInsertion(
            this DeterministicFiniteAutomaton plant,
            IReadOnlyList<AbstractEvent> prefix)
        {
            return OpacityEngine.PrefixInsertion(plant, prefix ?? Array.Empty<AbstractEvent>());
        }

        /// <summary>
        /// Closed loop that runs <paramref name="word"/> on the plant and then runs the synchronous product of
        /// <paramref name="supervisor"/> and the plant, started from the supervisor's initial state.
        /// </summary>
        /// <param name="plant">The plant.</param>
        /// <param name="supervisor">The supervisor, started after the reset.</param>
        /// <param name="word">The reset word executed before the supervisor starts.</param>
        /// <returns>The supervised closed loop.</returns>
        /// <remarks>
        /// Reference: Alves, TAC manuscript, the corollary on supervised operation after the reset. The post-reset
        /// language from i is the prefix of w followed by w L(S || G, (x0, δ(i, w))).
        /// </remarks>
        public static ClosedLoopResult SupervisedPrefix(
            this DeterministicFiniteAutomaton plant,
            DeterministicFiniteAutomaton supervisor,
            IReadOnlyList<AbstractEvent> word)
        {
            return OpacityEngine.SupervisedPrefix(plant, supervisor, word ?? Array.Empty<AbstractEvent>());
        }

        /// <summary>
        /// Minimum initial-state estimate of a closed loop, over observations that a secret initial state can produce.
        /// </summary>
        /// <param name="closedLoop">The closed-loop automaton, usually <see cref="ClosedLoopResult.Automaton"/>.</param>
        /// <param name="initialOf">Map from a plant initial state to its closed-loop state.</param>
        /// <param name="initials">Initial states the intruder considers.</param>
        /// <param name="secret">Secret members of <paramref name="initials"/>.</param>
        /// <param name="observable">Events the intruder observes.</param>
        /// <param name="cancellationToken">Cancels the search, including any nested inclusion tests.</param>
        /// <returns>The minimum estimate, its non-secret part, and the number of estimator nodes.</returns>
        /// <remarks>
        /// Reference: Alves, TAC manuscript case study, and the k-anonymity proposition. Complexity is that of the
        /// subset construction on pairs (initial state, current state).
        /// </remarks>
        public static EstimateSnapshot MinimumInitialEstimate(
            DeterministicFiniteAutomaton closedLoop,
            IReadOnlyDictionary<AbstractState, AbstractState> initialOf,
            IEnumerable<AbstractState> initials,
            IEnumerable<AbstractState> secret,
            IEnumerable<AbstractEvent> observable,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return OpacityEngine.MinEstimate(closedLoop, initialOf, initials.ToList(), secret.ToList(), observable, cancellationToken);
        }

        /// <summary>
        /// Glues a Černý automaton of |Q| states onto the plant through a bijection that sends
        /// <paramref name="nominal"/> to Černý state 1. The Černý word of length (|Q| − 1)² then resets every state to
        /// <paramref name="nominal"/>, and the plant's old transitions are unchanged.
        /// </summary>
        /// <param name="plant">The plant. Needs at least two states.</param>
        /// <param name="nominal">The state the Černý word resets to. It is sent to Černý state 1.</param>
        /// <param name="resetLetter">Fresh letter a of the Černý automaton.</param>
        /// <param name="cycleLetter">Fresh letter b of the Černý automaton.</param>
        /// <param name="pi">
        /// Optional bijection from plant states to 0..n−1 with <paramref name="nominal"/> mapped to 1.
        /// When null, the remaining states follow <see cref="DeterministicFiniteAutomaton.States"/> and receive
        /// the Černý states {0, 2, 3, ..., n−1} in that order.
        /// </param>
        /// <returns>The merged automaton and the bijection that was used.</returns>
        /// <remarks>
        /// <para>
        /// Reference: Alves, TAC manuscript, Definition of Merge and the theorem that R_{w_n} is PP-safe for every
        /// observation map. The same construction is in the multi-agent manuscript. The companion implementation is
        /// <c>merge</c> in <c>resetopacity.py</c>.
        /// </para>
        /// <para>Complexity: O(|δ| + n) to copy the plant and add the two letters.</para>
        /// </remarks>
        public static MergeResult MergeWithCerny(
            this DeterministicFiniteAutomaton plant,
            AbstractState nominal,
            AbstractEvent resetLetter,
            AbstractEvent cycleLetter,
            IDictionary<AbstractState, int> pi = null)
        {
            return OpacityEngine.Merge(plant, nominal, resetLetter, cycleLetter, pi);
        }

        /// <summary>
        /// Concatenates a shortest careful reset word of each component, on that component's own letters.
        /// </summary>
        /// <param name="components">
        /// Each triple is a component, the states that must be merged (not necessarily every state), and the
        /// private letters that may be used, in search order.
        /// </param>
        /// <param name="cancellationToken">Cancels the search, including any nested inclusion tests.</param>
        /// <returns>
        /// The concatenation. <see cref="WordSearchResult.Found"/> is false when any component has no careful
        /// reset word. <see cref="WordSearchResult.Nodes"/> sums the subset-search node counts.
        /// </returns>
        /// <remarks>
        /// <para>
        /// This is the modular synthesis for a product whose reset letters are private to each factor: a reset word
        /// of a factor, read in the product, moves only that factor. The manufacturing cell uses it on each indexing
        /// table, the robot, and the states {I, B} of the machine.
        /// </para>
        /// <para>
        /// Reference: Alves, TAC manuscript, the modular-synthesis theorem. Complexity: one subset breadth-first
        /// search per component.
        /// </para>
        /// </remarks>
        public static WordSearchResult ModularResetWord(
            IEnumerable<(DeterministicFiniteAutomaton Automaton, IEnumerable<AbstractState> States, IEnumerable<AbstractEvent> Alphabet)> components,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var word = new List<AbstractEvent>();
            var nodes = 0;
            foreach (var component in components)
            {
                var result = component.Automaton.TryShortestResetWord(new ResetQuery
                {
                    From = component.States,
                    Alphabet = component.Alphabet,
                    CancellationToken = cancellationToken,
                    Singleton = true
                });
                nodes += result.Nodes;
                if (!result.Found)
                    return new WordSearchResult(false, result.Exhausted, nodes, word);
                word.AddRange(result.Word);
            }

            return new WordSearchResult(true, true, nodes, word);
        }
    }
}
