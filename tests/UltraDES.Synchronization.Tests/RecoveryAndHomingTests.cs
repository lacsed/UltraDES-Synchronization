using System.Linq;
using UltraDES;
using UltraDES.Synchronization;
using Xunit;

namespace UltraDES.Synchronization.Tests
{
    public class RecoveryAndHomingTests
    {
        [Fact]
        public void RecoveryEventResetsToTheInitialState()
        {
            var idle = new State("idle", Marking.Marked);
            var busy = new State("busy");
            var start = new Event("start", Controllability.Controllable);
            var plant = new DeterministicFiniteAutomaton(new[] { new Transition(idle, start, busy) }, idle, "plant");
            Assert.Null(plant.ShortestResetToInitialState());

            var recovery = new Event("r", Controllability.Uncontrollable);
            var reset = plant.WithRecoveryEvent(recovery);
            Assert.Equal(new[] { "r" }, reset.ShortestResetToInitialState().Select(ev => ev.ToString()).ToArray());
            Assert.True(reset.IsRecoveryPermutationReset(new[] { recovery }, new[] { recovery }));
            Assert.False(reset.IsNonblockingIgnoringEvents(new[] { recovery }));

            var done = new State("done", Marking.Marked);
            var marked = new DeterministicFiniteAutomaton(
                new[] { new Transition(idle, start, done) },
                idle,
                "marked");
            Assert.True(marked.IsNonblockingIgnoringEvents(System.Array.Empty<AbstractEvent>()));
        }

        [Fact]
        public void PrivateRecoveryEventsResetTheFullProduct()
        {
            var a0 = new State("a0", Marking.Marked);
            var a1 = new State("a1");
            var b0 = new State("b0", Marking.Marked);
            var b1 = new State("b1");
            var x = new Event("x", Controllability.Controllable);
            var y = new Event("y", Controllability.Controllable);
            var r1 = new Event("r1", Controllability.Uncontrollable);
            var r2 = new Event("r2", Controllability.Uncontrollable);
            var first = new DeterministicFiniteAutomaton(new[] { new Transition(a0, x, a1), new Transition(a1, x, a1) }, a0, "M1")
                .WithRecoveryEvent(r1);
            var second = new DeterministicFiniteAutomaton(new[] { new Transition(b0, y, b1) }, b0, "M2")
                .WithRecoveryEvent(r2);
            var product = SynchronousProduct.Compose(first, second);
            Assert.Equal(4, product.Size);
            Assert.True(product.IsRecoveryPermutationReset(new[] { r1, r2 }, new[] { r1, r2 }));
            Assert.True(product.IsRecoveryPermutationReset(new[] { r2, r1 }, new[] { r1, r2 }));
            Assert.Equal(2, product.ShortestResetToInitialState().Count);
        }

        [Fact]
        public void MooreAndMealyExperiments()
        {
            var q0 = new State("0");
            var q1 = new State("1");
            var q2 = new State("2");
            var a = new Event("a", Controllability.Controllable);
            var automaton = new DeterministicFiniteAutomaton(
                new[]
                {
                    new Transition(q0, a, q0),
                    new Transition(q1, a, q2),
                    new Transition(q2, a, q2)
                },
                q0,
                "moore");
            string Moore(AbstractState state) => state.ToString() == "2" ? "1" : "0";
            Assert.Equal(new[] { "a" }, automaton.ShortestMooreDistinguishingWord(Moore).Select(ev => ev.ToString()).ToArray());
            Assert.Equal(new[] { "a" }, automaton.ShortestMooreHomingWord(Moore).Select(ev => ev.ToString()).ToArray());

            var left = new State("L");
            var right = new State("R");
            var sink = new State("S");
            var merge = new DeterministicFiniteAutomaton(
                new[]
                {
                    new Transition(left, a, sink),
                    new Transition(right, a, sink),
                    new Transition(sink, a, sink)
                },
                left,
                "merge");
            Assert.Null(merge.ShortestMooreDistinguishingWord(state => "0"));
            Assert.Equal(new[] { "a" }, merge.ShortestMooreHomingWord(state => "0").Select(ev => ev.ToString()).ToArray());

            string Mealy(AbstractState state, AbstractEvent ev) => state.ToString();
            Assert.Equal(new[] { "a" }, automaton.ShortestMealyDistinguishingWord(Mealy).Select(ev => ev.ToString()).ToArray());
            Assert.Equal(new[] { "a" }, automaton.ShortestMealyHomingWord(Mealy).Select(ev => ev.ToString()).ToArray());
        }
    }
}
