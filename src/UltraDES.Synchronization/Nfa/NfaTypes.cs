#nullable enable
using System.Collections.ObjectModel;
using UltraDES;

namespace UltraDES.Synchronization.Nfa
{
    /// <summary>An event in the indexed alphabet of an NFA.</summary>
    public sealed class NfaEventInfo
    {
        /// <summary>Creates an event, controllable and observable by default.</summary>
        public NfaEventInfo(int index, string name, bool isControllable = true, bool isObservable = true)
        {
            Index = index;
            Name = name ?? throw new ArgumentNullException(nameof(name));
            IsControllable = isControllable;
            IsObservable = isObservable;
        }

        /// <summary>Gets the zero-based event index.</summary>
        public int Index { get; }

        /// <summary>Gets the event name.</summary>
        public string Name { get; }

        /// <summary>Gets whether a supervisor can disable this event.</summary>
        public bool IsControllable { get; }

        /// <summary>Gets whether an observer sees this event.</summary>
        public bool IsObservable { get; }
    }

    /// <summary>A state and its optional symbolic abstraction metadata.</summary>
    public sealed class NfaStateInfo
    {
        private readonly int[]? _cellIndex;
        private readonly double[]? _cellCenter;

        /// <summary>Creates a state with independent initial, marking, secrecy and safety flags.</summary>
        public NfaStateInfo(int index, string name, bool isInitial = false, bool isMarked = false,
            bool isSecret = false, bool isUnsafe = false, string? observation = null,
            int[]? cellIndex = null, double[]? cellCenter = null, string? label = null)
        {
            Index = index;
            Name = name ?? throw new ArgumentNullException(nameof(name));
            IsInitial = isInitial;
            IsMarked = isMarked;
            IsSecret = isSecret;
            IsUnsafe = isUnsafe;
            Observation = observation;
            _cellIndex = cellIndex?.ToArray();
            _cellCenter = cellCenter?.ToArray();
            Label = label;
        }

        /// <summary>Gets the zero-based state index.</summary>
        public int Index { get; }

        /// <summary>Gets the state name.</summary>
        public string Name { get; }

        /// <summary>Gets whether this is a possible initial state.</summary>
        public bool IsInitial { get; }

        /// <summary>Gets whether this state is marked.</summary>
        public bool IsMarked { get; }

        /// <summary>Gets whether this state is secret.</summary>
        public bool IsSecret { get; }

        /// <summary>Gets whether this state is unsafe.</summary>
        public bool IsUnsafe { get; }

        /// <summary>Gets the observation associated with this state, if any.</summary>
        public string? Observation { get; }

        /// <summary>Gets a copy of the grid coordinates, if known.</summary>
        public int[]? CellIndex => _cellIndex?.ToArray();

        /// <summary>Gets a copy of the cell center, if known.</summary>
        public double[]? CellCenter => _cellCenter?.ToArray();

        /// <summary>Gets the optional descriptive label.</summary>
        public string? Label { get; }

        internal bool HasCellIndex => _cellIndex != null;

        internal NfaStateInfo Reindex(int index) => new NfaStateInfo(index, Name, IsInitial, IsMarked,
            IsSecret, IsUnsafe, Observation, _cellIndex, _cellCenter, Label);
    }

    /// <summary>Parameters of the symbolic abstraction from which an NFA was constructed.</summary>
    public sealed class NfaAbstractionParams
    {
        private readonly double[]? _domainLower;
        private readonly double[]? _domainUpper;

        /// <summary>Creates a snapshot of the specified abstraction parameters.</summary>
        public NfaAbstractionParams(double? epsilon = null, double? eta = null, double? tau = null,
            double[]? domainLower = null, double[]? domainUpper = null,
            IReadOnlyDictionary<string, double>? extra = null)
        {
            Epsilon = epsilon;
            Eta = eta;
            Tau = tau;
            _domainLower = domainLower?.ToArray();
            _domainUpper = domainUpper?.ToArray();
            if (extra != null)
                Extra = new ReadOnlyDictionary<string, double>(new Dictionary<string, double>(extra, StringComparer.Ordinal));
        }

