#nullable enable
using System.Collections.ObjectModel;

namespace UltraDES.Synchronization.Nfa
{
    /// <summary>Search limits, observation rules and recovery objectives for an indexed NFA.</summary>
    public sealed class NfaAdaptiveRecoveryOptions
    {
        /// <summary>Maximum number of uncached belief searches across all depth limits, including leaves.</summary>
        public int NodeBudget { get; set; } = 100_000;

        /// <summary>Maximum number of actions on any branch, excluding the initial observation.</summary>
        public int MaxDepth { get; set; } = 32;

        /// <summary>Require every state in the current belief to enable the chosen action.</summary>
        public bool Careful { get; set; } = true;

        /// <summary>Reject unsafe starts and outcomes, including unsafe states visited during closure.</summary>
        public bool AvoidUnsafe { get; set; } = true;

        /// <summary>Restrict actions to controllable events. If none exist, the controller has no action.</summary>
        public bool ControllableEventsOnly { get; set; } = true;

        /// <summary>Include all finite uncontrollable continuations after each action.</summary>
        public bool UseUncontrollableReach { get; set; } = true;

        /// <summary>Also close the start set before observation when uncontrollable reach is enabled.</summary>
        public bool InitialUncontrollableClosure { get; set; } = true;

        /// <summary>After closure, omit states with only uncontrollable exits from post-action observations.</summary>
        public bool ExcludeIntermediateStatesFromPost { get; set; } = true;

        /// <summary>Allow a free observation of the initial state before selecting any action.</summary>
        public bool ObserveInitialState { get; set; } = true;

        /// <summary>Starting states, defaulting to the initial states or, if none, all non-unsafe states.</summary>
        public BitSet? StartStates { get; set; }

        /// <summary>Required final region. Without a region, every leaf must be a singleton.</summary>
        public BitSet? TargetStates { get; set; }

        /// <summary>Require a singleton even when a target region is supplied.</summary>
        public bool RequireSingleton { get; set; }
    }

    /// <summary>An immutable decision, free initial observation or goal leaf in a recovery policy.</summary>
    public sealed class NfaRecoveryNode
    {
        internal NfaRecoveryNode(BitSet belief, NfaEventInfo? action, Dictionary<string, NfaRecoveryNode> branches)
        {
            Belief = belief;
            ActionEventIndex = action?.Index;
            ActionEventName = action?.Name;
            Branches = new ReadOnlyDictionary<string, NfaRecoveryNode>(branches);
            if (branches.Count != 0)
                Depth = branches.Values.Max(child => child.Depth) + (action == null ? 0 : 1);
        }

        /// <summary>Gets all possible current states at this node.</summary>
        public BitSet Belief { get; }

        /// <summary>Gets whether recovery ends here.</summary>
        public bool IsGoal => Branches.Count == 0;

        /// <summary>Gets the chosen event index, or null for a leaf or free initial observation.</summary>
        public int? ActionEventIndex { get; }

        /// <summary>Gets the chosen event name, or null if no action is taken.</summary>
        public string? ActionEventName { get; }

        /// <summary>Gets the decisions by exact state observation, using the empty string for null.</summary>
        public IReadOnlyDictionary<string, NfaRecoveryNode> Branches { get; }

        /// <summary>Gets the maximum number of further actions needed for recovery.</summary>
        public int Depth { get; }
    }

    /// <summary>The outcome of a bounded adaptive recovery search.</summary>
    public sealed class NfaAdaptiveRecoveryResult
    {
        internal NfaAdaptiveRecoveryResult(SearchStatus status, NfaRecoveryNode? root, int exploredNodes)
        {
            Status = status;
            Root = root;
            ExploredNodes = exploredNodes;
        }

        /// <summary>Gets whether a strategy was found, the depth bound was exhausted or the budget ran out.</summary>
        public SearchStatus Status { get; }

        /// <summary>Gets the policy root, or null if no strategy was returned.</summary>
        public NfaRecoveryNode? Root { get; }

        /// <summary>Gets the minimum worst-case action count, or zero without a strategy.</summary>
        public int MaxDepth => Root?.Depth ?? 0;

        /// <summary>Gets the number of uncached belief searches across all iterations.</summary>
        public int ExploredNodes { get; }

        /// <summary>Gets whether the search found a strategy.</summary>
        public bool Found => Status == SearchStatus.Found;
    }

