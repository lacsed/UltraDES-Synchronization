using System.Globalization;
using DFA = UltraDES.DeterministicFiniteAutomaton;

namespace UltraDES.Synchronization.Examples
{
    /// <summary>The eight devices and eight unit-capacity buffer specifications of the Chapter 6 FMS.</summary>
    /// <remarks>
    /// <para>Source: L. V. R. Alves, PhD thesis, UFMG, 2020, Chapter 6, Figures 27–29.
    /// Odd numbered events are commands, even numbered events are uncontrollable completions.
    /// Each recovery event is uncontrollable and returns its component to marked state 0.
    /// The figures give sixteen distinct labels, although the text reports fifteen. This model
    /// follows the figures. Sections 6.1 and 6.2 use the variant without recovery.</para>
    /// <para>Queiroz and Cury, Modular Control of Composed Systems (2000), provides the modular
    /// control context; the device and buffer transitions here come from Alves, not that paper.</para>
    /// </remarks>
    public sealed class ThesisFms
    {
        private static readonly string[] DeviceNames = { "C1", "C2", "Robot", "Mill", "Lathe", "MM", "C3", "MP" };

        private ThesisFms(bool recovery)
        {
            Plants = Array.AsReadOnly(DeviceNames.Select(name => CreatePlant(name, recovery)).ToArray());
            Specifications = Array.AsReadOnly(Enumerable.Range(1, 8).Select(i => CreateSpecification(i, recovery)).ToArray());
        }

        /// <summary>Gets the devices ordered by the tens digit of their numbered events.</summary>
        public IReadOnlyList<DFA> Plants { get; }

        /// <summary>Gets the eight separate buffer specifications E1 through E8.</summary>
        public IReadOnlyList<DFA> Specifications { get; }

        /// <summary>Gets the first input conveyor.</summary>
        public DFA C1 => Plants[0];

        /// <summary>Gets the second input conveyor.</summary>
        public DFA C2 => Plants[1];

        /// <summary>Gets the five-operation transfer robot.</summary>
        public DFA Robot => Plants[2];

        /// <summary>Gets the milling machine.</summary>
        public DFA Mill => Plants[3];

        /// <summary>Gets the two-operation lathe.</summary>
        public DFA Lathe => Plants[4];

        /// <summary>Gets the assembly machine (MM).</summary>
        public DFA Assembly => Plants[5];

        /// <summary>Gets the bidirectional painting conveyor.</summary>
        public DFA C3 => Plants[6];

        /// <summary>Gets the painting machine (MP).</summary>
        public DFA Painting => Plants[7];

        /// <summary>Builds the components without composing them.</summary>
        /// <param name="includeRecoveryEvents">Include private recovery letters as in Figures 28 and 29.</param>
        /// <returns>The FMS with or without recovery.</returns>
        /// <remarks>Alves (2020), Chapter 6. O(1) time and space for the fixed sixteen automata.</remarks>
        public static ThesisFms Create(bool includeRecoveryEvents = true) => new ThesisFms(includeRecoveryEvents);

        /// <summary>Builds one device, independently of the rest of the system.</summary>
        /// <param name="name">Device name: C1, C2, Robot, Mill, Lathe, MM, C3 or MP.</param>
        /// <param name="includeRecoveryEvents">Include the device's private recovery letter.</param>
        /// <returns>The device with only its idle state marked.</returns>
        /// <remarks>Alves (2020), Figure 28. O(1) time and space for a fixed device.</remarks>
        public static DFA CreatePlant(string name, bool includeRecoveryEvents = true)
        {
            return name switch
            {
                "C1" => Build(name, includeRecoveryEvents, "r1", (0, 11, 1), (1, 12, 0)),
                "C2" => Build(name, includeRecoveryEvents, "r2", (0, 21, 1), (1, 22, 0)),
                "Robot" => Build(name, includeRecoveryEvents, "rr",
                    (0, 31, 1), (1, 32, 0), (0, 33, 2), (2, 34, 0), (0, 35, 3), (3, 36, 0),
                    (0, 37, 4), (4, 38, 0), (0, 39, 5), (5, 30, 0)),
                "Mill" => Build(name, includeRecoveryEvents, "rf", (0, 41, 1), (1, 42, 0)),
                "Lathe" => Build(name, includeRecoveryEvents, "rt", (0, 51, 1), (1, 52, 0), (0, 53, 2), (2, 54, 0)),
                "MM" => Build(name, includeRecoveryEvents, "rm", (0, 61, 1), (1, 63, 2), (1, 65, 3), (2, 64, 0), (3, 66, 0)),
                "C3" => Build(name, includeRecoveryEvents, "r3", (0, 71, 1), (1, 72, 0), (0, 73, 2), (2, 74, 0)),
                "MP" => Build(name, includeRecoveryEvents, "rp", (0, 81, 1), (1, 82, 0)),
                _ => throw new ArgumentException("Unknown FMS device.", nameof(name))
            };
        }

