using System.Linq;
using UltraDES;
using UltraDES.Synchronization;
using Xunit;

namespace UltraDES.Synchronization.Tests
{
    public class ThesisTests
    {
        [Fact]
        public void Example31_ResetToTheInitialStateIsC()
        {
            var q0 = new State("0", Marking.Marked);
            var q1 = new State("1");
            var a = new Event("a", Controllability.Controllable);
            var b = new Event("b", Controllability.Controllable);
            var c = new Event("c", Controllability.Uncontrollable);
            var automaton = new DeterministicFiniteAutomaton(
                new[]
                {
                    new Transition(q0, a, q1),
                    new Transition(q1, b, q0),
                    new Transition(q0, c, q0),
                    new Transition(q1, c, q0)
                },
                q0,
                "A");

            Assert.Equal(new[] { "c" }, Names(automaton.ShortestResetToInitialState()));
            Assert.Equal(new[] { "c" }, Names(automaton.ShortestUncontrollableResetToInitialState()));
        }

        [Fact]
        public void Example34_RitProductResetsOnTheExternalFinishEvents()
        {
            var first = Stage("1");
            var second = Stage("2");
            var product = SynchronizingSupervision.ProductResetToInitialStates(first, second);
            Assert.True(product.Found);
            Assert.Equal(2, product.Word.Count);
            var names = Names(product.Word);
            Assert.True(
                (names[0] == "Eb1" && names[1] == "Eb2") || (names[0] == "Eb2" && names[1] == "Eb1"),
                string.Join(" ", names));
        }

        [Fact]
        public void Example54_LetterBResynchronizesTheLegacyPair()
        {
            var (first, second, alphabet) = LegacyPair();
            var completedFirst = first.CompleteWithSelfLoops(alphabet);
            var completedSecond = second.CompleteWithSelfLoops(alphabet);
            var system = SynchronousProduct.Compose(completedFirst, completedSecond, "T");
            var safe = system.States.Where(state => state.ToString() != "2|2" && state.ToString() != "4|2").ToList();
            var word = system.ResynchronizationWord(safe, alphabet);
            Assert.True(word.Found);
            Assert.Equal(new[] { "b" }, Names(word.Word));
            var image = system.Image(word.Word);
            Assert.All(image, state => Assert.Contains(state.ToString(), new[] { "1|2", "3|2" }));
        }

        [Fact]
        public void Example58_Algorithm2ReturnsAb()
        {
            var automaton = PowersetExample();
            var letters = new[]
            {
                Event(automaton, "a"),
                Event(automaton, "b"),
                Event(automaton, "c")
            };
            var word = automaton.SynchronizationWord(letters);
            Assert.Equal(new[] { "a", "b" }, Names(word.Word));
            Assert.Equal(new[] { "3" }, automaton.Image(word.Word).Select(state => state.ToString()).ToArray());
            Assert.Equal(new[] { "1" }, automaton.Image(new[] { Event(automaton, "b"), Event(automaton, "c") }).Select(state => state.ToString()));
            Assert.Equal(new[] { "2" }, automaton.Image(new[] { Event(automaton, "c"), Event(automaton, "a") }).Select(state => state.ToString()));
        }

        [Fact]
        public void Example59_ClosedLoopWordResetsToTheInitialState()
        {
            var automaton = SmallFactoryClosedLoop();
            var word = new[] { "b2", "b1", "a2", "b2" }.Select(name => Event(automaton, name)).ToArray();
            Assert.Equal(new[] { "11" }, automaton.Image(word).Select(state => state.ToString()).ToArray());
            var found = automaton.SynchronizationWord(null, automaton.InitialState, useHeuristic: false);
            Assert.True(found.Found);
            Assert.Equal(new[] { "11" }, automaton.Image(found.Word).Select(state => state.ToString()).ToArray());
        }