        /// <summary>Gets the precision parameter.</summary>
        public double? Epsilon { get; }

        /// <summary>Gets the grid spacing.</summary>
        public double? Eta { get; }

        /// <summary>Gets the sampling period.</summary>
        public double? Tau { get; }

        /// <summary>Gets a copy of the lower bounds by dimension.</summary>
        public double[]? DomainLower => _domainLower?.ToArray();

        /// <summary>Gets a copy of the upper bounds by dimension.</summary>
        public double[]? DomainUpper => _domainUpper?.ToArray();

        /// <summary>Gets any additional numeric parameters.</summary>
        public IReadOnlyDictionary<string, double>? Extra { get; }
    }

    /// <summary>A read-only, integer-indexed nondeterministic finite automaton.</summary>
    public sealed class IndexedNfa
    {
        private readonly Dictionary<string, int> _stateIndex;
        private readonly Dictionary<string, int> _eventIndex;
        private readonly Dictionary<int, IReadOnlyList<int>>[] _outgoing;
        private readonly int[] _controllable;
        private readonly int[] _uncontrollable;
        private readonly int[] _observable;
        private readonly int[] _unobservable;

        /// <summary>Builds an NFA from indexed states, events and transition triples.</summary>
        /// <param name="name">Automaton name.</param>
        /// <param name="states">States with unique names and consecutive indices starting at zero.</param>
        /// <param name="events">Events with unique names and consecutive indices starting at zero.</param>
        /// <param name="transitions">Source, event and target indices. Duplicate triples are ignored.</param>
        /// <param name="abstractionParams">Optional symbolic abstraction parameters.</param>
        public IndexedNfa(string name, IEnumerable<NfaStateInfo> states, IEnumerable<NfaEventInfo> events,
            IEnumerable<(int Source, int Event, int Target)> transitions, NfaAbstractionParams? abstractionParams = null)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            if (states == null) throw new ArgumentNullException(nameof(states));
            if (events == null) throw new ArgumentNullException(nameof(events));
            if (transitions == null) throw new ArgumentNullException(nameof(transitions));
            States = Array.AsReadOnly(states.OrderBy(s => s.Index).ToArray());
            Events = Array.AsReadOnly(events.OrderBy(e => e.Index).ToArray());
            AbstractionParams = abstractionParams;
            _stateIndex = IndexNames(States.Select(s => (s.Index, s.Name)), nameof(states));
            _eventIndex = IndexNames(Events.Select(e => (e.Index, e.Name)), nameof(events));

            BitSet StateSet(Func<NfaStateInfo, bool> predicate) =>
                BitSet.FromIndices(StateCount, States.Where(predicate).Select(s => s.Index));
            int[] EventSet(Func<NfaEventInfo, bool> predicate) => Events.Where(predicate).Select(e => e.Index).ToArray();

            InitialStates = StateSet(s => s.IsInitial);
            MarkedStates = StateSet(s => s.IsMarked);
            SecretStates = StateSet(s => s.IsSecret);
            UnsafeStates = StateSet(s => s.IsUnsafe);
            AllStates = BitSet.FromIndices(StateCount, Enumerable.Range(0, StateCount));
            _controllable = EventSet(e => e.IsControllable);
            _uncontrollable = EventSet(e => !e.IsControllable);
            _observable = EventSet(e => e.IsObservable);
            _unobservable = EventSet(e => !e.IsObservable);

            _outgoing = new Dictionary<int, IReadOnlyList<int>>[StateCount];
            for (var i = 0; i < StateCount; i++)
                _outgoing[i] = new Dictionary<int, IReadOnlyList<int>>();
            foreach (var group in transitions.GroupBy(t => (t.Source, t.Event), t => t.Target))
            {
                var (source, ev) = group.Key;
                CheckState(source);
                CheckEvent(ev);
                var targets = group.Distinct().OrderBy(t => t).ToArray();
                foreach (var target in targets) CheckState(target);
                _outgoing[source].Add(ev, Array.AsReadOnly(targets));
            }
        }

