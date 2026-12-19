using System.Collections.ObjectModel;
using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>An immutable observation decision or identification leaf in an adaptive experiment.</summary>
    public sealed class AdaptiveExperimentNode
    {
        internal AdaptiveExperimentNode(AbstractEvent input, Dictionary<string, AdaptiveExperimentNode> branches,
            List<AbstractState> remaining, AbstractState identified)
        {
            InputEvent = input;
            Branches = new ReadOnlyDictionary<string, AdaptiveExperimentNode>(branches);
            RemainingStates = remaining.AsReadOnly();
            IdentifiedState = identified;
            if (branches.Count > 0)
                Height = branches.Values.Max(child => child.Height) + (input == null ? 0 : 1);
        }

        /// <summary>Gets whether the experiment ends here.</summary>
        public bool IsLeaf => Branches.Count == 0;

        /// <summary>Gets the next input, null for a leaf or the initial Moore observation.</summary>
        public AbstractEvent InputEvent { get; }

        /// <summary>Gets the children indexed by observed output. A null output is the empty string.</summary>
        public IReadOnlyDictionary<string, AdaptiveExperimentNode> Branches { get; }

        /// <summary>Gets all possible current states before taking this decision.</summary>
        public IReadOnlyList<AbstractState> RemainingStates { get; }

        /// <summary>Gets the initial (distinguishing) or final (homing) state at a leaf, otherwise null.</summary>
        public AbstractState IdentifiedState { get; }

        /// <summary>Gets the maximum number of further inputs, excluding the initial Moore observation.</summary>
        public int Height { get; }

        /// <summary>Follows this tree using Moore outputs.</summary>
        /// <param name="automaton">The machine to simulate.</param>
        /// <param name="initialState">The state at this node.</param>
        /// <param name="outputMap">The output of each state.</param>
        /// <returns>The reached leaf, or null for an undefined step or missing branch.</returns>
        /// <remarks>Moore (1956), sequential experiments. O(n(k+1) + h) expected time including indexing
        /// n states and k letters, for height h and constant-time outputs.</remarks>
        public AdaptiveExperimentNode Evaluate(DeterministicFiniteAutomaton automaton, AbstractState initialState,
            Func<AbstractState, string> outputMap)
        {
            if (outputMap == null) throw new ArgumentNullException(nameof(outputMap));
            var indexed = IndexedAutomaton.Create(automaton);
            return Trace(indexed, indexed.IndexOf(initialState), outputMap, null, out _);
        }

        /// <summary>Follows this tree using Mealy outputs.</summary>
        /// <param name="automaton">The machine to simulate.</param>
        /// <param name="initialState">The state at this node.</param>
        /// <param name="outputMap">The output of a source state and input.</param>
        /// <returns>The reached leaf, or null for an undefined step or missing branch.</returns>
        /// <remarks>Lee and Yannakakis (1994), adaptive experiments. O(n(k+1) + h) expected time including
        /// indexing n states and k letters, for height h and constant-time outputs.</remarks>
        public AdaptiveExperimentNode Evaluate(DeterministicFiniteAutomaton automaton, AbstractState initialState,
            Func<AbstractState, AbstractEvent, string> outputMap)
        {
            if (outputMap == null) throw new ArgumentNullException(nameof(outputMap));
            var indexed = IndexedAutomaton.Create(automaton);
            return Trace(indexed, indexed.IndexOf(initialState), null, outputMap, out _);
        }

        internal AdaptiveExperimentNode Trace(IndexedAutomaton indexed, int start, Func<AbstractState, string> moore,
            Func<AbstractState, AbstractEvent, string> mealy, out int current)
        {
            var node = this;
            current = start;
            while (!node.IsLeaf)
            {
                var source = current;
                if (node.InputEvent != null)
                {
                    var e = indexed.EventIndex(node.InputEvent);
                    if (e < 0) return null;
                    current = indexed.Delta(source, e);
                    if (current < 0) return null;
                }
                else if (moore == null) return null;

                var label = moore != null ? moore(indexed.States[current]) : mealy(indexed.States[source], node.InputEvent);
                if (!node.Branches.TryGetValue(label ?? string.Empty, out node)) return null;
            }

            return node;
        }
    }

    /// <summary>Outcome and verification of an adaptive identification experiment.</summary>
    public sealed class AdaptiveExperimentResult
    {
        private readonly bool _distinguishing;
        private readonly bool _moore;

        internal AdaptiveExperimentResult(SearchStatus status, bool distinguishing, bool moore, int visited,
            AdaptiveExperimentNode root = null, int count = 0)
        {
            Status = status;
            _distinguishing = distinguishing;
            _moore = moore;
            VisitedNodes = visited;
            Root = root;
            NodeCount = count;
        }

        /// <summary>Gets whether a decision tree was found.</summary>
        public bool Found => Status == SearchStatus.Found;

        /// <summary>Gets the tree root, or null if no tree was returned.</summary>
        public AdaptiveExperimentNode Root { get; }

        /// <summary>Gets the worst-case number of inputs, or zero without a tree.</summary>
        public int Height => Root?.Height ?? 0;

        /// <summary>Gets the number of nodes in the returned tree, including leaves.</summary>
        public int NodeCount { get; }

        /// <summary>Gets the outcome, distinguishing budget exhaustion from impossibility.</summary>
        public SearchStatus Status { get; }

        /// <summary>Gets the number of distinct current-state sets stored during search.</summary>
        public int VisitedNodes { get; }

        /// <summary>Checks the identification at the reached leaf from every possible Moore start.</summary>
        /// <param name="automaton">The machine to simulate.</param>
        /// <param name="outputMap">The output of each state.</param>
        /// <returns>True if the tree exists and correctly identifies every requested state.</returns>
        /// <remarks>Moore (1956), sequential experiments. Expected O(n(k+h+1)) time for n states,
        /// k letters, height h and constant-time outputs.</remarks>
        public bool Verify(DeterministicFiniteAutomaton automaton, Func<AbstractState, string> outputMap)
        {
            if (outputMap == null) throw new ArgumentNullException(nameof(outputMap));
            return _moore && Check(automaton, outputMap, null);
        }

        /// <summary>Checks the identification at the reached leaf from every possible Mealy start.</summary>
        /// <param name="automaton">The machine to simulate.</param>
        /// <param name="outputMap">The output of a source state and input.</param>
        /// <returns>True if the tree exists and correctly identifies every requested state.</returns>
        /// <remarks>Lee and Yannakakis (1994), adaptive experiments. Expected O(n(k+h+1)) time for n states,
        /// k letters, height h and constant-time outputs.</remarks>
        public bool Verify(DeterministicFiniteAutomaton automaton, Func<AbstractState, AbstractEvent, string> outputMap)
        {
            if (outputMap == null) throw new ArgumentNullException(nameof(outputMap));
            return !_moore && Check(automaton, null, outputMap);
        }

        private bool Check(DeterministicFiniteAutomaton automaton, Func<AbstractState, string> moore,
            Func<AbstractState, AbstractEvent, string> mealy)
        {
            if (!Found) return false;
            var indexed = IndexedAutomaton.Create(automaton);
            for (var start = 0; start < indexed.StateCount; start++)
            {
                var leaf = Root.Trace(indexed, start, moore, mealy, out var current);
                if (leaf == null || !leaf.IdentifiedState.Equals(indexed.States[_distinguishing ? start : current]))
                    return false;
            }

            return indexed.StateCount > 0;
        }
    }

    /// <summary>Adaptive homing and distinguishing experiments for Moore and Mealy machines.</summary>
    /// <remarks>
    /// A decision is usable only when its input is defined throughout the current set and every
    /// possible output leads to a solved set. Distinguishing also forbids merging two starts under
    /// the same observation. Thus solvability depends only on the current set; the original state
    /// names can be recovered when unfolding the policy. The search returns a valid tree, not
    /// necessarily one of minimum height. Output maps should be deterministic; null means empty.
    /// References: E. F. Moore, "Gedanken-experiments on sequential machines" (1956); D. Lee and
    /// M. Yannakakis, "Testing finite-state machines: State identification and verification" (1994).
    /// </remarks>
    public static class AdaptiveExperiments
    {
        /// <summary>Finds a tree identifying the final state, observing the initial Moore output for free.</summary>
        /// <param name="automaton">The possibly partial machine.</param>
        /// <param name="outputMap">The output of each state.</param>
        /// <param name="nodeBudget">Maximum number of distinct current-state sets to store.</param>
        /// <param name="cancellationToken">Token used to interrupt search.</param>
        /// <returns>A homing tree or the reason no tree was returned.</returns>
        /// <remarks>Moore (1956); subset search as in <see cref="AdaptiveExperiments"/>. Expected O(B(k+1)n²)
        /// time and space for B ≤ 2ⁿ stored sets, k inputs, n states and constant-time outputs.</remarks>
        public static AdaptiveExperimentResult AdaptiveHomingTree(this DeterministicFiniteAutomaton automaton,
            Func<AbstractState, string> outputMap, int nodeBudget = 100_000, CancellationToken cancellationToken = default)
        {
            if (outputMap == null) throw new ArgumentNullException(nameof(outputMap));
            return new Search(automaton, outputMap, null, false, nodeBudget, cancellationToken).Run();
        }

        /// <summary>Finds a tree identifying the final state from Mealy transition outputs.</summary>
        /// <param name="automaton">The possibly partial machine.</param>
        /// <param name="outputMap">The output of a source state and input.</param>
        /// <param name="nodeBudget">Maximum number of distinct current-state sets to store.</param>
        /// <param name="cancellationToken">Token used to interrupt search.</param>
        /// <returns>A homing tree or the reason no tree was returned.</returns>
        /// <remarks>Moore (1956), adapted to Mealy outputs. Expected O(B(k+1)n²) time and space for
        /// B ≤ 2ⁿ stored sets, k inputs, n states and constant-time outputs.</remarks>
        public static AdaptiveExperimentResult AdaptiveHomingTree(this DeterministicFiniteAutomaton automaton,
            Func<AbstractState, AbstractEvent, string> outputMap, int nodeBudget = 100_000,
            CancellationToken cancellationToken = default)
        {
            if (outputMap == null) throw new ArgumentNullException(nameof(outputMap));
            return new Search(automaton, null, outputMap, false, nodeBudget, cancellationToken).Run();
        }

        /// <summary>Finds a tree identifying the initial state, observing the initial Moore output for free.</summary>
        /// <param name="automaton">The possibly partial machine.</param>
        /// <param name="outputMap">The output of each state.</param>
        /// <param name="nodeBudget">Maximum number of distinct current-state sets to store.</param>
        /// <param name="cancellationToken">Token used to interrupt search.</param>
        /// <returns>A distinguishing tree or the reason no tree was returned.</returns>
        /// <remarks>Moore (1956); Lee and Yannakakis (1994). Expected O(B(k+1)n²) time and space for
        /// B ≤ 2ⁿ stored sets, k inputs, n states and constant-time outputs.</remarks>
        public static AdaptiveExperimentResult AdaptiveDistinguishingTree(this DeterministicFiniteAutomaton automaton,
            Func<AbstractState, string> outputMap, int nodeBudget = 100_000, CancellationToken cancellationToken = default)
        {
            if (outputMap == null) throw new ArgumentNullException(nameof(outputMap));
            return new Search(automaton, outputMap, null, true, nodeBudget, cancellationToken).Run();
        }

        /// <summary>Finds a tree identifying the initial state from Mealy transition outputs.</summary>
        /// <param name="automaton">The possibly partial machine.</param>
        /// <param name="outputMap">The output of a source state and input.</param>
        /// <param name="nodeBudget">Maximum number of distinct current-state sets to store.</param>
        /// <param name="cancellationToken">Token used to interrupt search.</param>
        /// <returns>A distinguishing tree or the reason no tree was returned.</returns>
        /// <remarks>Lee and Yannakakis (1994), adaptive identification. Expected O(B(k+1)n²) time and space for
        /// B ≤ 2ⁿ stored sets, k inputs, n states and constant-time outputs.</remarks>
        public static AdaptiveExperimentResult AdaptiveDistinguishingTree(this DeterministicFiniteAutomaton automaton,
            Func<AbstractState, AbstractEvent, string> outputMap, int nodeBudget = 100_000,
            CancellationToken cancellationToken = default)
        {
            if (outputMap == null) throw new ArgumentNullException(nameof(outputMap));
            return new Search(automaton, null, outputMap, true, nodeBudget, cancellationToken).Run();
        }

        private sealed class Position(BitSet states)
        {
            internal readonly BitSet States = states;
            internal readonly List<Decision> Waiting = new List<Decision>();
            internal Decision Choice;
            internal bool Solved => States.Count == 1 || Choice != null;
        }

        private sealed class Decision(Position parent, int input)
        {
            internal readonly Position Parent = parent;
            internal readonly int Input = input;
            internal readonly Dictionary<string, Position> Branches = new Dictionary<string, Position>();
            internal int Pending;
        }

        private sealed class Search
        {
            private readonly IndexedAutomaton _indexed;
            private readonly Func<AbstractState, string> _moore;
            private readonly Func<AbstractState, AbstractEvent, string> _mealy;
            private readonly bool _distinguishing;
            private readonly int _budget;
            private readonly CancellationToken _token;
            private readonly Dictionary<BitSet, Position> _seen = new Dictionary<BitSet, Position>();
            private readonly Queue<Position> _frontier = new Queue<Position>();
            private bool _limited;

            internal Search(DeterministicFiniteAutomaton automaton, Func<AbstractState, string> moore,
                Func<AbstractState, AbstractEvent, string> mealy, bool distinguishing, int nodeBudget,
                CancellationToken token)
            {
                if (nodeBudget < 0) throw new ArgumentOutOfRangeException(nameof(nodeBudget));
                token.ThrowIfCancellationRequested();
                _indexed = IndexedAutomaton.Create(automaton);
                _moore = moore;
                _mealy = mealy;
                _distinguishing = distinguishing;
                _budget = nodeBudget;
                _token = token;
            }

            internal AdaptiveExperimentResult Run()
            {
                var all = _indexed.AllStates();
                // The free initial observation is not an input available later in the tree.
                var observe = _moore != null && all.Count > 1;
                var root = observe ? new Position(all) : Visit(all);
                if (observe) TryDecision(root, -1);
                while (root != null && !root.Solved && _frontier.Count > 0)
                {
                    var current = _frontier.Dequeue();
                    for (var e = 0; !current.Solved && e < _indexed.EventCount; e++)
                    {
                        if (!_indexed.Events[e].Equals(AutomatonFactory.RetentionEvent)) TryDecision(current, e);
                    }
                }

                if (root != null && root.Solved) return Unfold(root);
                var status = _limited ? SearchStatus.BudgetExceeded : SearchStatus.NotFound;
                return new AdaptiveExperimentResult(status, _distinguishing, _moore != null, _seen.Count);
            }

            private Position Visit(BitSet states)
            {
                if (_seen.TryGetValue(states, out var known)) return known;
                if (_seen.Count >= _budget)
                {
                    _limited = true;
                    return null;
                }

                var position = new Position(states);
                _seen.Add(states, position);
                if (states.Count > 1) _frontier.Enqueue(position);
                return position;
            }

            private string Output(int source, int e, int next)
            {
                var label = _moore != null ? _moore(_indexed.States[next]) : _mealy(_indexed.States[source], _indexed.Events[e]);
                return label ?? string.Empty;
            }

            private void TryDecision(Position position, int e)
            {
                _token.ThrowIfCancellationRequested();
                var split = new Dictionary<string, HashSet<int>>();
                foreach (var q in position.States.ToList())
                {
                    var next = e < 0 ? q : _indexed.Delta(q, e);
                    if (next < 0) return;
                    var label = Output(q, e, next);
                    if (!split.TryGetValue(label, out var group)) split[label] = group = new HashSet<int>();
                    if (!group.Add(next) && _distinguishing) return;
                }

                var decision = new Decision(position, e);
                foreach (var branch in split)
                {
                    var child = Visit(BitSet.FromIndices(_indexed.StateCount, branch.Value));
                    if (child == null) return;
                    decision.Branches.Add(branch.Key, child);
                }

                foreach (var child in decision.Branches.Values)
                {
                    if (child.Solved) continue;
                    decision.Pending++;
                    child.Waiting.Add(decision);
                }

                if (decision.Pending == 0) Propagate(decision);
            }

            // Least fixed point: a cycle cannot justify itself. A winning input is
            // recorded only after every child has an independently finite solution.
            private void Propagate(Decision decision)
            {
                var ready = new Queue<Decision>();
                ready.Enqueue(decision);
                while (ready.Count > 0)
                {
                    _token.ThrowIfCancellationRequested();
                    var win = ready.Dequeue();
                    if (win.Parent.Solved) continue;
                    win.Parent.Choice = win;
                    foreach (var waiting in win.Parent.Waiting)
                        if (--waiting.Pending == 0) ready.Enqueue(waiting);
                }
            }

            private sealed class Draft(Position position)
            {
                internal readonly Position Position = position;
                internal readonly Dictionary<string, Draft> Children = new Dictionary<string, Draft>();
                internal AbstractState Identified;
                internal AdaptiveExperimentNode Node;
            }

            // Histories can reuse a winning policy but identify different starts.
            // Replay them separately, then freeze the tree bottom-up without recursion.
            private AdaptiveExperimentResult Unfold(Position root)
            {
                var nodes = new List<Draft> { new Draft(root) };
                for (var start = 0; start < _indexed.StateCount; start++)
                {
                    var draft = nodes[0];
                    var q = start;
                    while (draft.Position.Choice != null)
                    {
                        _token.ThrowIfCancellationRequested();
                        var decision = draft.Position.Choice;
                        var e = decision.Input;
                        var next = e < 0 ? q : _indexed.Delta(q, e);
                        var label = Output(q, e, next);
                        if (!draft.Children.TryGetValue(label, out var child))
                        {
                            child = new Draft(decision.Branches[label]);
                            draft.Children.Add(label, child);
                            nodes.Add(child);
                        }

                        q = next;
                        draft = child;
                    }

                    draft.Identified = _indexed.States[_distinguishing ? start : q];
                }

                for (var i = nodes.Count - 1; i >= 0; i--)
                {
                    _token.ThrowIfCancellationRequested();
                    var draft = nodes[i];
                    var e = draft.Position.Choice?.Input ?? -1;
                    var branches = draft.Children.ToDictionary(pair => pair.Key, pair => pair.Value.Node);
                    draft.Node = new AdaptiveExperimentNode(e < 0 ? null : _indexed.Events[e], branches,
                        _indexed.Materialize(draft.Position.States), draft.Identified);
                }

                return new AdaptiveExperimentResult(SearchStatus.Found, _distinguishing, _moore != null,
                    _seen.Count, nodes[0].Node, nodes.Count);
            }
        }
    }
}