    /// <summary>Minimum worst-case recovery using observations of the current NFA state.</summary>
    public static class NfaAdaptiveRecovery
    {
        /// <summary>Finds a policy that reaches the goal for every possible observation sequence.</summary>
        /// <param name="nfa">The indexed plant.</param>
        /// <param name="options">Search limits and semantics, or null for the defaults.</param>
        /// <param name="cancellationToken">Cancels synthesis by throwing an operation cancellation exception.</param>
        /// <returns>A minimum-depth policy, a bounded negative result or an inconclusive budget stop.</returns>
        /// <remarks>
        /// Iterative deepening tries actions existentially and their observation branches universally.
        /// A free initial observation appears as an actionless root only when it splits the belief.
        /// Uncontrollable reach models finite continuations; forced intermediates are not decision points.
        /// </remarks>
        public static NfaAdaptiveRecoveryResult SynthesizeRecoveryStrategy(this IndexedNfa nfa,
            NfaAdaptiveRecoveryOptions? options = null, CancellationToken cancellationToken = default)
        {
            options ??= new NfaAdaptiveRecoveryOptions();
            cancellationToken.ThrowIfCancellationRequested();
            var problem = new Problem(nfa, options, cancellationToken);
            var failedThrough = new Dictionary<BitSet, int>();
            var solved = new Dictionary<BitSet, NfaRecoveryNode>();
            var explored = 0;
            var limited = false;

            NfaRecoveryNode? Branch(BitSet belief, NfaEventInfo? action,
                ILookup<string, int> outcomes, int remaining)
            {
                var branches = new Dictionary<string, NfaRecoveryNode>(StringComparer.Ordinal);
                // Materialize full-width bit sets only for branches actually visited.
                foreach (var group in outcomes)
                {
                    var child = Solve(BitSet.FromIndices(nfa.StateCount, group), remaining);
                    if (child == null) return null;
                    branches.Add(group.Key, child);
                }
                return new NfaRecoveryNode(belief, action, branches);
            }

            NfaRecoveryNode? Solve(BitSet belief, int remaining)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (solved.TryGetValue(belief, out var policy) && policy.Depth <= remaining) return policy;
                // Failure at a larger horizon also rules out every smaller one.
                if (failedThrough.TryGetValue(belief, out var bound) && bound >= remaining) return null;
                if (explored >= options.NodeBudget)
                {
                    limited = true;
                    return null;
                }
                explored++;
                if (problem.IsGoal(belief))
                    return solved[belief] = new NfaRecoveryNode(belief, null, new Dictionary<string, NfaRecoveryNode>());

                if (remaining > 0)
                {
                    foreach (var action in problem.Actions)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var outcomes = problem.Outcomes(belief, action);
                        if (outcomes == null) continue;
                        var node = Branch(belief, nfa.Events[action], outcomes, remaining - 1);
                        if (limited) return null;
                        if (node != null) return solved[belief] = node;
                    }
                }
                failedThrough[belief] = remaining;
                return null;
            }