        /// <summary>Gets the automaton name.</summary>
        public string Name { get; }

        /// <summary>Gets the number of states.</summary>
        public int StateCount => States.Count;

        /// <summary>Gets the alphabet size.</summary>
        public int EventCount => Events.Count;

        /// <summary>Gets the states in index order.</summary>
        public IReadOnlyList<NfaStateInfo> States { get; }

        /// <summary>Gets the events in index order.</summary>
        public IReadOnlyList<NfaEventInfo> Events { get; }

        /// <summary>Gets the initial states.</summary>
        public BitSet InitialStates { get; }

        /// <summary>Gets the marked states.</summary>
        public BitSet MarkedStates { get; }

        /// <summary>Gets the secret states.</summary>
        public BitSet SecretStates { get; }

        /// <summary>Gets the unsafe states.</summary>
        public BitSet UnsafeStates { get; }

        /// <summary>Gets the full state set.</summary>
        public BitSet AllStates { get; }

        /// <summary>Gets a copy of the controllable event indices.</summary>
        public int[] ControllableEvents => _controllable.ToArray();

        /// <summary>Gets a copy of the uncontrollable event indices.</summary>
        public int[] UncontrollableEvents => _uncontrollable.ToArray();

        /// <summary>Gets a copy of the observable event indices.</summary>
        public int[] ObservableEvents => _observable.ToArray();

        /// <summary>Gets a copy of the unobservable event indices.</summary>
        public int[] UnobservableEvents => _unobservable.ToArray();

        /// <summary>Gets the optional symbolic abstraction parameters.</summary>
        public NfaAbstractionParams? AbstractionParams { get; }

        /// <summary>Gets a state index by its exact name.</summary>
        public int GetStateIndex(string name) => _stateIndex[name];

        /// <summary>Gets an event index by its exact name.</summary>
        public int GetEventIndex(string name) => _eventIndex[name];

        /// <summary>Tries to find a state by its exact name.</summary>
        public bool TryGetStateIndex(string name, out int index) => _stateIndex.TryGetValue(name, out index);

        /// <summary>Tries to find an event by its exact name.</summary>
        public bool TryGetEventIndex(string name, out int index) => _eventIndex.TryGetValue(name, out index);

        /// <summary>Gets distinct targets in ascending order, or an empty list for an undefined event.</summary>
        public IReadOnlyList<int> GetTargets(int state, int eventIndex)
        {
            CheckState(state);
            CheckEvent(eventIndex);
            return _outgoing[state].TryGetValue(eventIndex, out var targets) ? targets : Array.Empty<int>();
        }

        /// <summary>Tests whether the event has at least one target at the given state.</summary>
        public bool HasTransition(int state, int eventIndex) => GetTargets(state, eventIndex).Count != 0;

        /// <summary>Returns the union of all successors. Undefined transitions contribute nothing.</summary>
        public BitSet Image(BitSet states, int eventIndex)
        {
            CheckSet(states);
            CheckEvent(eventIndex);
            var result = new BitSet.Builder(StateCount);
            foreach (var state in states.ToList())
                foreach (var target in GetTargets(state, eventIndex))
                    result.Add(target);
            return result.ToSet();
        }

        /// <summary>Tests whether every state enables the event. True for the empty set.</summary>
        public bool IsDefinedOnAll(BitSet states, int eventIndex)
        {
            CheckSet(states);
            CheckEvent(eventIndex);
            return states.ToList().All(s => _outgoing[s].ContainsKey(eventIndex));
        }

        /// <summary>Tests whether at least one state enables the event.</summary>
        public bool IsDefinedOnSome(BitSet states, int eventIndex)
        {
            CheckSet(states);
            CheckEvent(eventIndex);
            return states.ToList().Any(s => _outgoing[s].ContainsKey(eventIndex));
        }

