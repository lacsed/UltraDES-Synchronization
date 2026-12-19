using Node = UltraDES.Synchronization.ClosedSubsetSearch.Node;

namespace UltraDES.Synchronization
{
    /// <summary>An opacity decision and, on failure, an observation split at the disclosed state.</summary>
    public sealed class StateOpacityReport
    {
        internal StateOpacityReport(IndexedAutomaton plant, Node prefix = null, Node suffix = null)
        {
            IsOpaque = prefix == null;
            Prefix = prefix?.Word(plant) ?? Array.Empty<AbstractEvent>();
            Suffix = suffix?.Word(plant, reverse: true) ?? Array.Empty<AbstractEvent>();
            Witness = Prefix.Concat(Suffix).ToArray();
            Estimate = prefix == null ? Array.Empty<AbstractState>() : prefix.Set.ToList()
                .Where(q => suffix == null || suffix.Set.Contains(q)).Select(q => plant.States[q]).ToArray();
        }

        /// <summary>Gets whether the requested opacity condition holds.</summary>
        public bool IsOpaque { get; }

        /// <summary>Gets the observable prefix ending at the split, empty on success.</summary>
        public IReadOnlyList<AbstractEvent> Prefix { get; }

        /// <summary>Gets the observations after the split, empty for current-state checks or on success.</summary>
        public IReadOnlyList<AbstractEvent> Suffix { get; }

        /// <summary>Gets the complete violating observation, possibly empty. Check <see cref="IsOpaque"/> first.</summary>
        public IReadOnlyList<AbstractEvent> Witness { get; }

        /// <summary>Gets all possible states at the split given the entire witness, or an empty list on success.</summary>
        public IReadOnlyList<AbstractState> Estimate { get; }
    }

    /// <summary>Outcome of enforcing current-state opacity by observation-based control.</summary>
    public sealed class OpacitySupervisorResult
    {
        internal OpacitySupervisorResult(DeterministicFiniteAutomaton supervisor) => Supervisor = supervisor;

        /// <summary>Gets whether the initial estimate survives uncontrollable predecessor pruning.</summary>
        public bool InitialStateSafe => Supervisor != null;

        /// <summary>Gets whether an enforcing supervisor exists.</summary>
        public bool Succeeded => InitialStateSafe;

        /// <summary>Gets the supervisor to compose with the plant, or null if no safe control exists.</summary>
        public DeterministicFiniteAutomaton Supervisor { get; }
    }

    /// <summary>
    /// Opacity of states along generated runs from the plant's initial state, under natural projection.
    /// Marking does not restrict runs. In complexity bounds n counts states, m events, h hidden
    /// transitions and a observable events; F and B count reachable nonempty forward and reverse
    /// estimates (each at most 2^n). Indexing takes O(n(1+m)) time and space in addition to search.
    /// </summary>
    public static class StateOpacity
    {
        /// <summary>Checks whether every possible observation admits a non-secret current state.</summary>
        /// <param name="automaton">The plant.</param>
        /// <param name="secretStates">Plant states to protect.</param>
        /// <param name="observableEvents">Events retained by natural projection.</param>
        /// <param name="cancellationToken">Token for canceling verification.</param>
        /// <returns>True exactly when the plant is current-state opaque.</returns>
        /// <remarks>Yin and Lafortune (2017), zero delay. Time O(F(1+a)(n+h)), space O(Fn).</remarks>
        public static bool IsCurrentStateOpaque(this DeterministicFiniteAutomaton automaton,
            IEnumerable<AbstractState> secretStates, IEnumerable<AbstractEvent> observableEvents,
            CancellationToken cancellationToken = default) =>
            automaton.CheckCurrentStateOpacity(secretStates, observableEvents, cancellationToken).IsOpaque;

