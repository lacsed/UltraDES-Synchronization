using System.Globalization;
using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// Generators for the Černý automaton and the Wielandt automaton, the two classical slowly synchronizing families
    /// whose reset thresholds are known exactly.
    /// </summary>
    public static class AutomatonFamilies
    {
        /// <summary>
        /// Builds the Černý automaton C_n on letters <paramref name="resetLetter"/> and <paramref name="cycleLetter"/>.
        /// </summary>
        /// <param name="states">Number of states. Must be at least 2.</param>
        /// <param name="resetLetter">Letter a: state 0 goes to 1 and every other state is fixed. When null, a controllable event named "a" is created.</param>
        /// <param name="cycleLetter">Letter b: the cycle i → i+1 (mod n). When null, a controllable event named "b" is created.</param>
        /// <returns>The automaton. State names are "0" .. "n-1". The initial state is "0". The shortest reset word ends in state "1".</returns>
        /// <remarks>
        /// The shortest reset word has length (n − 1)². Reference: J. Černý, Matematicko-fyzikálny časopis 14, 1964.
        /// The same family is the gadget in the Merge construction of Alves, TAC manuscript.
        /// </remarks>
        public static DeterministicFiniteAutomaton Cerny(int states, AbstractEvent resetLetter = null, AbstractEvent cycleLetter = null)
        {
            if (states < 2) throw new ArgumentOutOfRangeException(nameof(states));
            resetLetter = resetLetter ?? new Event("a", Controllability.Controllable);
            cycleLetter = cycleLetter ?? new Event("b", Controllability.Controllable);
            var q = States(states);
            var transitions = new List<Transition>(states * 2);
            for (var i = 0; i < states; i++)
            {
                transitions.Add(new Transition(q[i], resetLetter, q[i == 0 ? 1 : i]));
                transitions.Add(new Transition(q[i], cycleLetter, q[(i + 1) % states]));
            }

            return new DeterministicFiniteAutomaton(transitions, q[0], "C" + states.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// The Černý word (a b^{n-1})^{n-2} a of length (n − 1)², which resets C_n to state 1.
        /// </summary>
        /// <param name="states">Number of states. Must be at least 2.</param>
        /// <param name="resetLetter">Letter a.</param>
        /// <param name="cycleLetter">Letter b.</param>
        /// <returns>The word.</returns>
        /// <remarks>Reference: Černý, 1964. The companion <c>cerny_word</c> in <c>resetopacity.py</c> builds the same word.</remarks>
        public static IReadOnlyList<AbstractEvent> CernyWord(int states, AbstractEvent resetLetter, AbstractEvent cycleLetter)
        {
            if (states < 2) throw new ArgumentOutOfRangeException(nameof(states));
            var word = new List<AbstractEvent>((states - 1) * (states - 1));
            for (var block = 0; block < states - 2; block++)
            {
                word.Add(resetLetter);
                for (var i = 0; i < states - 1; i++)
                    word.Add(cycleLetter);
            }

            word.Add(resetLetter);
            return word;
        }

        /// <summary>
        /// Reset threshold of the Černý automaton, (n − 1)².
        /// </summary>
        /// <param name="states">Number of states. Must be at least 2.</param>
        /// <returns>(n − 1)².</returns>
        public static int CernyThreshold(int states)
        {
            if (states < 2) throw new ArgumentOutOfRangeException(nameof(states));
            return (states - 1) * (states - 1);
        }

        /// <summary>
        /// Builds the Wielandt automaton W_n. Letter a is the full cycle. Letter b agrees with a except that
        /// state n−1 is sent to 1 instead of 0, so b misses state 0.
        /// </summary>
        /// <param name="states">Number of states. Must be at least 3.</param>
        /// <param name="cycleLetter">Letter a. When null, a controllable event named "a" is created.</param>
        /// <param name="deficientLetter">Letter b. When null, a controllable event named "b" is created.</param>
        /// <returns>The automaton. State names are "0" .. "n-1". The shortest reset word ends in state "1".</returns>
        /// <remarks>
        /// The reset threshold is n² − 3n + 3. Reference: D. Ananichev, M. Volkov, and V. Zaks, slowly synchronizing
        /// automata with a letter of deficiency one; the Wielandt series is the standard second extremal family
        /// after Černý. This transition function was checked against that formula for n = 3..8 by the test suite's
        /// power-set search.
        /// </remarks>
        public static DeterministicFiniteAutomaton Wielandt(int states, AbstractEvent cycleLetter = null, AbstractEvent deficientLetter = null)
        {
            if (states < 3) throw new ArgumentOutOfRangeException(nameof(states));
            cycleLetter = cycleLetter ?? new Event("a", Controllability.Controllable);
            deficientLetter = deficientLetter ?? new Event("b", Controllability.Controllable);
            var q = States(states);
            var transitions = new List<Transition>(states * 2);
            for (var i = 0; i < states; i++)
            {
                transitions.Add(new Transition(q[i], cycleLetter, q[(i + 1) % states]));
                var image = i == states - 1 ? 1 : i + 1;
                transitions.Add(new Transition(q[i], deficientLetter, q[image]));
            }

            return new DeterministicFiniteAutomaton(transitions, q[0], "W" + states.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Reset threshold of the Wielandt automaton, n² − 3n + 3.
        /// </summary>
        /// <param name="states">Number of states. Must be at least 3.</param>
        /// <returns>n² − 3n + 3.</returns>
        public static int WielandtThreshold(int states)
        {
            if (states < 3) throw new ArgumentOutOfRangeException(nameof(states));
            return (states * states) - (3 * states) + 3;
        }

        private static State[] States(int n)
        {
            var states = new State[n];
            for (var i = 0; i < n; i++)
                states[i] = new State(i.ToString(CultureInfo.InvariantCulture));
            return states;
        }
    }

    /// <summary>
    /// Seeded random automata for benchmarks and for checking exact search against brute force.
    /// </summary>
    public static class RandomAutomata
    {
        /// <summary>
        /// A complete automaton with <paramref name="states"/> states and <paramref name="alphabet"/> letters
        /// e0, e1, ..., each drawn uniformly.
        /// </summary>
        /// <param name="states">Number of states. Must be at least 1.</param>
        /// <param name="alphabet">Number of letters. Must be at least 1.</param>
        /// <param name="seed">Seed of <see cref="System.Random"/>.</param>
        /// <returns>The automaton. State names are "0" .. "n-1" and the initial state is "0". Letters are controllable.</returns>
        /// <remarks>Complexity: O(n |Σ|) to emit the transition table.</remarks>
        public static DeterministicFiniteAutomaton Complete(int states, int alphabet, int seed)
        {
            if (states < 1) throw new ArgumentOutOfRangeException(nameof(states));
            if (alphabet < 1) throw new ArgumentOutOfRangeException(nameof(alphabet));
            var random = new Random(seed);
            var q = Named(states);
            var events = Letters(alphabet);
            var transitions = new List<Transition>(states * alphabet);
            for (var i = 0; i < states; i++)
            {
                foreach (var ev in events)
                    transitions.Add(new Transition(q[i], ev, q[random.Next(states)]));
            }

            return new DeterministicFiniteAutomaton(transitions, q[0], "R" + states.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// A partial automaton. Each state-letter pair is a transition with probability <paramref name="probability"/>,
        /// and the image is uniform. A state that no transition touches gets a self-loop on
        /// <see cref="SynchronousProduct.RetentionEvent"/> so UltraDES keeps it.
        /// </summary>
        /// <param name="states">Number of states. Must be at least 1.</param>
        /// <param name="alphabet">Number of letters. Must be at least 1.</param>
        /// <param name="probability">Probability that a state-letter pair is defined. Clamped to [0, 1].</param>
        /// <param name="seed">Seed of <see cref="System.Random"/>.</param>
        /// <returns>The automaton.</returns>
        public static DeterministicFiniteAutomaton Partial(int states, int alphabet, double probability, int seed)
        {
            if (states < 1) throw new ArgumentOutOfRangeException(nameof(states));
            if (alphabet < 1) throw new ArgumentOutOfRangeException(nameof(alphabet));
            if (probability < 0) probability = 0;
            if (probability > 1) probability = 1;
            var random = new Random(seed);
            var q = Named(states);
            var events = Letters(alphabet);
            var transitions = new List<Transition>();
            for (var i = 0; i < states; i++)
            {
                foreach (var ev in events)
                {
                    if (random.NextDouble() >= probability) continue;
                    transitions.Add(new Transition(q[i], ev, q[random.Next(states)]));
                }
            }

            return AutomatonFactory.Build(transitions, q[0], "P" + states.ToString(CultureInfo.InvariantCulture), q);
        }

        private static State[] Named(int n)
        {
            var states = new State[n];
            for (var i = 0; i < n; i++)
                states[i] = new State(i.ToString(CultureInfo.InvariantCulture));
            return states;
        }

        private static Event[] Letters(int alphabet)
        {
            var events = new Event[alphabet];
            for (var i = 0; i < alphabet; i++)
                events[i] = new Event("e" + i.ToString(CultureInfo.InvariantCulture), Controllability.Controllable);
            return events;
        }
    }
}