        /// <summary>Returns states with at least one successor in the target set.</summary>
        public BitSet PreImage(BitSet targets, int eventIndex) => Predecessors(targets, eventIndex, false);

        /// <summary>Returns states enabling the event with every successor in the target set.</summary>
        public BitSet StrongPreImage(BitSet targets, int eventIndex) => Predecessors(targets, eventIndex, true);

        private BitSet Predecessors(BitSet targets, int eventIndex, bool strong)
        {
            CheckSet(targets);
            CheckEvent(eventIndex);
            var result = new BitSet.Builder(StateCount);
            Func<int, bool> contains = targets.Contains;
            for (var s = 0; s < StateCount; s++)
            {
                if (!_outgoing[s].TryGetValue(eventIndex, out var successors)) continue;
                if (strong ? successors.All(contains) : successors.Any(contains))
                    result.Add(s);
            }
            return result.ToSet();
        }

        /// <summary>Returns the reflexive-transitive closure under uncontrollable events.</summary>
        public BitSet UncontrollableReach(BitSet states) => Closure(states, e => !e.IsControllable);

        /// <summary>Returns the reflexive-transitive closure under unobservable events.</summary>
        public BitSet UnobservableReach(BitSet states) => Closure(states, e => !e.IsObservable);

        private BitSet Closure(BitSet states, Func<NfaEventInfo, bool> follow)
        {
            CheckSet(states);
            return BitSet.FromIndices(StateCount, Reach(states.ToList(), follow));
        }

        private HashSet<int> Reach(IEnumerable<int> seeds, Func<NfaEventInfo, bool> follow)
        {
            var reached = new HashSet<int>(seeds);
            var pending = new Queue<int>(reached);
            while (pending.Count > 0)
            {
                foreach (var edge in _outgoing[pending.Dequeue()])
                {
                    if (!follow(Events[edge.Key])) continue;
                    foreach (var target in edge.Value)
                        if (reached.Add(target)) pending.Enqueue(target);
                }
            }
            return reached;
        }

        /// <summary>Applies successive subset images in word order. The empty word preserves the start set.</summary>
        public BitSet ApplyWord(BitSet start, IReadOnlyList<int> word)
        {
            CheckSet(start);
            if (word == null) throw new ArgumentNullException(nameof(word));
            var states = start;
            foreach (var ev in word) states = Image(states, ev);
            return states;
        }

        /// <summary>Converts a DFA, preserving its marking and event controllability.</summary>
        /// <remarks>UltraDES DFA events carry no visibility flag, so they are treated as observable.</remarks>
        /// <param name="dfa">The source automaton.</param>
        /// <param name="initialStates">Initial states, or null to use the DFA's initial state.</param>
        /// <param name="secretStates">Optional states to flag as secret.</param>
        /// <param name="observationMap">Optional state observation function.</param>
        public static IndexedNfa FromDeterministicFiniteAutomaton(DeterministicFiniteAutomaton dfa,
            IEnumerable<AbstractState>? initialStates = null, IEnumerable<AbstractState>? secretStates = null,
            Func<AbstractState, string?>? observationMap = null)
        {
            if (dfa == null) throw new ArgumentNullException(nameof(dfa));
            var indexed = IndexedAutomaton.Create(dfa);
            var defaultInitial = dfa.InitialState;
            var initial = initialStates == null ? null : indexed.SetOf(initialStates);
            var secret = secretStates == null ? null : indexed.SetOf(secretStates);
            var states = indexed.States.Select((s, i) => new NfaStateInfo(i, s.ToString(),
                initial?.Contains(i) ?? s.Equals(defaultInitial), s.IsMarked, secret?.Contains(i) ?? false,
                observation: observationMap?.Invoke(s)));
            var events = indexed.Events.Select((e, i) => new NfaEventInfo(i, e.ToString(), e.IsControllable));

            IEnumerable<(int, int, int)> Transitions()
            {
                for (var s = 0; s < indexed.StateCount; s++)
                for (var e = 0; e < indexed.EventCount; e++)
                {
                    var target = indexed.Delta(s, e);
                    if (target >= 0) yield return (s, e, target);
                }
            }

            return new IndexedNfa(dfa.Name ?? string.Empty, states, events, Transitions());
        }