        [Fact]
        public void ExtendedSmallFactory_RecoverySupervisorMatchesTheThesisCounts()
        {
            Event C(string name) => new Event(name, Controllability.Controllable);
            Event U(string name) => new Event(name, Controllability.Uncontrollable);
            var a1 = C("a1");
            var a2 = C("a2");
            var a3 = C("a3");
            var b1 = U("b1");
            var b2 = U("b2");
            var b3 = U("b3");
            var r1 = U("r1");
            var r2 = U("r2");
            var r3 = U("r3");
            var rb1 = U("rB1");
            var rb2 = U("rB2");
            var m1 = Machine(a1, b1).WithRecoveryEvent(r1);
            var m2 = Machine(a2, b2).WithRecoveryEvent(r2);
            var m3 = Machine(a3, b3).WithRecoveryEvent(r3);
            var e1 = Buffer(b1, a2).WithRecoveryEvent(rb1);
            var e2 = Buffer(b2, a3).WithRecoveryEvent(rb2);
            var recovery = new AbstractEvent[] { r1, r2, r3, rb1, rb2 };
            var supervisor = RecoverySupervision.Monolithic(new[] { m1, m2, m3 }, new[] { e1, e2 }, recovery);
            Assert.NotNull(supervisor);
            Assert.Equal(18, supervisor.Size);
            Assert.Equal(122, supervisor.Transitions.Count());
            Assert.Equal(90, supervisor.Transitions.Count(transition => recovery.Contains(transition.Trigger)));
            Assert.NotNull(supervisor.ShortestResetToInitialState());
            Assert.True(supervisor.IsControllableWithRecovery(m1, m2, m3));
            Assert.True(supervisor.IsNonblockingIgnoringEvents(recovery));

            var locals = RecoverySupervision.LocalModular(new[] { m1, m2, m3 }, new[] { e1, e2 }, recovery);
            Assert.Equal(2, locals.Count);
            Assert.True(RecoverySupervision.AreNonconflictingIgnoringRecovery(locals, recovery));
            Assert.All(locals, local => Assert.NotNull(local.ShortestResetToInitialState()));
        }

        private static DeterministicFiniteAutomaton Machine(Event start, Event finish)
        {
            var idle = new State("I", Marking.Marked);
            var busy = new State("W");
            return new DeterministicFiniteAutomaton(
                new[] { new Transition(idle, start, busy), new Transition(busy, finish, idle) },
                idle,
                start.ToString());
        }

        private static DeterministicFiniteAutomaton Buffer(Event deposit, Event withdraw)
        {
            var empty = new State("E", Marking.Marked);
            var full = new State("F");
            return new DeterministicFiniteAutomaton(
                new[] { new Transition(empty, deposit, full), new Transition(full, withdraw, empty) },
                empty,
                "B");
        }

        private static DeterministicFiniteAutomaton Stage(string index)
        {
            var idle = new State("0", Marking.Marked);
            var busy = new State("1");
            var startInternal = new Event("Ia" + index, Controllability.Controllable);
            var startExternal = new Event("Ea" + index, Controllability.Uncontrollable);
            var finishInternal = new Event("Ib" + index, Controllability.Uncontrollable);
            var finishExternal = new Event("Eb" + index, Controllability.Uncontrollable);
            return new DeterministicFiniteAutomaton(
                new[]
                {
                    new Transition(idle, startInternal, busy),
                    new Transition(idle, startExternal, busy),
                    new Transition(busy, finishInternal, idle),
                    new Transition(busy, finishExternal, idle),
                    new Transition(idle, finishExternal, idle),
                    new Transition(busy, startExternal, busy)
                },
                idle,
                "T" + index);
        }