        /// <summary>Searches the observer for a nonempty estimate consisting entirely of secrets.</summary>
        /// <param name="automaton">The plant.</param>
        /// <param name="secretStates">Plant states to protect.</param>
        /// <param name="observableEvents">Events retained by natural projection.</param>
        /// <param name="cancellationToken">Token for canceling verification.</param>
        /// <returns>The decision and a shortest violating observation on failure, possibly the empty word.</returns>
        /// <remarks>Yin and Lafortune (2017), zero delay. Time O(F(1+a)(n+h)), space O(Fn).</remarks>
        public static StateOpacityReport CheckCurrentStateOpacity(this DeterministicFiniteAutomaton automaton,
            IEnumerable<AbstractState> secretStates, IEnumerable<AbstractEvent> observableEvents,
            CancellationToken cancellationToken = default) =>
            automaton.CheckKStepOpacity(secretStates, observableEvents, 0, cancellationToken);

        /// <summary>Tests opacity at every split with at most <paramref name="k"/> subsequent observations.</summary>
        /// <param name="automaton">The plant.</param>
        /// <param name="secretStates">Plant states to protect at the split.</param>
        /// <param name="observableEvents">Events retained by natural projection.</param>
        /// <param name="k">Nonnegative observation delay. Zero means current-state opacity.</param>
        /// <param name="cancellationToken">Token for canceling verification.</param>
        /// <returns>True if every feasible split admits a non-secret alternative with both projections unchanged.</returns>
        /// <remarks>Saboori and Hadjicostis (2011); Yin and Lafortune (2017). Time O((F+B)(1+a)(n+h)+FBn), space O((F+B)n).</remarks>
        public static bool IsKStepOpaque(this DeterministicFiniteAutomaton automaton,
            IEnumerable<AbstractState> secretStates, IEnumerable<AbstractEvent> observableEvents, int k,
            CancellationToken cancellationToken = default) =>
            automaton.CheckKStepOpacity(secretStates, observableEvents, k, cancellationToken).IsOpaque;

        /// <summary>Checks delayed estimates, counting only observable events after the split.</summary>
        /// <param name="automaton">The plant.</param>
        /// <param name="secretStates">Plant states to protect at the split.</param>
        /// <param name="observableEvents">Events retained by natural projection.</param>
        /// <param name="k">Nonnegative maximum observation delay.</param>
        /// <param name="cancellationToken">Token for canceling verification.</param>
        /// <returns>The decision and a revealing split of minimum delay on failure.</returns>
        /// <remarks>Saboori and Hadjicostis (2011); Yin and Lafortune (2017), reverse BFS to depth k.
        /// Time O((F+B)(1+a)(n+h)+FBn), space O((F+B)n), counting only reverse estimates within k.</remarks>
        public static StateOpacityReport CheckKStepOpacity(this DeterministicFiniteAutomaton automaton,
            IEnumerable<AbstractState> secretStates, IEnumerable<AbstractEvent> observableEvents, int k,
            CancellationToken cancellationToken = default)
        {
            if (k < 0) throw new ArgumentOutOfRangeException(nameof(k));
            return new Observer(automaton, secretStates, observableEvents, cancellationToken).Check(k);
        }

        /// <summary>Tests whether any finite future observation can disclose a past secret.</summary>
        /// <param name="automaton">The plant.</param>
        /// <param name="secretStates">Plant states to protect at every split.</param>
        /// <param name="observableEvents">Events retained by natural projection.</param>
        /// <param name="cancellationToken">Token for canceling verification.</param>
        /// <returns>True if every feasible split has a non-secret alternative with both projections unchanged.</returns>
        /// <remarks>Saboori and Hadjicostis (2012); Yin and Lafortune (2017). Time O((F+B)(1+a)(n+h)+FBn), space O((F+B)n).</remarks>
        public static bool IsInfiniteStepOpaque(this DeterministicFiniteAutomaton automaton,
            IEnumerable<AbstractState> secretStates, IEnumerable<AbstractEvent> observableEvents,
            CancellationToken cancellationToken = default) =>
            automaton.CheckInfiniteStepOpacity(secretStates, observableEvents, cancellationToken).IsOpaque;

