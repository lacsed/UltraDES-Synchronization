using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// Synchronous product that keeps every state pair, including pairs unreachable from the
    /// nominal initial state.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Shared events synchronize and private events interleave, as in
    /// <see cref="DeterministicFiniteAutomaton.ParallelCompositionWith(DeterministicFiniteAutomaton, bool)"/>.
    /// UltraDES drops that product's unreachable states when the accessible flag is left at its default,
    /// and it also drops a state that is not incident to any transition. A reset after a fault has to be
    /// defined from every pair (Alves and Pena, IEEE TASE 2022), so this method materializes the full
    /// Cartesian product. A state pair with no transition receives a self-loop on
    /// <see cref="RetentionEvent"/> so the UltraDES constructor keeps the state. That letter is not a
    /// plant event; careful searches only use it when it is defined at every state of the current image.
    /// </para>
    /// <para>
    /// Complexity: O(|Q1| |Q2| |Σ|) time and space.
    /// </para>
    /// <para>
    /// Reference: C. G. Cassandras and S. Lafortune, "Introduction to Discrete Event Systems", 2nd ed.,
    /// Springer, 2008. The full (not only accessible) product is the one used by Alves, "Hiding the
    /// Initial State", companion code <c>parallel</c> in <c>resetopacity.py</c>.
    /// </para>
    /// </remarks>
    public static class SynchronousProduct
    {
        /// <summary>
        /// Gets the uncontrollable self-loop used to retain a state pair that would otherwise have no transition.
        /// </summary>
        public static AbstractEvent RetentionEvent => AutomatonFactory.RetentionEvent;

        /// <summary>
        /// Builds the full synchronous product of <paramref name="left"/> and <paramref name="right"/>.
        /// </summary>
        /// <param name="left">The first automaton. Must not be null.</param>
        /// <param name="right">The second automaton. Must not be null.</param>
        /// <param name="name">The name of the product. When null, the name is <c>left||right</c>.</param>
        /// <returns>The product automaton. Its initial state is the pair of the component initial states.</returns>
        public static DeterministicFiniteAutomaton Compose(
            DeterministicFiniteAutomaton left,
            DeterministicFiniteAutomaton right,
            string name = null)
        {
            if (left == null) throw new ArgumentNullException(nameof(left));
            if (right == null) throw new ArgumentNullException(nameof(right));

            var leftIndex = IndexedAutomaton.Create(left);
            var rightIndex = IndexedAutomaton.Create(right);
            var events = new List<AbstractEvent>(leftIndex.Events);
            var seen = new HashSet<AbstractEvent>(events);
            foreach (var ev in rightIndex.Events)
            {
                if (seen.Add(ev)) events.Add(ev);
            }

            var at = new AbstractState[leftIndex.StateCount, rightIndex.StateCount];
            var required = new List<AbstractState>(leftIndex.StateCount * rightIndex.StateCount);
            for (var i = 0; i < leftIndex.StateCount; i++)
            {
                for (var j = 0; j < rightIndex.StateCount; j++)
                {
                    var state = AutomatonFactory.Combine(leftIndex.States[i], rightIndex.States[j]);
                    at[i, j] = state;
                    required.Add(state);
                }
            }

            var transitions = new List<Transition>();
            foreach (var ev in events)
            {
                var inLeft = leftIndex.EventIndex(ev);
                var inRight = rightIndex.EventIndex(ev);
                for (var i = 0; i < leftIndex.StateCount; i++)
                {
                    for (var j = 0; j < rightIndex.StateCount; j++)
                    {
                        var ni = i;
                        var nj = j;
                        if (inLeft >= 0)
                        {
                            if (!leftIndex.IsDefined(i, inLeft, null)) continue;
                            ni = leftIndex.Delta(i, inLeft);
                        }

                        if (inRight >= 0)
                        {
                            if (!rightIndex.IsDefined(j, inRight, null)) continue;
                            nj = rightIndex.Delta(j, inRight);
                        }

                        if (inLeft < 0 && inRight < 0) continue;
                        transitions.Add(new Transition(at[i, j], ev, at[ni, nj]));
                    }
                }
            }

            var i0 = leftIndex.IndexOf(left.InitialState);
            var j0 = rightIndex.IndexOf(right.InitialState);
            return AutomatonFactory.Build(transitions, at[i0, j0], name ?? (left.Name + "||" + right.Name), required);
        }
    }
}
