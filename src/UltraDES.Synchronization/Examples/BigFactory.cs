using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// The modified big factory of ACC 2021, Section IV: two machines feed a buffer of capacity 2
    /// that a third machine empties. Each machine and the buffer has an uncontrollable reset.
    /// </summary>
    /// <remarks>
    /// Reference: L. V. R. Alves and P. N. Pena, "On the Reduction and Localization of Synchronizing
    /// Supervisors", American Control Conference, 2021. The published supervisor has 16 states and
    /// 100 transitions; the reduced supervisor has 8 states and 48 transitions; the localized
    /// supervisors have 5, 5 and 3 states.
    /// </remarks>
    public sealed class BigFactory
    {
        private BigFactory(
            DeterministicFiniteAutomaton machine1,
            DeterministicFiniteAutomaton machine2,
            DeterministicFiniteAutomaton machine3,
            DeterministicFiniteAutomaton buffer,
            AbstractEvent reset1,
            AbstractEvent reset2,
            AbstractEvent reset3,
            AbstractEvent resetBuffer)
        {
            Machine1 = machine1;
            Machine2 = machine2;
            Machine3 = machine3;
            Buffer = buffer;
            Reset1 = reset1;
            Reset2 = reset2;
            Reset3 = reset3;
            ResetBuffer = resetBuffer;
        }

        /// <summary>Gets machine M1.</summary>
        public DeterministicFiniteAutomaton Machine1 { get; }

        /// <summary>Gets machine M2.</summary>
        public DeterministicFiniteAutomaton Machine2 { get; }

        /// <summary>Gets machine M3, which empties the buffer.</summary>
        public DeterministicFiniteAutomaton Machine3 { get; }

        /// <summary>Gets the capacity-2 buffer specification.</summary>
        public DeterministicFiniteAutomaton Buffer { get; }

        /// <summary>Gets the reset of M1.</summary>
        public AbstractEvent Reset1 { get; }

        /// <summary>Gets the reset of M2.</summary>
        public AbstractEvent Reset2 { get; }

        /// <summary>Gets the reset of M3.</summary>
        public AbstractEvent Reset3 { get; }

        /// <summary>Gets the reset that empties the buffer.</summary>
        public AbstractEvent ResetBuffer { get; }

        /// <summary>Gets the four reset events, in the order r1, r2, r3, rB of the published word.</summary>
        public IReadOnlyList<AbstractEvent> Resets => new[] { Reset1, Reset2, Reset3, ResetBuffer };

        /// <summary>Builds the plants and the buffer of Figure 3.</summary>
        /// <returns>The factory.</returns>
        public static BigFactory Create()
        {
            var start1 = Command("a1");
            var start2 = Command("a2");
            var start3 = Command("a3");
            var finish1 = Sensor("b1");
            var finish2 = Sensor("b2");
            var finish3 = Sensor("b3");
            var reset1 = Sensor("r1");
            var reset2 = Sensor("r2");
            var reset3 = Sensor("r3");
            var resetBuffer = Sensor("rB");
            return new BigFactory(
                Machine(start1, finish1, "M1").WithRecoveryEvent(reset1),
                Machine(start2, finish2, "M2").WithRecoveryEvent(reset2),
                Machine(start3, finish3, "M3").WithRecoveryEvent(reset3),
                CapacityBuffer(finish1, finish2, start3).WithRecoveryEvent(resetBuffer),
                reset1,
                reset2,
                reset3,
                resetBuffer);
        }

        /// <summary>
        /// Synthesizes the monolithic supervisor with UltraDES. Recovery events are already
        /// uncontrollable, which is the synthesis used for the published counts.
        /// </summary>
        /// <returns>The supervisor.</returns>
        public DeterministicFiniteAutomaton Synthesize()
        {
            return DeterministicFiniteAutomaton.MonolithicSupervisor(
                new[] { Machine1, Machine2, Machine3 },
                new[] { Buffer });
        }

        private static DeterministicFiniteAutomaton Machine(Event start, Event finish, string name)
        {
            var idle = new State("0", Marking.Marked);
            var busy = new State("1");
            return new DeterministicFiniteAutomaton(
                new[] { new Transition(idle, start, busy), new Transition(busy, finish, idle) },
                idle,
                name);
        }

        private static DeterministicFiniteAutomaton CapacityBuffer(Event deposit1, Event deposit2, Event withdraw)
        {
            var empty = new State("0", Marking.Marked);
            var one = new State("1");
            var two = new State("2");
            return new DeterministicFiniteAutomaton(
                new[]
                {
                    new Transition(empty, deposit1, one),
                    new Transition(empty, deposit2, one),
                    new Transition(one, deposit1, two),
                    new Transition(one, deposit2, two),
                    new Transition(one, withdraw, empty),
                    new Transition(two, withdraw, one)
                },
                empty,
                "B");
        }

        private static Event Command(string name) => new Event(name, Controllability.Controllable);

        private static Event Sensor(string name) => new Event(name, Controllability.Uncontrollable);
    }
}
