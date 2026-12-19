using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// Outcome of a breadth-first reset or opacity search.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="Found"/> is true when a shortest word was returned. The word may be empty when the
    /// start node already satisfies the goal. <see cref="Exhausted"/> is false only when the node budget
    /// stopped the search before the goal was found and before the reachable graph was finished.
    /// <see cref="Nodes"/> counts every node entered in the parent map, including the goal, matching the
    /// companion implementation of Algorithm 1 in the TAC manuscript (<c>resetopacity.py</c>).
    /// </para>
    /// </remarks>
    public sealed class WordSearchResult
    {
        /// <summary>
        /// Initializes a search outcome.
        /// </summary>
        /// <param name="found">Whether a word satisfying the goal was found.</param>
        /// <param name="exhausted">Whether the search proved the answer (found a word, or proved that none exists).</param>
        /// <param name="nodes">Number of nodes stored in the breadth-first parent map.</param>
        /// <param name="word">The word that was found, or an empty list when there is no word.</param>
        public WordSearchResult(bool found, bool exhausted, int nodes, IReadOnlyList<AbstractEvent> word)
        {
            Found = found;
            Exhausted = exhausted;
            Nodes = nodes;
            Word = word ?? Array.Empty<AbstractEvent>();
        }

        /// <summary>Gets a value indicating whether a word satisfying the goal was found.</summary>
        public bool Found { get; }

        /// <summary>Gets a value indicating whether the search ran to a proof, rather than stopping on the node budget.</summary>
        public bool Exhausted { get; }

        /// <summary>Gets the number of breadth-first nodes stored, including the goal node when one was found.</summary>
        public int Nodes { get; }

        /// <summary>Gets the word that was found, or an empty list when <see cref="Found"/> is false.</summary>
        public IReadOnlyList<AbstractEvent> Word { get; }
    }

    /// <summary>
    /// Parameters of a careful reset-word query on an UltraDES automaton.
    /// </summary>
    /// <remarks>
    /// A letter is applied to a set only when it is defined at every state of that set (careful synchronization
    /// of a partial transition function). <see cref="Enabled"/> can reject further letters, which is how a
    /// supervisor-disabled event is treated as an undefined transition without editing the plant.
    /// </remarks>
    public sealed class ResetQuery
    {
        /// <summary>
        /// Gets or sets the states the word must be defined on and must map together.
        /// When null, every state of the automaton is used.
        /// </summary>
        public IEnumerable<AbstractState> From { get; set; }

        /// <summary>
        /// Gets or sets the letters the search may append, in the order they are tried.
        /// The order changes which shortest word is returned when several have the same length.
        /// When null, <see cref="DeterministicFiniteAutomaton.Events"/> is used.
        /// </summary>
        public IEnumerable<AbstractEvent> Alphabet { get; set; }

        /// <summary>
        /// Gets or sets the set the image must land in.
        /// When <see cref="Singleton"/> is true and this is a singleton, the word resets to that state
        /// (synchronization with respect to a named state).
        /// When <see cref="Singleton"/> is false, the word is a shortest careful word into this subset.
        /// </summary>
        public IEnumerable<AbstractState> Into { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the image must be a singleton.
        /// The default is true (a reset word). Set this to false together with <see cref="Into"/> to ask
        /// only that the image be contained in <see cref="Into"/>.
        /// </summary>
        public bool Singleton { get; set; } = true;

        /// <summary>
        /// Gets or sets an extra guard. When it returns false, the transition is treated as undefined
        /// even if the plant has it. Use this for events a supervisor disables.
        /// </summary>
        public Func<AbstractState, AbstractEvent, bool> Enabled { get; set; }

        /// <summary>
        /// Gets or sets the maximum number of power-set nodes stored. Null means no budget.
        /// The search stops after the map grows strictly past this value, matching <c>max_nodes</c> in
        /// <c>resetopacity.py</c>.
        /// </summary>
        public int? NodeBudget { get; set; }

        /// <summary>Gets or sets the token that cancels the search. The default is <see cref="CancellationToken.None"/>.</summary>
        public CancellationToken CancellationToken { get; set; }

        /// <summary>
        /// Gets or sets whether large power-set frontiers may be expanded in parallel. Enabled by default.
        /// Searches with an <see cref="Enabled"/> callback expand sequentially. Discovery order is unchanged.
        /// </summary>
        public bool ParallelExpansion { get; set; } = true;
    }

    /// <summary>
    /// Goal tested by the opacity breadth-first search (Algorithm 1 of the TAC manuscript).
    /// </summary>
    public enum OpacityGoal
    {
        /// <summary>
        /// Γ_INC: the image of the secret initials is contained in the image of the non-secret initials.
        /// </summary>
        Inclusion = 0,

        /// <summary>
        /// Γ_SYN: the secret and non-secret images together are a singleton.
        /// The search is the pair search of Algorithm 1, so the node count matches that algorithm
        /// rather than the subset-only optimization.
        /// </summary>
        Synchronization = 1,

        /// <summary>
        /// Γ_PUB: the plant is initial-state opaque for the current images under the given observation map,
        /// which includes the inclusion certificate as a sufficient case.
        /// </summary>
        Public = 2
    }

    /// <summary>
    /// Thrown when a node budget stops a search before it can decide.
    /// </summary>
    public sealed class SynchronizationBudgetException : Exception
    {
        /// <summary>
        /// Initializes the exception.
        /// </summary>
        /// <param name="nodes">Nodes stored when the budget stopped the search.</param>
        /// <param name="budget">The budget that was exceeded.</param>
        public SynchronizationBudgetException(int nodes, int budget)
            : base("The reset search stored " + nodes + " nodes and exceeded the budget of " + budget + ".")
        {
            Nodes = nodes;
            Budget = budget;
        }

        /// <summary>Gets the number of nodes stored when the search stopped.</summary>
        public int Nodes { get; }

        /// <summary>Gets the budget that was exceeded.</summary>
        public int Budget { get; }
    }

    /// <summary>
    /// Result of a projected-language inclusion test.
    /// </summary>
    public sealed class InclusionResult
    {
        /// <summary>
        /// Initializes an inclusion result.
        /// </summary>
        /// <param name="included">Whether the projected language of the first automaton is contained in the second.</param>
        /// <param name="counterexample">A shortest offending observation, or an empty list when <paramref name="included"/> is true.</param>
        public InclusionResult(bool included, IReadOnlyList<AbstractEvent> counterexample)
        {
            Included = included;
            Counterexample = counterexample ?? Array.Empty<AbstractEvent>();
        }

        /// <summary>Gets a value indicating whether the inclusion holds.</summary>
        public bool Included { get; }

        /// <summary>Gets a shortest observation in the left language and outside the right language, if any.</summary>
        public IReadOnlyList<AbstractEvent> Counterexample { get; }
    }

    /// <summary>
    /// The automaton obtained by forcing a finite prefix, together with the map from each original
    /// initial state to the state where that prefix starts.
    /// </summary>
    public sealed class ClosedLoopResult
    {
        /// <summary>
        /// Initializes the forced-prefix automaton.
        /// </summary>
        /// <param name="automaton">The closed-loop automaton.</param>
        /// <param name="initialOf">Map from a plant state to the closed-loop state that starts the prefix from it.</param>
        public ClosedLoopResult(
            DeterministicFiniteAutomaton automaton,
            IReadOnlyDictionary<AbstractState, AbstractState> initialOf)
        {
            Automaton = automaton;
            InitialOf = initialOf;
        }

        /// <summary>Gets the closed-loop automaton.</summary>
        public DeterministicFiniteAutomaton Automaton { get; }

        /// <summary>Gets the closed-loop state that corresponds to starting the prefix from a plant state.</summary>
        public IReadOnlyDictionary<AbstractState, AbstractState> InitialOf { get; }
    }

    /// <summary>
    /// Result of merging a plant with a Černý automaton on a fresh pair of letters.
    /// </summary>
    public sealed class MergeResult
    {
        /// <summary>
        /// Initializes the merge result.
        /// </summary>
        /// <param name="automaton">The merged automaton. Its states are the states of the plant.</param>
        /// <param name="cernyIndex">Bijection from a plant state to the Černý state it is glued to. The nominal state maps to 1.</param>
        /// <param name="resetLetter">The Černý letter <c>a</c> (the letter that sends 0 to 1 and fixes every other state).</param>
        /// <param name="cycleLetter">The Černý letter <c>b</c> (the cyclic permutation).</param>
        public MergeResult(
            DeterministicFiniteAutomaton automaton,
            IReadOnlyDictionary<AbstractState, int> cernyIndex,
            AbstractEvent resetLetter,
            AbstractEvent cycleLetter)
        {
            Automaton = automaton;
            CernyIndex = cernyIndex;
            ResetLetter = resetLetter;
            CycleLetter = cycleLetter;
        }

        /// <summary>Gets the merged automaton.</summary>
        public DeterministicFiniteAutomaton Automaton { get; }

        /// <summary>Gets the bijection from plant states to Černý states used by the glueing.</summary>
        public IReadOnlyDictionary<AbstractState, int> CernyIndex { get; }

        /// <summary>Gets the Černý letter a.</summary>
        public AbstractEvent ResetLetter { get; }

        /// <summary>Gets the Černý letter b.</summary>
        public AbstractEvent CycleLetter { get; }
    }

    /// <summary>
    /// Cost used by <see cref="SynchronizationExtensions.SynchroPResetWord"/> and
    /// <see cref="SynchronizationExtensions.SynchroPLResetWord"/> when several pairs can be merged.
    /// </summary>
    /// <remarks>
    /// Both costs look one merging word ahead. In the name SynchroPL, L is the length reward added to the
    /// cost, not a lookahead depth.
    /// </remarks>
    public enum SynchroCost
    {
        /// <summary>
        /// Sum of the shortest pair-merge distances inside the image set. This is the cost of Roman,
        /// Applied Mathematics and Computation, 2009, as restated by Sarac et al., Expert Systems with
        /// Applications, 2021. It is the default.
        /// </summary>
        ImagePotential = 0,

        /// <summary>
        /// Sum, over the pairs currently active, of the change in merge distance caused by the candidate
        /// word. The pair being merged contributes 0. This is the cost in Roman, WASET, 2007.
        /// </summary>
        PairwiseDelta = 1
    }
}