        /// <summary>Checks all feasible prefix/suffix pairs using the two-way observer.</summary>
        /// <param name="automaton">The plant.</param>
        /// <param name="secretStates">Plant states to protect at every split.</param>
        /// <param name="observableEvents">Events retained by natural projection.</param>
        /// <param name="cancellationToken">Token for canceling verification.</param>
        /// <returns>The decision and a revealing split of minimum delay on failure.</returns>
        /// <remarks>Saboori and Hadjicostis (2012); Yin and Lafortune (2017). Time O((F+B)(1+a)(n+h)+FBn), space O((F+B)n).</remarks>
        public static StateOpacityReport CheckInfiniteStepOpacity(this DeterministicFiniteAutomaton automaton,
            IEnumerable<AbstractState> secretStates, IEnumerable<AbstractEvent> observableEvents,
            CancellationToken cancellationToken = default) =>
            new Observer(automaton, secretStates, observableEvents, cancellationToken).Check(null);

        /// <summary>Synthesizes the maximally permissive observer-based safety supervisor for current-state opacity.</summary>
        /// <param name="automaton">The plant, with UltraDES controllability labels.</param>
        /// <param name="secretStates">Plant states to protect.</param>
        /// <param name="observableEvents">Events seen by both supervisor and intruder. Must include every controllable event.</param>
        /// <param name="cancellationToken">Token for canceling synthesis.</param>
        /// <returns>The supervisor, or failure if the initial estimate is losing.</returns>
        /// <exception cref="ArgumentException">A controllable event is unobservable.</exception>
        /// <remarks>
        /// <para>Ramadge and Wonham (1987) safety control on the current-state observer (Saboori and
        /// Hadjicostis). Hidden uncontrollable moves are absorbed in each estimate. Removing a command
        /// removes a whole observation branch, so surviving observations retain all their alternatives.
        /// Permissiveness concerns generated behavior; no marked-language nonblocking condition is imposed.</para>
        /// <para>Observer and uncontrollable predecessor search: O(F(1+a)(n+h)) time, O(F(n+a)) space.
        /// Emitting hidden self-loops adds O(Fm) work and space. For T emitted transitions, the
        /// UltraDES 3.0 DFA constructor additionally takes O(T(F+m)) time and O(F+m+T) sparse space.</para>
        /// </remarks>
        public static OpacitySupervisorResult SynthesizeCurrentStateOpacitySupervisor(
            this DeterministicFiniteAutomaton automaton, IEnumerable<AbstractState> secretStates,
            IEnumerable<AbstractEvent> observableEvents, CancellationToken cancellationToken = default) =>
            new Observer(automaton, secretStates, observableEvents, cancellationToken).Synthesize();

        private sealed class Observer
        {
            private readonly IndexedAutomaton _plant;
            private readonly BitSet _secret;
            private readonly int[] _visible;
            private readonly CancellationToken _token;

            internal Observer(DeterministicFiniteAutomaton automaton, IEnumerable<AbstractState> secretStates,
                IEnumerable<AbstractEvent> observableEvents, CancellationToken token)
            {
                if (secretStates == null) throw new ArgumentNullException(nameof(secretStates));
                if (observableEvents == null) throw new ArgumentNullException(nameof(observableEvents));
                token.ThrowIfCancellationRequested();
                _plant = IndexedAutomaton.Create(automaton);
                _secret = _plant.SetOf(secretStates);
                _visible = observableEvents.Select(_plant.EventIndex).Where(i => i >= 0).Distinct().ToArray();
                _token = token;
            }

            private IEnumerable<Node> Forward(Action<Node, int, Node> edge = null)
            {
                var seed = _plant.StateCount == 0 ? _plant.AllStates() : BitSet.FromIndices(_plant.StateCount, new[] { 0 });
                return new ClosedSubsetSearch(_plant, _visible, _token).Explore(seed, edge: edge);
            }