        private static (DeterministicFiniteAutomaton First, DeterministicFiniteAutomaton Second, AbstractEvent[] Alphabet) LegacyPair()
        {
            Event Ev(string name) => new Event(name, Controllability.Controllable);
            var a = Ev("a");
            var b = Ev("b");
            var c = Ev("c");
            var d = Ev("d");
            State S(string name) => new State(name, name == "1" ? Marking.Marked : Marking.Unmarked);
            var g1 = new[] { S("1"), S("2"), S("3"), S("4") };
            var first = new DeterministicFiniteAutomaton(
                new[]
                {
                    new Transition(g1[0], a, g1[1]),
                    new Transition(g1[0], c, g1[2]),
                    new Transition(g1[1], b, g1[0]),
                    new Transition(g1[1], c, g1[3]),
                    new Transition(g1[2], a, g1[3]),
                    new Transition(g1[2], d, g1[0]),
                    new Transition(g1[3], b, g1[2]),
                    new Transition(g1[3], d, g1[1])
                },
                g1[0],
                "G1");
            var g2 = new[] { S("1"), S("2") };
            var second = new DeterministicFiniteAutomaton(
                new[]
                {
                    new Transition(g2[0], b, g2[1]),
                    new Transition(g2[1], c, g2[0]),
                    new Transition(g2[0], a, g2[0])
                },
                g2[0],
                "G2");
            return (first, second, new AbstractEvent[] { a, b, c, d });
        }

        private static DeterministicFiniteAutomaton PowersetExample()
        {
            var q1 = new State("1", Marking.Marked);
            var q2 = new State("2");
            var q3 = new State("3");
            var a = new Event("a", Controllability.Controllable);
            var b = new Event("b", Controllability.Controllable);
            var c = new Event("c", Controllability.Controllable);
            return new DeterministicFiniteAutomaton(
                new[]
                {
                    new Transition(q1, a, q2),
                    new Transition(q1, b, q1),
                    new Transition(q1, c, q1),
                    new Transition(q2, a, q2),
                    new Transition(q2, b, q3),
                    new Transition(q2, c, q2),
                    new Transition(q3, a, q3),
                    new Transition(q3, b, q3),
                    new Transition(q3, c, q1)
                },
                q1,
                "A");
        }

        private static DeterministicFiniteAutomaton SmallFactoryClosedLoop()
        {
            var names = new[] { "11", "21", "31", "12", "41", "32" };
            var states = names.Select(name => new State(name, name == "11" ? Marking.Marked : Marking.Unmarked)).ToArray();
            State At(string name) => states.Single(state => state.ToString() == name);
            Event Ev(string name) => new Event(name, name.StartsWith("a") ? Controllability.Controllable : Controllability.Uncontrollable);
            var a1 = Ev("a1");
            var b1 = Ev("b1");
            var a2 = Ev("a2");
            var b2 = Ev("b2");
            Transition Self(string name, Event ev) => new Transition(At(name), ev, At(name));
            return new DeterministicFiniteAutomaton(
                new[]
                {
                    new Transition(At("11"), a1, At("21")),
                    new Transition(At("21"), b1, At("12")),
                    new Transition(At("12"), a2, At("31")),
                    new Transition(At("31"), b2, At("11")),
                    new Transition(At("31"), a1, At("41")),
                    new Transition(At("41"), b1, At("32")),
                    new Transition(At("32"), b2, At("12")),
                    new Transition(At("41"), b2, At("11")),
                    Self("11", a2), Self("11", b1), Self("11", b2),
                    Self("21", a1), Self("21", a2), Self("21", b2),
                    Self("12", a1), Self("12", b1), Self("12", b2),
                    Self("31", a2), Self("31", b1),
                    Self("41", a1), Self("41", a2),
                    Self("32", a1), Self("32", a2), Self("32", b1)
                },
                At("11"),
                "KC");
        }

        private static AbstractEvent Event(DeterministicFiniteAutomaton automaton, string name)
        {
            return automaton.Events.Single(ev => ev.ToString() == name);
        }

        private static string[] Names(System.Collections.Generic.IEnumerable<AbstractEvent> word)
        {
            return word.Select(ev => ev.ToString()).ToArray();
        }
    }
}