        /// <summary>Replaces each command and its uncontrollable reach by a single nondeterministic step.</summary>
        /// <param name="excludeUnsafeTransitions">Omit the entire state-command pair if any outcome is unsafe.</param>
        /// <returns>An NFA over the retained states and controllable events, reindexed in their original order.</returns>
        /// <remarks>
        /// Intermediate states have only controllable inputs and uncontrollable outputs, with at least one of each.
        /// In a grid model, missing cell indices also identify intermediate states. Unsafe states are always retained.
        /// </remarks>
        public IndexedNfa ContractTwoLayer(bool excludeUnsafeTransitions = false)
        {
            var hasCells = States.Any(s => s.HasCellIndex);
            var hasInput = new bool[StateCount];
            var hasUncontrollableInput = new bool[StateCount];
            foreach (var (_, ev, target) in Transitions())
            {
                hasInput[target] = true;
                if (!Events[ev].IsControllable) hasUncontrollableInput[target] = true;
            }

            bool IsIntermediate(NfaStateInfo state)
            {
                if (state.IsUnsafe) return false;
                var i = state.Index;
                // Deadlocks and states with controllable exits must be retained even in grid models.
                if (_outgoing[i].Count == 0 || !_outgoing[i].Keys.All(e => !Events[e].IsControllable))
                    return false;
                if (hasCells && !state.HasCellIndex) return true;
                return hasInput[i] && !hasUncontrollableInput[i];
            }

            var retained = States.Where(s => !IsIntermediate(s)).ToArray();
            var newIndex = retained.Select((s, i) => (s.Index, NewIndex: i)).ToDictionary(p => p.Index, p => p.NewIndex);
            var commands = _controllable.Select((e, i) => new NfaEventInfo(i, Events[e].Name, true, Events[e].IsObservable));

            IEnumerable<(int, int, int)> ContractedTransitions()
            {
                foreach (var source in retained)
                foreach (var edge in _outgoing[source.Index])
                {
                    if (!Events[edge.Key].IsControllable) continue;
                    var reached = Reach(edge.Value, e => !e.IsControllable);
                    if (excludeUnsafeTransitions && reached.Any(UnsafeStates.Contains)) continue;
                    var command = Array.BinarySearch(_controllable, edge.Key);
                    foreach (var target in reached)
                        if (newIndex.TryGetValue(target, out var destination))
                            yield return (newIndex[source.Index], command, destination);
                }
            }

            return new IndexedNfa(Name, retained.Select((s, i) => s.Reindex(i)), commands, ContractedTransitions(), AbstractionParams);
        }

        internal IEnumerable<(int Source, int Event, int Target)> Transitions()
        {
            for (var s = 0; s < StateCount; s++)
            foreach (var edge in _outgoing[s])
            foreach (var target in edge.Value)
                yield return (s, edge.Key, target);
        }

        private static Dictionary<string, int> IndexNames(IEnumerable<(int Index, string Name)> items, string parameter)
        {
            var result = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var (index, name) in items)
            {
                if (index != result.Count) throw new ArgumentException("Indices must be consecutive from zero.", parameter);
                if (!result.TryAdd(name, index)) throw new ArgumentException($"Duplicate name '{name}'.", parameter);
            }
            return result;
        }

        private void CheckSet(BitSet states)
        {
            if (states == null) throw new ArgumentNullException(nameof(states));
            if (states.Capacity != StateCount)
                throw new ArgumentException("The set capacity must equal the state count.", nameof(states));
        }

        private void CheckState(int state)
        {
            if ((uint)state >= (uint)StateCount) throw new ArgumentOutOfRangeException(nameof(state));
        }

        private void CheckEvent(int eventIndex)
        {
            if ((uint)eventIndex >= (uint)EventCount) throw new ArgumentOutOfRangeException(nameof(eventIndex));
        }
    }
}
