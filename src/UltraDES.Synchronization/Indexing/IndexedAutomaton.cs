using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// Integer view of an UltraDES automaton: states and events are indexed, and a missing
    /// transition is -1. Built once per call so the power-set and pair searches stay off the
    /// UltraDES transition delegate.
    /// </summary>
    internal sealed class IndexedAutomaton
    {
        private readonly int[] _delta;
        private readonly Dictionary<AbstractState, int> _stateIndex;
        private readonly Dictionary<AbstractEvent, int> _eventIndex;

        private IndexedAutomaton(
            AbstractState[] states,
            AbstractEvent[] events,
            int[] delta,
            Dictionary<AbstractState, int> stateIndex,
            Dictionary<AbstractEvent, int> eventIndex)
        {
            States = states;
            Events = events;
            _delta = delta;
            _stateIndex = stateIndex;
            _eventIndex = eventIndex;
        }

        public AbstractState[] States { get; }

        public AbstractEvent[] Events { get; }

        public int StateCount => States.Length;

        public int EventCount => Events.Length;

        public static IndexedAutomaton Create(DeterministicFiniteAutomaton automaton)
        {
            if (automaton == null) throw new ArgumentNullException(nameof(automaton));

            var states = automaton.States.ToArray();
            var initial = automaton.InitialState;
            if (initial != null && states.Length > 1 && !states[0].Equals(initial))
            {
                var initialAt = -1;
                for (var i = 1; i < states.Length; i++)
                {
                    if (!states[i].Equals(initial)) continue;
                    initialAt = i;
                    break;
                }

                if (initialAt > 0)
                {
                    var swap = states[0];
                    states[0] = states[initialAt];
                    states[initialAt] = swap;
                }
            }

            var events = automaton.Events.ToArray();
            var stateIndex = new Dictionary<AbstractState, int>(states.Length);
            for (var i = 0; i < states.Length; i++)
                stateIndex[states[i]] = i;

            var eventIndex = new Dictionary<AbstractEvent, int>(events.Length);
            for (var i = 0; i < events.Length; i++)
                eventIndex[events[i]] = i;

            var delta = new int[states.Length * Math.Max(events.Length, 1)];
            for (var i = 0; i < delta.Length; i++)
                delta[i] = -1;

            if (events.Length > 0)
            {
                foreach (var transition in automaton.Transitions)
                {
                    if (!stateIndex.TryGetValue(transition.Origin, out var origin))
                        throw new InvalidOperationException("Transition origin is not a state of the automaton.");
                    if (!stateIndex.TryGetValue(transition.Destination, out var destination))
                        throw new InvalidOperationException("Transition destination is not a state of the automaton.");
                    if (!eventIndex.TryGetValue(transition.Trigger, out var ev))
                        throw new InvalidOperationException("Transition event is not in the alphabet.");
                    delta[(origin * events.Length) + ev] = destination;
                }
            }

            return new IndexedAutomaton(states, events, delta, stateIndex, eventIndex);
        }

        public int Delta(int state, int ev) => _delta[(state * EventCount) + ev];

        public bool TryIndex(AbstractState state, out int index) => _stateIndex.TryGetValue(state, out index);

        public int IndexOf(AbstractState state)
        {
            if (!_stateIndex.TryGetValue(state, out var index))
                throw new ArgumentException("State '" + state + "' is not in the automaton.", nameof(state));
            return index;
        }

        public bool ContainsEvent(AbstractEvent ev) => _eventIndex.ContainsKey(ev);

        public int EventIndex(AbstractEvent ev)
        {
            if (!_eventIndex.TryGetValue(ev, out var index))
                return -1;
            return index;
        }

        public bool IsComplete(Func<AbstractState, AbstractEvent, bool> enabled)
        {
            if (StateCount == 0) return true;
            for (var q = 0; q < StateCount; q++)
            {
                for (var e = 0; e < EventCount; e++)
                {
                    if (!IsDefined(q, e, enabled)) return false;
                }
            }

            return true;
        }

        public bool IsDefined(int state, int ev, Func<AbstractState, AbstractEvent, bool> enabled)
        {
            if (Delta(state, ev) < 0) return false;
            if (enabled == null) return true;
            return enabled(States[state], Events[ev]);
        }

        public BitSet AllStates()
        {
            var builder = new BitSet.Builder(StateCount);
            for (var i = 0; i < StateCount; i++)
                builder.Add(i);
            return builder.ToSet();
        }

        public BitSet SetOf(IEnumerable<AbstractState> states)
        {
            var builder = new BitSet.Builder(StateCount);
            foreach (var state in states)
                builder.Add(IndexOf(state));
            return builder.ToSet();
        }

        /// <summary>
        /// Careful image. Returns false when <paramref name="ev"/> is undefined at any state of
        /// <paramref name="source"/> or disabled by <paramref name="enabled"/>.
        /// </summary>
        public bool TryImage(BitSet source, int ev, Func<AbstractState, AbstractEvent, bool> enabled, BitSet.Builder dest)
        {
            dest.Clear();
            foreach (var state in source.ToList())
            {
                if (!IsDefined(state, ev, enabled)) return false;
                dest.Add(Delta(state, ev));
            }

            return true;
        }

        public List<AbstractState> Materialize(BitSet set)
        {
            var list = new List<AbstractState>(set.Count);
            foreach (var index in set.ToList())
                list.Add(States[index]);
            return list;
        }
    }
}
