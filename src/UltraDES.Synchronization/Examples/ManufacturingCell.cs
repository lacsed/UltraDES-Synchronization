using System.Globalization;
using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// The manufacturing cell of the TAC case study: k indexing tables, one gantry, one buffer, and one machine.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The plant is the UltraDES parallel composition with <c>removeNoAccessibleStates: false</c>, so every
    /// state tuple is kept and <see cref="DeterministicFiniteAutomaton.TransitionFunction"/> applies. A reset is
    /// read from the whole initial set Q0, not only from the nominal initial state. With one table the plant has
    /// 5 × 4 × 4 × 3 = 240 states and 1605 transitions.
    /// </para>
    /// <para>
    /// Reference: Alves, TAC manuscript, Section VII, and <c>cell.py</c> in the companion code. Controllability is
    /// not in the Python model. Here the forcible commands (rot, push, left, right, abort) together with grip, drop,
    /// and take are controllable; scan, finish, fail, and repair are uncontrollable. Abort is the only unobservable
    /// event. That controllability assignment is a modeling choice for the UltraDES event type.
    /// </para>
    /// </remarks>
    public sealed class ManufacturingCell
    {
        private readonly int _tables;
        private readonly int _slots;
        private readonly Event _abort;
        private readonly Event _left;
        private readonly Event _right;

        private ManufacturingCell(
            int tables,
            int slots,
            DeterministicFiniteAutomaton plant,
            IReadOnlyList<AbstractState> initial,
            IReadOnlyList<AbstractState> secret,
            IReadOnlyList<AbstractState> nonSecret,
            IReadOnlyList<AbstractEvent> forcible,
            IReadOnlyList<AbstractEvent> unobservable,
            IReadOnlyList<AbstractEvent> observable,
            Event abort,
            Event left,
            Event right)
        {
            _tables = tables;
            _slots = slots;
            _abort = abort;
            _left = left;
            _right = right;
            Plant = plant;
            InitialStates = initial;
            Secret = secret;
            NonSecret = nonSecret;
            Forcible = forcible;
            Unobservable = unobservable;
            Observable = observable;
        }

        /// <summary>Gets the composed plant.</summary>
        public DeterministicFiniteAutomaton Plant { get; }

        /// <summary>Gets Q0: buffer empty and the machine idle or busy.</summary>
        public IReadOnlyList<AbstractState> InitialStates { get; }

        /// <summary>Gets the secret initials. The secret is the slot of the first table.</summary>
        public IReadOnlyList<AbstractState> Secret { get; }

        /// <summary>Gets the non-secret initials.</summary>
        public IReadOnlyList<AbstractState> NonSecret { get; }

        /// <summary>Gets the forcible alphabet, in the order Algorithm 1 tries it: rot_i, push_i, then left, right, abort.</summary>
        public IReadOnlyList<AbstractEvent> Forcible { get; }

        /// <summary>Gets the unobservable events. The case study hides only abort.</summary>
        public IReadOnlyList<AbstractEvent> Unobservable { get; }

        /// <summary>Gets every plant event that is not unobservable.</summary>
        public IReadOnlyList<AbstractEvent> Observable { get; }

        /// <summary>
        /// Builds the cell.
        /// </summary>
        /// <param name="tables">Number of indexing tables. Must be at least 1.</param>
        /// <param name="slots">Slots on each table. The case study uses 5.</param>
        /// <param name="secretSlot">Slot of the first table that is secret. The case study uses 2.</param>
        /// <returns>The cell.</returns>
        public static ManufacturingCell Create(int tables = 1, int slots = 5, int secretSlot = 2)
        {
            if (tables < 1) throw new ArgumentOutOfRangeException(nameof(tables));
            if (slots < 2) throw new ArgumentOutOfRangeException(nameof(slots));

            var abort = Command("abort");
            var left = Command("left");
            var right = Command("right");
            var grip = Command("grip");
            var drop = Command("drop");
            var take = Command("take");
            var forcible = new List<AbstractEvent>();
            DeterministicFiniteAutomaton plant = null;
            for (var i = 1; i <= tables; i++)
            {
                var rot = Command("rot" + i.ToString(CultureInfo.InvariantCulture));
                var push = Command("push" + i.ToString(CultureInfo.InvariantCulture));
                forcible.Add(rot);
                forcible.Add(push);
                var table = Table(i, slots, rot, push, Sensor("scan" + i.ToString(CultureInfo.InvariantCulture)), i == 1 ? grip : null);
                plant = plant == null ? table : plant.ParallelCompositionWith(table, false);
            }

            forcible.Add(left);
            forcible.Add(right);
            forcible.Add(abort);
            plant = plant.ParallelCompositionWith(Robot(left, right, grip, drop), false);
            plant = plant.ParallelCompositionWith(Buffer(drop, take), false);
            plant = plant.ParallelCompositionWith(Machine(take, abort), false);

            var initial = new List<AbstractState>();
            var secret = new List<AbstractState>();
            var nonSecret = new List<AbstractState>();
            var secretName = secretSlot.ToString(CultureInfo.InvariantCulture);
            foreach (var state in plant.States)
            {
                var parts = state.S;
                if (parts.Length != tables + 3) continue;
                var bufferEmpty = parts[tables + 1].ToString() == "0";
                var machine = parts[tables + 2].ToString();
                if (!bufferEmpty || (machine != "I" && machine != "B")) continue;
                initial.Add(state);
                if (parts[0].ToString() == secretName) secret.Add(state);
                else nonSecret.Add(state);
            }

            var hidden = new HashSet<AbstractEvent> { abort };
            var observable = new List<AbstractEvent>();
            foreach (var ev in plant.Events)
            {
                if (!hidden.Contains(ev) && !ev.Equals(SynchronousProduct.RetentionEvent))
                    observable.Add(ev);
            }

            return new ManufacturingCell(tables, slots, plant, initial, secret, nonSecret, forcible, new[] { abort }, observable, abort, left, right);
        }

        /// <summary>
        /// Indexing table used by the case study. The rotation letter cycles the pallet and the push letter
        /// sends slot 0 to slot 1 and fixes every other slot. Scan is a self-loop at slot 1. Grip, when requested, is
        /// a self-loop at slot 1.
        /// </summary>
        /// <param name="index">Table number, used in the name.</param>
        /// <param name="slots">Number of slots.</param>
        /// <param name="includeGrip">Whether slot 1 has the shared grip event. Table 1 does; the others do not.</param>
        /// <returns>The table automaton. State names are "0" .. "n-1".</returns>
        public static DeterministicFiniteAutomaton IndexingTable(int index = 1, int slots = 5, bool includeGrip = true)
        {
            var rot = Command("rot" + index.ToString(CultureInfo.InvariantCulture));
            var push = Command("push" + index.ToString(CultureInfo.InvariantCulture));
            var scan = Sensor("scan" + index.ToString(CultureInfo.InvariantCulture));
            var grip = includeGrip ? Command("grip") : null;
            return Table(index, slots, rot, push, scan, grip);
        }

        /// <summary>
        /// Modular reset of the cell: the Černý word of each table on {rot, push}, then left³ on the robot,
        /// then abort from the machine states {I, B}.
        /// </summary>
        /// <returns>The concatenated word. For one table its length is 20 and it resets Q0.</returns>
        /// <remarks>
        /// Reference: Alves, TAC manuscript, the modular-synthesis theorem, and <c>case_study.py</c>.
        /// The machine word is computed only from {I, B}, which is the machine component of Q0.
        /// </remarks>
        public WordSearchResult ModularReset()
        {
            var parts = new List<(DeterministicFiniteAutomaton, IEnumerable<AbstractState>, IEnumerable<AbstractEvent>)>();
            for (var i = 1; i <= _tables; i++)
            {
                var table = IndexingTable(i, _slots, includeGrip: i == 1);
                var letters = new[]
                {
                    (AbstractEvent)Command("rot" + i.ToString(CultureInfo.InvariantCulture)),
                    Command("push" + i.ToString(CultureInfo.InvariantCulture))
                };
                parts.Add((table, table.States, letters));
            }

            var robot = Robot(_left, _right, Command("grip"), Command("drop"));
            parts.Add((robot, robot.States, new[] { (AbstractEvent)_left, _right }));
            var machine = Machine(Command("take"), _abort);
            var idleOrBusy = new List<AbstractState>();
            foreach (var state in machine.States)
            {
                var name = state.ToString();
                if (name == "I" || name == "B") idleOrBusy.Add(state);
            }

            parts.Add((machine, idleOrBusy, new[] { (AbstractEvent)_abort }));
            return OpacityExtensions.ModularResetWord(parts);
        }

        private static DeterministicFiniteAutomaton Table(int index, int slots, Event rot, Event push, Event scan, Event grip)
        {
            var states = Named(slots);
            var transitions = new List<Transition>();
            for (var i = 0; i < slots; i++)
            {
                transitions.Add(new Transition(states[i], rot, states[(i + 1) % slots]));
                transitions.Add(new Transition(states[i], push, states[i == 0 ? 1 : i]));
            }

            if (slots > 1)
            {
                transitions.Add(new Transition(states[1], scan, states[1]));
                if (grip != null)
                    transitions.Add(new Transition(states[1], grip, states[1]));
            }

            return new DeterministicFiniteAutomaton(transitions, states[0], "T" + index.ToString(CultureInfo.InvariantCulture));
        }

        private static DeterministicFiniteAutomaton Robot(Event left, Event right, Event grip, Event drop)
        {
            const int positions = 4;
            var states = Named(positions);
            var transitions = new List<Transition>();
            for (var i = 0; i < positions; i++)
            {
                transitions.Add(new Transition(states[i], left, states[Math.Max(i - 1, 0)]));
                transitions.Add(new Transition(states[i], right, states[Math.Min(i + 1, positions - 1)]));
            }

            transitions.Add(new Transition(states[0], grip, states[0]));
            transitions.Add(new Transition(states[positions - 1], drop, states[positions - 1]));
            return new DeterministicFiniteAutomaton(transitions, states[0], "Robot");
        }

        private static DeterministicFiniteAutomaton Buffer(Event drop, Event take)
        {
            const int levels = 4;
            var states = Named(levels);
            var transitions = new List<Transition>();
            for (var level = 0; level < levels; level++)
            {
                if (level < levels - 1)
                    transitions.Add(new Transition(states[level], drop, states[level + 1]));
                if (level > 0)
                    transitions.Add(new Transition(states[level], take, states[level - 1]));
            }

            return new DeterministicFiniteAutomaton(transitions, states[0], "Buffer");
        }

        private static DeterministicFiniteAutomaton Machine(Event take, Event abort)
        {
            var idle = new State("I");
            var busy = new State("B");
            var down = new State("D");
            var finish = Sensor("finish");
            var fail = Sensor("fail");
            var repair = Sensor("repair");
            var transitions = new[]
            {
                new Transition(idle, take, busy),
                new Transition(busy, finish, idle),
                new Transition(busy, fail, down),
                new Transition(down, repair, idle),
                new Transition(idle, abort, idle),
                new Transition(busy, abort, idle),
                new Transition(down, abort, down)
            };
            return new DeterministicFiniteAutomaton(transitions, idle, "Machine");
        }

        private static Event Command(string name) => new Event(name, Controllability.Controllable);

        private static Event Sensor(string name) => new Event(name, Controllability.Uncontrollable);

        private static State[] Named(int count)
        {
            var states = new State[count];
            for (var i = 0; i < count; i++)
                states[i] = new State(i.ToString(CultureInfo.InvariantCulture));
            return states;
        }
    }
}
