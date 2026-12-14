using System.Linq;
using UltraDES;
using UltraDES.Synchronization;
using Xunit;

namespace UltraDES.Synchronization.Tests
{
    public class OpacityGoldenTests
    {
        private static readonly ManufacturingCell Cell = ManufacturingCell.Create();

        [Fact]
        public void IndexingTableMatchesTheCompanionChecks()
        {
            var table = ManufacturingCell.IndexingTable(includeGrip: false);
            var secret = new[] { State(table, "2") };
            var nonSecret = new[] { State(table, "0"), State(table, "1"), State(table, "3"), State(table, "4") };
            var forcible = new[] { Event(table, "rot1"), Event(table, "push1") };
            var all = new[] { Event(table, "rot1"), Event(table, "push1"), Event(table, "scan1") };
            var rotHidden = new[] { Event(table, "push1"), Event(table, "scan1") };
            var onlyScan = new[] { Event(table, "scan1") };

            Assert.False(table.IsInitialStateOpaque(secret, nonSecret, all).Included);
            Assert.Equal(new[] { "rot1", "rot1", "rot1", "push1" }, Names(table.SynthesizeOpacityReset(secret, nonSecret, forcible, OpacityGoal.Public, all).Word));
            Assert.Equal(new[] { "rot1", "rot1", "rot1", "push1" }, Names(table.SynthesizeOpacityReset(secret, nonSecret, forcible, OpacityGoal.Inclusion).Word));
            Assert.Equal(CernyPushRot(), Names(table.SynthesizeOpacityReset(secret, nonSecret, forcible, OpacityGoal.Synchronization).Word));

            var hidden = table.SynthesizeOpacityReset(secret, nonSecret, forcible, OpacityGoal.Public, rotHidden);
            Assert.True(table.IsInitialStateOpaque(secret, nonSecret, rotHidden).Included);
            Assert.Empty(hidden.Word);
            Assert.Equal(1, hidden.Nodes);
            Assert.Equal(new[] { "rot1", "rot1", "rot1", "push1" }, Names(table.SynthesizeOpacityReset(secret, nonSecret, forcible, OpacityGoal.Inclusion).Word));

            var scan = table.SynthesizeOpacityReset(secret, nonSecret, forcible, OpacityGoal.Public, onlyScan);
            Assert.True(table.IsInitialStateOpaque(secret, nonSecret, onlyScan).Included);
            Assert.Empty(scan.Word);
        }

        [Fact]
        public void AnonymityOnTheTableMatchesTheCompanion()
        {
            var table = ManufacturingCell.IndexingTable(includeGrip: false);
            var secret = new[] { State(table, "2") };
            var nonSecret = new[] { State(table, "0"), State(table, "1"), State(table, "3"), State(table, "4") };
            var forcible = new[] { Event(table, "rot1"), Event(table, "push1") };
            var expected = new[]
            {
                new[] { "rot1", "rot1", "rot1", "push1" },
                new[] { "push1", "rot1", "rot1", "rot1", "rot1", "push1" },
                RepeatPushRot(2),
                RepeatPushRot(3)
            };
            var nodes = new[] { 13, 43, 240, 505 };
            for (var k = 1; k <= 4; k++)
            {
                var result = table.ShortestAnonymousWord(secret, nonSecret, forcible, k);
                Assert.Equal(expected[k - 1], Names(result.Word));
                Assert.Equal(nodes[k - 1], result.Nodes);
            }
        }

        [Fact]
        public void CellHasTheCaseStudySize()
        {
            Assert.Equal(240, Cell.Plant.Size);
            Assert.Equal(1605, Cell.Plant.Transitions.Count());
            Assert.Equal(40, Cell.InitialStates.Count);
            Assert.Equal(8, Cell.Secret.Count);
            Assert.Equal(32, Cell.NonSecret.Count);
            var reached = new HashSet<AbstractState>(Cell.InitialStates);
            var stack = new List<AbstractState>(Cell.InitialStates);
            var step = Cell.Plant.TransitionFunction;
            for (var i = 0; i < stack.Count; i++)
            {
                foreach (var ev in Cell.Plant.Events)
                {
                    var next = step(stack[i], ev);
                    if (next.IsSome && reached.Add(next.Value))
                        stack.Add(next.Value);
                }
            }

            Assert.Equal(240, reached.Count);
        }

