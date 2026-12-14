using UltraDES;

namespace UltraDES.Synchronization
{
    internal static class AutomatonFactory
    {
        public static readonly Event RetentionEvent = new Event("τ", Controllability.Uncontrollable);

        public static DeterministicFiniteAutomaton Build(
            IEnumerable<Transition> transitions,
            AbstractState initial,
            string name,
            IEnumerable<AbstractState> requiredStates)
        {
            if (initial == null) throw new ArgumentNullException(nameof(initial));
            var list = new List<Transition>(transitions ?? Array.Empty<Transition>());
            var present = new HashSet<AbstractState> { initial };
            foreach (var transition in list)
            {
                present.Add(transition.Origin);
                present.Add(transition.Destination);
            }

            if (requiredStates != null)
            {
                foreach (var state in requiredStates)
                {
                    if (present.Add(state))
                        list.Add(new Transition(state, RetentionEvent, state));
                }
            }

            return new DeterministicFiniteAutomaton(list, initial, name);
        }

        public static AbstractState Combine(AbstractState left, AbstractState right)
        {
            var a = left.S;
            var b = right.S;
            var all = new AbstractState[a.Length + b.Length];
            Array.Copy(a, all, a.Length);
            Array.Copy(b, 0, all, a.Length, b.Length);
            return new CompoundState(all, Marking.Unmarked);
        }
    }
}