        /// <summary>Builds a unit buffer that distinguishes the possible types of its contents.</summary>
        /// <param name="number">Buffer number, from 1 to 8.</param>
        /// <param name="includeRecoveryEvents">Include the private event that empties the buffer.</param>
        /// <returns>The safety specification with only the empty state marked.</returns>
        /// <remarks>Alves (2020), Figure 29. O(1) time and space for a fixed buffer.</remarks>
        public static DFA CreateSpecification(int number, bool includeRecoveryEvents = true)
        {
            var name = "E" + number;
            var reset = "rB" + number;
            return number switch
            {
                1 => Build(name, includeRecoveryEvents, reset, (0, 12, 1), (1, 31, 0)),
                2 => Build(name, includeRecoveryEvents, reset, (0, 22, 1), (1, 33, 0)),
                3 => Build(name, includeRecoveryEvents, reset, (0, 32, 1), (1, 41, 0), (0, 42, 2), (2, 35, 0)),
                4 => Build(name, includeRecoveryEvents, reset, (0, 54, 1), (1, 39, 0), (0, 52, 2), (2, 37, 0),
                    (0, 34, 3), (3, 51, 0), (3, 53, 0)),
                5 => Build(name, includeRecoveryEvents, reset, (0, 36, 1), (1, 61, 0)),
                6 => Build(name, includeRecoveryEvents, reset, (0, 38, 1), (1, 63, 0)),
                7 => Build(name, includeRecoveryEvents, reset, (0, 30, 1), (1, 71, 0), (0, 74, 2), (2, 65, 0)),
                8 => Build(name, includeRecoveryEvents, reset, (0, 72, 1), (1, 81, 0), (0, 82, 2), (2, 73, 0)),
                _ => throw new ArgumentOutOfRangeException(nameof(number))
            };
        }

        /// <summary>Composes all eight independent device plants without the specifications.</summary>
        /// <returns>The lazy product with 3,456 states.</returns>
        /// <remarks>Alves (2020), Figure 28. O(1) construction for this fixed model; enumerating states costs O(∏ |Qi|).</remarks>
        public DFA ComposePlant() => DFA.ParallelComposition(Plants, false);

        /// <summary>Composes selected specifications with exactly the plants sharing their events.</summary>
        /// <param name="buffers">One or more buffer numbers, 1 through 8. Use 7 and 8 together for the last local problem.</param>
        /// <returns>The reachable local product before supervisor synthesis.</returns>
        /// <remarks>Alves (2020), Chapter 6, local modular decomposition. For d components, m events and
        /// N reachable tuples, reachability costs O(d m N) time and O(d N) space after component indexing.</remarks>
        public DFA ComposeSubsystem(params int[] buffers)
        {
            if (buffers == null) throw new ArgumentNullException(nameof(buffers));
            if (buffers.Length == 0 || buffers.Any(i => i < 1 || i > 8))
                throw new ArgumentException("Select at least one buffer from 1 through 8.", nameof(buffers));
            var specs = buffers.Distinct().Select(i => Specifications[i - 1]).ToArray();
            var events = new HashSet<AbstractEvent>(specs.SelectMany(s => s.Events));
            var devices = Plants.Where(p => p.Events.Any(events.Contains));
            return DFA.ParallelComposition(devices.Concat(specs), false).AccessiblePart;
        }

        /// <summary>Composes all devices and specifications, without synthesizing a supervisor.</summary>
        /// <returns>The reachable constrained plant. This can be much larger than a local product.</returns>
        /// <remarks>Alves (2020), Figures 28–29. Reachability takes O(d m N) time and O(d N) space
        /// for d components, m events and N reachable tuples, potentially exponential in d.</remarks>
        public DFA ComposeSystem() => ComposeSubsystem(1, 2, 3, 4, 5, 6, 7, 8);

        private static DFA Build(string name, bool recovery, string reset, params (int From, int Label, int To)[] arcs)
        {
            var states = Enumerable.Range(0, 1 + arcs.Max(t => Math.Max(t.From, t.To)))
                .Select(i => new State(i.ToString(CultureInfo.InvariantCulture), i == 0 ? Marking.Marked : Marking.Unmarked))
                .ToArray();
            var transitions = arcs.Select(t => new Transition(states[t.From],
                new Event(t.Label.ToString(CultureInfo.InvariantCulture),
                    t.Label % 2 == 1 ? Controllability.Controllable : Controllability.Uncontrollable), states[t.To]));
            var component = new DFA(transitions, states[0], name);
            return recovery ? component.WithRecoveryEvent(new Event(reset, Controllability.Uncontrollable)) : component;
        }
    }
}