            if (problem.ValidStart)
            {
                for (var depth = 0; depth <= options.MaxDepth; depth++)
                {
                    var root = problem.InitialSplit == null
                        ? Solve(problem.Start, depth)
                        : Branch(problem.Start, null, problem.InitialSplit, depth);
                    if (limited) return new NfaAdaptiveRecoveryResult(SearchStatus.BudgetExceeded, null, explored);
                    if (root != null) return new NfaAdaptiveRecoveryResult(SearchStatus.Found, root, explored);
                }
            }
            return new NfaAdaptiveRecoveryResult(SearchStatus.NotFound, null, explored);
        }

        /// <summary>Replays a policy from the specified start, checking each action, outcome and goal.</summary>
        /// <param name="nfa">The indexed plant against which to check the policy.</param>
        /// <param name="root">The root returned by synthesis.</param>
        /// <param name="options">Recovery semantics and depth limit. The search budget is ignored.</param>
        /// <returns>True if the policy covers exactly the possible observations and all branches recover.</returns>
        public static bool VerifyStrategy(this IndexedNfa nfa, NfaRecoveryNode root,
            NfaAdaptiveRecoveryOptions? options = null)
        {
            if (root == null) throw new ArgumentNullException(nameof(root));
            options ??= new NfaAdaptiveRecoveryOptions();
            var problem = new Problem(nfa, options);
            var verified = new HashSet<NfaRecoveryNode>();

            bool Check(NfaRecoveryNode node, BitSet belief, ILookup<string, int>? initialSplit = null)
            {
                if (!belief.Equals(node.Belief)) return false;
                if (verified.Contains(node)) return true;
                var outcomes = initialSplit;
                if (initialSplit != null)
                {
                    if (node.ActionEventIndex != null) return false;
                }
                else if (node.IsGoal)
                    return problem.IsGoal(belief);
                else
                {
                    if (node.ActionEventIndex is not int action || !problem.Actions.Contains(action) ||
                        nfa.Events[action].Name != node.ActionEventName) return false;
                    outcomes = problem.Outcomes(belief, action);
                }

                if (outcomes == null || outcomes.Count != node.Branches.Count) return false;
                foreach (var group in outcomes)
                    if (!node.Branches.TryGetValue(group.Key, out var child) ||
                        !Check(child, BitSet.FromIndices(nfa.StateCount, group))) return false;
                verified.Add(node);
                return true;
            }

            return problem.ValidStart && root.Depth <= options.MaxDepth &&
                Check(root, problem.Start, problem.InitialSplit);
        }

        private sealed class Problem
        {
            private readonly IndexedNfa _nfa;
            private readonly NfaAdaptiveRecoveryOptions _options;
            private readonly bool _close;
            private readonly bool[]? _intermediate;
            private readonly bool[]? _canTrapIntermediate;
            internal readonly int[] Actions;
            internal readonly BitSet Start;
            internal readonly bool ValidStart;
            internal readonly ILookup<string, int>? InitialSplit;

            internal Problem(IndexedNfa nfa, NfaAdaptiveRecoveryOptions options, CancellationToken token = default)
            {
                _nfa = nfa ?? throw new ArgumentNullException(nameof(nfa));
                _options = options;
                if (options.MaxDepth < 0) throw new ArgumentOutOfRangeException(nameof(options.MaxDepth));
                if (options.NodeBudget < 0) throw new ArgumentOutOfRangeException(nameof(options.NodeBudget));
                if (options.StartStates != null && options.StartStates.Capacity != nfa.StateCount)
                    throw new ArgumentException("Start set capacity must equal the state count.", nameof(options.StartStates));
                if (options.TargetStates != null && options.TargetStates.Capacity != nfa.StateCount)
                    throw new ArgumentException("Target set capacity must equal the state count.", nameof(options.TargetStates));

                var commands = nfa.ControllableEvents;
                _close = options.UseUncontrollableReach && commands.Length < nfa.EventCount;
                // ControllableEventsOnly never falls back to uncontrollable events.
                Actions = options.ControllableEventsOnly
                    ? commands : Enumerable.Range(0, nfa.EventCount).ToArray();
                Start = options.StartStates ?? (nfa.InitialStates.Count > 0 ? nfa.InitialStates :
                    BitSet.FromIndices(nfa.StateCount, nfa.States.Where(s => !s.IsUnsafe).Select(s => s.Index)));
                if (_close && options.InitialUncontrollableClosure)
                    Start = nfa.UncontrollableReach(Start);
                var initial = Start.ToList();
                ValidStart = initial.Count > 0 && IsSafe(initial);
                if (ValidStart && options.ObserveInitialState)
                {
                    var observations = Partition(initial);
                    if (observations.Count > 1) InitialSplit = observations;
                }

                if (_close && options.ExcludeIntermediateStatesFromPost)
                {
                    // Only sources with at least one exit are candidates; deadlocks stay observable.
                    var hasCommand = new bool[nfa.StateCount];
                    _intermediate = new bool[nfa.StateCount];
                    var uEdges = new List<int>[nfa.StateCount];
                    for (var i = 0; i < nfa.StateCount; i++) uEdges[i] = new List<int>();
                    foreach (var (source, ev, target) in nfa.Transitions())
                    {
                        token.ThrowIfCancellationRequested();
                        if (nfa.Events[ev].IsControllable) hasCommand[source] = true;
                        else uEdges[source].Add(target);
                        _intermediate[source] = !hasCommand[source];
                    }

                    // Detect intermediate states that can remain trapped in intermediate states forever
                    // (uncontrollable cycles confined to intermediate states, or unable to exit to a stable state).
                    _canTrapIntermediate = new bool[nfa.StateCount];
                    var stateColor = new byte[nfa.StateCount]; // 0=unvisited, 1=visiting, 2=safe
                    bool CanStayInIntermediate(int s)
                    {
                        if (!_intermediate[s]) return false;
                        if (_canTrapIntermediate[s]) return true;
                        if (stateColor[s] == 2) return false;
                        if (stateColor[s] == 1) return true; // cycle confined to intermediate states
                        stateColor[s] = 1;
                        if (uEdges[s].Count == 0)
                        {
                            _canTrapIntermediate[s] = true;
                            return true;
                        }
                        foreach (var nxt in uEdges[s])
                        {
                            if (CanStayInIntermediate(nxt))
                            {
                                _canTrapIntermediate[s] = true;
                                stateColor[s] = 0;
                                return true;
                            }
                        }
                        stateColor[s] = 2;
                        return false;
                    }
                    for (var i = 0; i < nfa.StateCount; i++)
                        if (_intermediate[i]) CanStayInIntermediate(i);
                }
            }

            internal bool IsGoal(BitSet belief) => _options.TargetStates == null
                ? belief.Count == 1
                : (!_options.RequireSingleton || belief.Count == 1) && belief.IsSubsetOf(_options.TargetStates);

            private bool IsSafe(List<int> states) => !_options.AvoidUnsafe || _nfa.UnsafeStates.Count == 0 ||
                !states.Exists(_nfa.UnsafeStates.Contains);

            internal ILookup<string, int>? Outcomes(BitSet belief, int action)
            {
                if (_options.Careful && !_nfa.IsDefinedOnAll(belief, action)) return null;
                var post = _nfa.Image(belief, action);
                if (_close) post = _nfa.UncontrollableReach(post);
                var states = post.ToList();
                // Safety applies even to states through which nature must immediately pass.
                if (!IsSafe(states)) return null;
                if (_intermediate != null)
                {
                    if (_canTrapIntermediate != null && states.Exists(s => _canTrapIntermediate[s])) return null;
                    states.RemoveAll(s => _intermediate[s]);
                }
                return states.Count == 0 ? null : Partition(states);
            }

            private ILookup<string, int> Partition(List<int> states) =>
                states.ToLookup(s => _nfa.States[s].Observation ?? string.Empty, StringComparer.Ordinal);
        }
    }
}
