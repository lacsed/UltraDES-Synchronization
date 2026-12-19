using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// Preset homing and distinguishing words for a Moore or Mealy output on an UltraDES automaton.
    /// UltraDES events have no output of their own, so the caller supplies the output map. Marking can be used as
    /// a two-symbol Moore map by passing <c>state =&gt; state.IsMarked ? "1" : "0"</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A Moore word's output is λ(q0) λ(q1) ... λ(q_|w|), including the output of the state before any letter.
    /// A Mealy word's output is λ(q0, a1) ... λ(q_|w|-1, a_|w|), one symbol per letter.
    /// A word is distinguishing when every pair of states produces a different output. It is homing when the output
    /// determines the state the automaton is in after the word (two states that produced the same output must have
    /// merged). The word has to be defined at every state.
    /// </para>
    /// <para>
    /// An observation mask on events does not give these experiments: a fixed input word has the same projection
    /// from every state. The mask is the right tool for opacity, which is implemented in
    /// <see cref="OpacityExtensions"/>.
    /// </para>
    /// <para>
    /// Complexity: breadth-first search over output-consistent partitions. There are at most n^n nodes. The default
    /// budget is 100000 nodes. References: E. F. Moore, "Gedanken-experiments on sequential machines", Automata
    /// Studies, Princeton, 1956; A. Gill, "State-identification experiments in finite automata", Information and
    /// Control 4(2–3):132–154, 1961.
    /// </para>
    /// </remarks>
    public static class ObservationExperiments
    {
        /// <summary>Default number of partitions stored before <see cref="SynchronizationBudgetException"/>.</summary>
        public const int DefaultNodeBudget = 100000;

        /// <summary>
        /// Shortest Moore distinguishing word.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="output">Moore output of a state. Must not be null.</param>
        /// <param name="nodeBudget">Partition budget. Null uses <see cref="DefaultNodeBudget"/>.</param>
        /// <param name="cancellationToken">Cancels the partition search.</param>
        /// <remarks>Moore (1956) and Gill (1961), as cited above. BFS visits at most n^n partitions.</remarks>
        /// <returns>The word, an empty list when the initial outputs already separate every state, or null when none exists.</returns>
        public static IReadOnlyList<AbstractEvent> ShortestMooreDistinguishingWord(
            this DeterministicFiniteAutomaton automaton,
            Func<AbstractState, string> output,
            int? nodeBudget = null,
            CancellationToken cancellationToken = default)
        {
            if (output == null) throw new ArgumentNullException(nameof(output));
            return Search(automaton, nodeBudget, Mode.MooreDistinguish, output, null, cancellationToken);
        }

        /// <summary>
        /// Shortest Moore homing word.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="output">Moore output of a state. Must not be null.</param>
        /// <param name="nodeBudget">Partition budget. Null uses <see cref="DefaultNodeBudget"/>.</param>
        /// <param name="cancellationToken">Cancels the partition search.</param>
        /// <remarks>Moore (1956) and Gill (1961), as cited above. BFS visits at most n^n partitions.</remarks>
        /// <returns>The word, or null when none exists within the budget.</returns>
        public static IReadOnlyList<AbstractEvent> ShortestMooreHomingWord(
            this DeterministicFiniteAutomaton automaton,
            Func<AbstractState, string> output,
            int? nodeBudget = null,
            CancellationToken cancellationToken = default)
        {
            if (output == null) throw new ArgumentNullException(nameof(output));
            return Search(automaton, nodeBudget, Mode.MooreHome, output, null, cancellationToken);
        }

        /// <summary>
        /// Shortest Mealy distinguishing word. The initial uncertainty is the whole state set, because no output
        /// has been seen yet.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="output">Output of a transition (state, event). Must not be null.</param>
        /// <param name="nodeBudget">Partition budget. Null uses <see cref="DefaultNodeBudget"/>.</param>
        /// <param name="cancellationToken">Cancels the partition search.</param>
        /// <remarks>Moore (1956) and Gill (1961), as cited above. BFS visits at most n^n partitions.</remarks>
        /// <returns>The word, or null when none exists.</returns>
        public static IReadOnlyList<AbstractEvent> ShortestMealyDistinguishingWord(
            this DeterministicFiniteAutomaton automaton,
            Func<AbstractState, AbstractEvent, string> output,
            int? nodeBudget = null,
            CancellationToken cancellationToken = default)
        {
            if (output == null) throw new ArgumentNullException(nameof(output));
            return Search(automaton, nodeBudget, Mode.MealyDistinguish, null, output, cancellationToken);
        }

        /// <summary>
        /// Shortest Mealy homing word.
        /// </summary>
        /// <param name="automaton">The automaton.</param>
        /// <param name="output">Output of a transition (state, event). Must not be null.</param>
        /// <param name="nodeBudget">Partition budget. Null uses <see cref="DefaultNodeBudget"/>.</param>
        /// <param name="cancellationToken">Cancels the partition search.</param>
        /// <remarks>Moore (1956) and Gill (1961), as cited above. BFS visits at most n^n partitions.</remarks>
        /// <returns>The word, or null when none exists.</returns>
        public static IReadOnlyList<AbstractEvent> ShortestMealyHomingWord(
            this DeterministicFiniteAutomaton automaton,
            Func<AbstractState, AbstractEvent, string> output,
            int? nodeBudget = null,
            CancellationToken cancellationToken = default)
        {
            if (output == null) throw new ArgumentNullException(nameof(output));
            return Search(automaton, nodeBudget, Mode.MealyHome, null, output, cancellationToken);
        }

        private enum Mode
        {
            MooreDistinguish,
            MooreHome,
            MealyDistinguish,
            MealyHome
        }

        private static IReadOnlyList<AbstractEvent> Search(
            DeterministicFiniteAutomaton automaton,
            int? nodeBudget,
            Mode mode,
            Func<AbstractState, string> moore,
            Func<AbstractState, AbstractEvent, string> mealy,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var indexed = IndexedAutomaton.Create(automaton);
            var budget = nodeBudget ?? DefaultNodeBudget;
            var mooreMode = mode == Mode.MooreDistinguish || mode == Mode.MooreHome;
            var distinguishing = mode == Mode.MooreDistinguish || mode == Mode.MealyDistinguish;
            var alphabet = new List<int>();
            for (var i = 0; i < indexed.EventCount; i++)
            {
                if (!indexed.Events[i].Equals(AutomatonFactory.RetentionEvent))
                    alphabet.Add(i);
            }

            var initial = mooreMode ? MooreBlocks(indexed, moore, cancellationToken) : OneBlock(indexed.StateCount);
            cancellationToken.ThrowIfCancellationRequested();
            var key = Key(initial);
            if (Done(initial, distinguishing))
                return Array.Empty<AbstractEvent>();

            var blocks = new Dictionary<string, List<List<Member>>> { [key] = initial };
            var parent = new Dictionary<string, Link> { [key] = Link.Root };
            var queue = new Queue<string>();
            queue.Enqueue(key);

            while (queue.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var currentKey = queue.Dequeue();
                var current = blocks[currentKey];
                foreach (var ev in alphabet)
                {
                    if (!TryStep(indexed, current, ev, mooreMode, moore, mealy, cancellationToken, out var next)) continue;
                    var nextKey = Key(next);
                    if (parent.ContainsKey(nextKey)) continue;
                    if (parent.Count >= budget)
                        throw new SynchronizationBudgetException(parent.Count, budget);
                    parent[nextKey] = new Link(currentKey, indexed.Events[ev]);
                    blocks[nextKey] = next;
                    if (Done(next, distinguishing))
                        return Word(parent, nextKey);
                    queue.Enqueue(nextKey);
                }
            }

            return null;
        }

        private static bool TryStep(
            IndexedAutomaton indexed,
            List<List<Member>> blocks,
            int ev,
            bool mooreMode,
            Func<AbstractState, string> moore,
            Func<AbstractState, AbstractEvent, string> mealy,
            CancellationToken cancellationToken,
            out List<List<Member>> next)
        {
            next = new List<List<Member>>();
            foreach (var block in blocks)
            {
                var split = new Dictionary<string, List<Member>>();
                foreach (var member in block)
                {
                    if (!indexed.IsDefined(member.Current, ev, null)) return false;
                    var destination = indexed.Delta(member.Current, ev);
                    var symbol = mooreMode
                        ? moore(indexed.States[destination])
                        : mealy(indexed.States[member.Current], indexed.Events[ev]);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (symbol == null) symbol = string.Empty;
                    if (!split.TryGetValue(symbol, out var list))
                    {
                        list = new List<Member>();
                        split[symbol] = list;
                    }

                    list.Add(new Member(member.Start, destination));
                }

                foreach (var part in split.Values)
                    next.Add(part);
            }

            return true;
        }

        private static List<List<Member>> MooreBlocks(IndexedAutomaton indexed, Func<AbstractState, string> output, CancellationToken cancellationToken)
        {
            var split = new Dictionary<string, List<Member>>();
            for (var i = 0; i < indexed.StateCount; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var symbol = output(indexed.States[i]) ?? string.Empty;
                if (!split.TryGetValue(symbol, out var list))
                {
                    list = new List<Member>();
                    split[symbol] = list;
                }

                list.Add(new Member(i, i));
            }

            return new List<List<Member>>(split.Values);
        }

        private static List<List<Member>> OneBlock(int states)
        {
            var block = new List<Member>(states);
            for (var i = 0; i < states; i++)
                block.Add(new Member(i, i));
            return new List<List<Member>> { block };
        }

        private static bool Done(List<List<Member>> blocks, bool distinguishing)
        {
            foreach (var block in blocks)
            {
                if (distinguishing)
                {
                    if (block.Count != 1) return false;
                }
                else
                {
                    var current = block[0].Current;
                    for (var i = 1; i < block.Count; i++)
                    {
                        if (block[i].Current != current) return false;
                    }
                }
            }

            return true;
        }

        private static string Key(List<List<Member>> blocks)
        {
            foreach (var block in blocks)
                block.Sort((a, b) => a.Start.CompareTo(b.Start));
            blocks.Sort((a, b) => a[0].Start.CompareTo(b[0].Start));
            var text = new System.Text.StringBuilder();
            foreach (var block in blocks)
            {
                for (var i = 0; i < block.Count; i++)
                {
                    if (i > 0) text.Append(',');
                    text.Append(block[i].Start).Append(':').Append(block[i].Current);
                }

                text.Append('|');
            }

            return text.ToString();
        }

        private static IReadOnlyList<AbstractEvent> Word(Dictionary<string, Link> parent, string goal)
        {
            var word = new List<AbstractEvent>();
            var current = goal;
            while (true)
            {
                var link = parent[current];
                if (link.Previous == null) break;
                word.Add(link.Event);
                current = link.Previous;
            }

            word.Reverse();
            return word;
        }

        private readonly struct Member
        {
            public Member(int start, int current)
            {
                Start = start;
                Current = current;
            }

            public int Start { get; }

            public int Current { get; }
        }

        private sealed class Link
        {
            public static readonly Link Root = new Link(null, null);

            public Link(string previous, AbstractEvent ev)
            {
                Previous = previous;
                Event = ev;
            }

            public string Previous { get; }

            public AbstractEvent Event { get; }
        }
    }
}