        [Fact]
        public void CellWordsNodesAndSafetyMatchTheCompanion()
        {
            var plant = Cell.Plant;
            var opaque = plant.IsInitialStateOpaque(Cell.Secret, Cell.NonSecret, Cell.Observable);
            Assert.False(opaque.Included);
            Assert.Equal(new[] { "rot1", "rot1", "rot1", "rot1", "grip" }, Names(opaque.Counterexample));

            var inclusion = plant.SynthesizeOpacityReset(Cell.Secret, Cell.NonSecret, Cell.Forcible, OpacityGoal.Inclusion);
            var exact = plant.SynthesizeOpacityReset(Cell.Secret, Cell.NonSecret, Cell.Forcible, OpacityGoal.Public, Cell.Observable);
            var sync = plant.SynthesizeOpacityReset(Cell.Secret, Cell.NonSecret, Cell.Forcible, OpacityGoal.Synchronization);
            var strong = plant.SynthesizeOpacityReset(Cell.Secret, Cell.NonSecret, Cell.Forcible, OpacityGoal.Public, plant.Events);

            Assert.Equal(new[] { "rot1", "rot1", "rot1", "push1" }, Names(inclusion.Word));
            Assert.Equal(47, inclusion.Nodes);
            Assert.Equal(Names(inclusion.Word), Names(exact.Word));
            Assert.Equal(47, exact.Nodes);
            Assert.Equal(ModularWord(), Names(sync.Word));
            Assert.Equal(2789, sync.Nodes);
            Assert.Equal(20, sync.Word.Count);
            Assert.Equal(Names(inclusion.Word), Names(strong.Word));
            Assert.Equal(47, strong.Nodes);

            foreach (var word in new[] { inclusion.Word, sync.Word })
            {
                Assert.True(plant.IsAdmissible(word, Cell.InitialStates));
                Assert.True(plant.IsPubliclySafe(word, Cell.Secret, Cell.NonSecret, Cell.Observable));
                Assert.True(plant.IsPrivatelySafe(word, Cell.InitialStates, Cell.NonSecret, Cell.Observable));
                Assert.True(plant.IsPubliclySafe(word, Cell.Secret, Cell.NonSecret, plant.Events));
            }

            Assert.Equal(32, plant.Image(inclusion.Word, Cell.InitialStates).Count);
            Assert.Single(plant.Image(sync.Word, Cell.InitialStates));
            Assert.True(plant.SatisfiesContainment(inclusion.Word, Cell.Secret, Cell.NonSecret));

            var modular = Cell.ModularReset();
            Assert.Equal(ModularWord(), Names(modular.Word));
            Assert.Single(plant.Image(modular.Word, Cell.InitialStates));
            Assert.Equal(16, Names(modular.Word).TakeWhile((name, index) => index < 16).Count(name => name == "push1" || name == "rot1"));
        }

        [Fact]
        public void CellEstimatesMatchTheCompanion()
        {
            var inclusion = Cell.Plant.SynthesizeOpacityReset(Cell.Secret, Cell.NonSecret, Cell.Forcible, OpacityGoal.Inclusion);
            var sync = Cell.Plant.SynthesizeOpacityReset(Cell.Secret, Cell.NonSecret, Cell.Forcible, OpacityGoal.Synchronization);
            var inclusionLoop = Cell.Plant.ForcedPrefix(inclusion.Word);
            var syncLoop = Cell.Plant.ForcedPrefix(sync.Word);
            var inclusionEstimate = OpacityExtensions.MinimumInitialEstimate(inclusionLoop.Automaton, inclusionLoop.InitialOf, Cell.InitialStates, Cell.Secret, Cell.Observable);
            var syncEstimate = OpacityExtensions.MinimumInitialEstimate(syncLoop.Automaton, syncLoop.InitialOf, Cell.InitialStates, Cell.Secret, Cell.Observable);

            Assert.Equal(2, inclusionEstimate.Total);
            Assert.Equal(1, inclusionEstimate.NonSecret);
            Assert.Equal(177194, inclusionEstimate.EstimatorStates);
            Assert.Equal(40, syncEstimate.Total);
            Assert.Equal(32, syncEstimate.NonSecret);
            Assert.Equal(260, syncEstimate.EstimatorStates);
        }