            internal StateOpacityReport Check(int? delay)
            {
                var prefixes = new List<Node>();
                foreach (var prefix in Forward())
                {
                    if (prefix.Set.IsSubsetOf(_secret)) return new StateOpacityReport(_plant, prefix);
                    if (delay != 0 && prefix.Set.ToList().Any(_secret.Contains)) prefixes.Add(prefix);
                }

                if (prefixes.Count == 0) return new StateOpacityReport(_plant);

                // A reverse estimate is the set of states admitting a given projected suffix.
                // The empty suffix starts at Q (all runs count), already checked above.
                var reverse = new ClosedSubsetSearch(_plant, _visible, _token, reverse: true);
                foreach (var suffix in reverse.Explore(_plant.AllStates(), maxDepth: delay).Skip(1))
                {
                    foreach (var prefix in prefixes)
                    {
                        _token.ThrowIfCancellationRequested();
                        if (RevealsSecret(prefix.Set, suffix.Set))
                            return new StateOpacityReport(_plant, prefix, suffix);
                    }
                }

                return new StateOpacityReport(_plant);
            }

            private bool RevealsSecret(BitSet prefix, BitSet suffix)
            {
                var feasible = false;
                for (var q = 0; q < _plant.StateCount; q++)
                {
                    if (!prefix.Contains(q) || !suffix.Contains(q)) continue;
                    if (!_secret.Contains(q)) return false;
                    feasible = true;
                }

                return feasible;
            }

            internal OpacitySupervisorResult Synthesize()
            {
                var hidden = Enumerable.Range(0, _plant.EventCount).Except(_visible).Select(i => _plant.Events[i]).ToArray();
                if (hidden.Any(ev => ev.IsControllable))
                    throw new ArgumentException("All controllable events must be observable.", "observableEvents");

                var edges = new List<(Node From, AbstractEvent Event, Node To)>();
                var nodes = Forward((from, ev, to) => edges.Add((from, _plant.Events[ev], to))).ToList();
                var predecessors = edges.Where(e => !e.Event.IsControllable).ToLookup(e => e.To, e => e.From);
                var losing = new HashSet<Node>(nodes.Where(n => n.Set.IsSubsetOf(_secret)));
                var pending = new Queue<Node>(losing);
                while (pending.Count > 0)
                {
                    _token.ThrowIfCancellationRequested();
                    foreach (var source in predecessors[pending.Dequeue()])
                        if (losing.Add(source)) pending.Enqueue(source);
                }

                if (nodes.Count == 0 || losing.Contains(nodes[0])) return new OpacitySupervisorResult(null);

                var states = new Dictionary<Node, State>();
                var transitions = new List<Transition>();
                foreach (var node in nodes)
                {
                    _token.ThrowIfCancellationRequested();
                    if (losing.Contains(node)) continue;
                    var state = new State("X" + states.Count, Marking.Marked);
                    states.Add(node, state);
                    foreach (var ev in hidden) transitions.Add(new Transition(state, ev, state));
                }

                foreach (var (from, ev, to) in edges)
                {
                    if (!losing.Contains(from) && !losing.Contains(to))
                        transitions.Add(new Transition(states[from], ev, states[to]));
                }

                // UltraDES infers the alphabet from transitions. Without these unreachable loops,
                // a globally disabled event would be private to the plant and thus enabled in G || S.
                var anchor = new State("Alphabet");
                var enabled = new HashSet<AbstractEvent>(transitions.Select(t => t.Trigger));
                foreach (var ev in _plant.Events.Where(ev => !enabled.Contains(ev)))
                    transitions.Add(new Transition(anchor, ev, anchor));

                _token.ThrowIfCancellationRequested();
                var supervisor = new DeterministicFiniteAutomaton(transitions, states[nodes[0]], "CSO").AccessiblePart;
                _token.ThrowIfCancellationRequested();
                return new OpacitySupervisorResult(supervisor);
            }
        }
    }
}