        [Fact]
        public void PrefixInsertionAndFreshResetMatchTheCompanion()
        {
            var word = new[] { "rot1", "rot1", "rot1", "push1" }.Select(name => Event(Cell.Plant, name)).ToArray();
            var prefix = Cell.Plant.PrefixOutputInsertion(word);
            var leaked = OpacityExtensions.ProjectedInclusion(
                prefix.Automaton,
                Cell.InitialStates.Select(state => prefix.InitialOf[state]),
                Cell.Plant,
                Cell.NonSecret,
                Cell.Observable);
            Assert.False(Cell.Plant.IsInitialStateOpaque(Cell.Secret, Cell.NonSecret, Cell.Observable).Included);
            Assert.False(leaked.Included);
            Assert.Equal(new[] { "rot1", "rot1", "rot1", "push1", "rot1", "grip" }, Names(leaked.Counterexample));

            var target = Cell.Plant.States.Single(state => state.ToString() == "1|0|0|I");
            var reset = new Event("r", Controllability.Uncontrollable);
            var augmented = Cell.Plant.WithRecoveryEvent(reset, target);
            var loop = augmented.ForcedPrefix(new[] { reset }, Cell.Plant);
            var withResetObserved = Cell.Observable.Concat(new[] { reset }).ToArray();
            Assert.False(OpacityExtensions.ProjectedInclusion(
                loop.Automaton,
                Cell.InitialStates.Select(state => loop.InitialOf[state]),
                Cell.Plant,
                Cell.NonSecret,
                withResetObserved).Included);
            Assert.True(OpacityExtensions.ProjectedInclusion(
                loop.Automaton,
                Cell.Secret.Select(state => loop.InitialOf[state]),
                loop.Automaton,
                Cell.NonSecret.Select(state => loop.InitialOf[state]),
                Cell.Observable).Included);
            Assert.True(OpacityExtensions.ProjectedInclusion(
                loop.Automaton,
                Cell.InitialStates.Select(state => loop.InitialOf[state]),
                Cell.Plant,
                Cell.NonSecret,
                Cell.Observable).Included);
        }

        [Fact]
        public void MergeResetsToTheNominalStateAndKeepsThePlant()
        {
            var idle = new State("idle");
            var busy = new State("busy");
            var down = new State("down");
            var start = new Event("start", Controllability.Controllable);
            var finish = new Event("finish", Controllability.Uncontrollable);
            var plant = new DeterministicFiniteAutomaton(
                new[]
                {
                    new Transition(idle, start, busy),
                    new Transition(busy, finish, idle),
                    new Transition(down, finish, idle)
                },
                idle,
                "job");
            var a = new Event("a", Controllability.Controllable);
            var b = new Event("b", Controllability.Controllable);
            var merged = plant.MergeWithCerny(idle, a, b);
            var word = AutomatonFamilies.CernyWord(3, a, b);
            Assert.Equal(4, word.Count);
            Assert.Equal(new[] { "idle" }, merged.Automaton.Image(word).Select(state => state.ToString()).ToArray());
            Assert.Equal(new[] { "busy" }, plant.Image(new[] { start }, new[] { idle }).Select(state => state.ToString()).ToArray());
            Assert.Equal(new[] { "busy" }, merged.Automaton.Image(new[] { start }, new[] { idle }).Select(state => state.ToString()).ToArray());
            Assert.True(merged.Automaton.IsPubliclySafe(word, new[] { busy }, new[] { idle, down }, merged.Automaton.Events));
        }

        [Fact]
        public void TableAnonymityKeepsThePromisedMarginOnTheCell()
        {
            var table = ManufacturingCell.IndexingTable(includeGrip: false);
            var secret = new[] { State(table, "2") };
            var nonSecret = new[] { State(table, "0"), State(table, "1"), State(table, "3"), State(table, "4") };
            var forcible = new[] { Event(table, "rot1"), Event(table, "push1") };
            var word = table.ShortestAnonymousWord(secret, nonSecret, forcible, 2).Word;
            var lifted = word.Select(ev => Event(Cell.Plant, ev.ToString())).ToArray();
            var loop = Cell.Plant.ForcedPrefix(lifted);
            var estimate = OpacityExtensions.MinimumInitialEstimate(loop.Automaton, loop.InitialOf, Cell.InitialStates, Cell.Secret, Cell.Observable);
            Assert.Equal(3, estimate.Total);
            Assert.Equal(2, estimate.NonSecret);
        }

        private static string[] CernyPushRot()
        {
            return new[]
            {
                "push1", "rot1", "rot1", "rot1", "rot1",
                "push1", "rot1", "rot1", "rot1", "rot1",
                "push1", "rot1", "rot1", "rot1", "rot1",
                "push1"
            };
        }

        private static string[] ModularWord()
        {
            var word = new System.Collections.Generic.List<string>(CernyPushRot());
            word.AddRange(new[] { "left", "left", "left", "abort" });
            return word.ToArray();
        }

        private static string[] RepeatPushRot(int blocks)
        {
            var word = new System.Collections.Generic.List<string>();
            for (var i = 0; i < blocks; i++)
            {
                word.Add("push1");
                word.Add("rot1");
                word.Add("rot1");
                word.Add("rot1");
                word.Add("rot1");
            }

            word.Add("push1");
            return word.ToArray();
        }

        private static AbstractState State(DeterministicFiniteAutomaton automaton, string name)
        {
            return automaton.States.Single(state => state.ToString() == name);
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
