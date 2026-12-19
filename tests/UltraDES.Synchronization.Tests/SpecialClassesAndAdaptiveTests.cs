using System.Globalization;
using UltraDES;
using Xunit;

namespace UltraDES.Synchronization.Tests
{
    /// <summary>Regression tests for special reset bounds and adaptive identification.</summary>
    public class SpecialClassesAndAdaptiveTests
    {
        /// <summary>Checks fixed points, generator cycles and a cycle created only by composition.</summary>
        /// <remarks>Schützenberger (1965); constant-size examples.</remarks>
        [Fact]
        public void AperiodicityChecksProductsAndHonorsTheExactBudget()
        {
            var counter = Machine([1, 2, 2]);
            Assert.True(counter.IsAperiodic(3));
            var failure = Assert.Throws<SynchronizationBudgetException>(() => counter.IsAperiodic(2));
            Assert.Equal(2, failure.Budget);
            Assert.Throws<ArgumentOutOfRangeException>(() => counter.IsAperiodic(0));
            Assert.True(Machine([0, 1, 2]).IsAperiodic(1));
            Assert.False(AutomatonFamilies.Cerny(5).IsAperiodic());
            Assert.False(Machine([1, 2, 0]).IsAperiodic());
            Assert.True(Machine([0, 2, 2]).IsAperiodic());
            Assert.True(Machine([1, 1, 0]).IsAperiodic());
            Assert.False(Machine([0, 2, 2], [1, 1, 0]).IsAperiodic());
        }

        /// <summary>Checks transient states, multiple sinks and repeated nontrivial quotients.</summary>
        /// <remarks>Trahtman (2007); O(n³) reset work per binary machine.</remarks>
        [Fact]
        public void AperiodicResetRoutesIntoTheSinkAndLiftsQuotients()
        {
            var split = Machine([1, 1, 2], [2, 1, 2]);
            Assert.True(split.IsAperiodic());
            Assert.Equal(SearchStatus.NotFound, split.AperiodicResetWord().Status);
            var transient = Machine([1, 2, 3, 4, 4], [0, 1, 2, 2, 3]);
            Assert.True(transient.IsAperiodic());
            CheckReset(transient, transient.AperiodicResetWord(), 10);

            // Appending bits overwrites the register. Each quotient forgets one bit.
            for (var n = 2; n <= 64; n *= 2)
            {
                var states = Enumerable.Range(0, n);
                var register = Machine(states.Select(q => 2 * q % n).ToArray(),
                    states.Select(q => (2 * q + 1) % n).ToArray());
                Assert.True(register.IsAperiodic());
                CheckReset(register, register.AperiodicResetWord(), n * (n - 1) / 2);
            }
        }

        /// <summary>Compares both constructions to the independent pair decision on all binary three-state DFAs.</summary>
        /// <remarks>Černý (1964), Trahtman (2007) and Kari (2003); 3⁶ constant-size instances.</remarks>
        [Fact]
        public void AllThreeStateBinaryMachinesMatchThePairDecision()
        {
            var maps = Enumerable.Range(0, 27).Select(i => new[] { i / 9, i / 3 % 3, i % 3 }).ToArray();
            foreach (var a in maps)
            {
                foreach (var b in maps)
                {
                    var machine = Machine(a, b);
                    var synchronizes = machine.IsSynchronizing();
                    if (machine.IsAperiodic())
                    {
                        var result = machine.AperiodicResetWord();
                        Assert.Equal(synchronizes, result.Found);
                        if (synchronizes) CheckReset(machine, result, 3);
                    }

                    if (machine.IsEulerian())
                    {
                        var result = machine.EulerianResetWord();
                        Assert.Equal(synchronizes, result.Found);
                        if (synchronizes) CheckReset(machine, result, 3);
                    }
                }
            }
        }

        /// <summary>Separates balanced, connected and synchronizing transition graphs.</summary>
        /// <remarks>Kari (2003); constant-size examples.</remarks>
        [Fact]
        public void EulerianRequiresTotalityBalanceAndConnectivity()
        {
            var cycle = Machine([1, 2, 0]);
            Assert.True(cycle.IsEulerian());
            Assert.False(cycle.EulerianResetWord().Found);
            var periodic = Machine([2, 2, 0, 0], [3, 3, 1, 1]);
            Assert.True(periodic.IsEulerian());
            Assert.False(periodic.EulerianResetWord().Found);
            Assert.False(Machine([0, 1]).IsEulerian());
            var unbalanced = AutomatonFamilies.Cerny(4);
            Assert.False(unbalanced.IsEulerian());
            Assert.Throws<ArgumentException>(() => unbalanced.EulerianResetWord());

            var partial = Machine([1, 0], [1, -1]);
            Assert.False(partial.IsEulerian());
            Assert.Throws<ArgumentException>(() => partial.IsAperiodic());
            Assert.Throws<ArgumentException>(() => partial.AperiodicResetWord());
            var single = Machine([0]);
            CheckReset(single, single.EulerianResetWord(), 0);
            CheckReset(single, single.AperiodicResetWord(), 0);
        }

        /// <summary>Exercises extensions that must preserve weight for several steps before increasing it.</summary>
        /// <remarks>Kari (2003); constant-size example found by enumerating binary balanced machines.</remarks>
        [Fact]
        public void EulerianGrowthHandlesALongResetThreshold()
        {
            var machine = Machine([0, 0, 2, 4, 3], [3, 2, 1, 1, 4]);
            Assert.True(machine.IsEulerian());
            Assert.Equal(10, machine.ResetThreshold());
            CheckReset(machine, machine.EulerianResetWord(), 13);
        }

        /// <summary>Checks both quadratic bounds on saturating counters and Kari's bound on shuffled balanced graphs.</summary>
        /// <remarks>Kari (2003) and Trahtman (2007); O(n⁴) arithmetic per instance at fixed alphabet size.</remarks>
        [Fact]
        public void EulerianGrowthResetsCountersAndRandomBalancedMachinesWithinBound()
        {
            var random = new Random(2037);
            for (var n = 2; n <= 15; n++)
            {
                var states = Enumerable.Range(0, n);
                var counter = Machine(states.Select(q => Math.Min(n - 1, q + 1)).ToArray(),
                    states.Select(q => Math.Max(0, q - 1)).ToArray());
                Assert.True(counter.IsEulerian());
                var bound = n * n - 3 * n + 3;
                CheckReset(counter, counter.EulerianResetWord(), bound);
                CheckReset(counter, counter.AperiodicResetWord(), n * (n - 1) / 2);

                var tested = 0;
                for (var trial = 0; trial < 60 && tested < 8; trial++)
                {
                    var targets = states.Concat(states).Concat(states).ToArray();
                    random.Shuffle(targets);
                    var machine = Machine(targets.Chunk(n).ToArray());
                    if (!machine.IsStronglyConnected() || !machine.IsSynchronizing()) continue;
                    Assert.True(machine.IsEulerian());
                    CheckReset(machine, machine.EulerianResetWord(), bound);
                    tested++;
                }

                Assert.Equal(8, tested);
            }
        }

        /// <summary>Two incompatible probes require choosing the input after the initial observation.</summary>
        /// <remarks>Moore (1956), adaptive versus preset experiments; constant-size example.</remarks>
        [Fact]
        public void MooreDistinguishesAdaptivelyButNotWithAPresetWord()
        {
            // Either first input permanently merges one pair. Its initial output tells us which probe is safe.
            var machine = Machine([0, 2, 0, 0], [0, 0, 0, 2]);
            string Color(AbstractState state) => state.ToString() is "0" or "1" ? "left" : "right";
            Assert.Null(machine.ShortestMooreDistinguishingWord(Color));
            var result = machine.AdaptiveDistinguishingTree(Color);
            Assert.True(result.Found);
            Assert.True(result.Verify(machine, Color));
            Assert.False(result.Verify(machine, _ => "left"));
            Assert.Equal(1, result.Height);
            Assert.Equal(7, result.NodeCount);
            Assert.Null(result.Root.InputEvent);
            Assert.Equal("a", result.Root.Branches["left"].InputEvent.ToString());
            Assert.Equal("b", result.Root.Branches["right"].InputEvent.ToString());
            foreach (var state in machine.States)
            {
                var leaf = result.Root.Evaluate(machine, state, Color);
                Assert.True(leaf.IsLeaf);
                Assert.Equal(state, leaf.IdentifiedState);
                Assert.Single(leaf.RemainingStates);
            }

            var immediate = machine.AdaptiveHomingTree(q => q.ToString());
            Assert.True(immediate.Verify(machine, q => q.ToString()));
            Assert.Equal(0, immediate.Height);
        }

        /// <summary>Tests the classic split followed by mutually destructive Mealy probes.</summary>
        /// <remarks>Lee and Yannakakis (1994), adaptive identification; constant-size example.</remarks>
        [Fact]
        public void MealyDistinguishesAdaptivelyButNotWithAPresetWord()
        {
            // Input a observes the pair without changing state. Inputs b and c reset the machine,
            // each revealing the member of just one pair, so no fixed sequence can work.
            var machine = Machine([0, 1, 2, 3], [0, 0, 0, 0], [0, 0, 0, 0]);
            string Probe(AbstractState state, AbstractEvent input) => input.ToString() switch
            {
                "a" => state.ToString() is "0" or "1" ? "left" : "right",
                "b" => state.ToString() == "1" ? "1" : "0",
                _ => state.ToString() == "3" ? "1" : "0"
            };

            Assert.Null(machine.ShortestMealyDistinguishingWord(Probe));
            var result = machine.AdaptiveDistinguishingTree(Probe);
            Assert.True(result.Verify(machine, Probe));
            Assert.Equal(2, result.Height);
            Assert.Equal(7, result.NodeCount);
            Assert.Equal("b", result.Root.Branches["left"].InputEvent.ToString());
            Assert.Equal("c", result.Root.Branches["right"].InputEvent.ToString());
            Assert.Equal(4, machine.States.Select(q => result.Root.Evaluate(machine, q, Probe)).Distinct().Count());
            var home = machine.AdaptiveHomingTree(Probe);
            Assert.True(home.Verify(machine, Probe));
            Assert.Equal(1, home.Height);
            foreach (var state in machine.States)
                Assert.Equal("0", home.Root.Evaluate(machine, state, Probe).IdentifiedState.ToString());
        }

        /// <summary>Checks that an unobservable merge suffices only for homing.</summary>
        /// <remarks>Moore (1956) and Lee and Yannakakis (1994); constant-size examples.</remarks>
        [Fact]
        public void HomingCanMergeAndDistinguishingCannot()
        {
            var machine = Machine([1, 2, 2]);
            var moore = machine.AdaptiveHomingTree(_ => null);
            var mealy = machine.AdaptiveHomingTree((_, _) => null);
            Assert.True(moore.Verify(machine, _ => string.Empty));
            Assert.True(mealy.Verify(machine, (_, _) => string.Empty));
            Assert.Equal(2, moore.Height);
            Assert.Equal(2, mealy.Height);
            Assert.False(machine.AdaptiveDistinguishingTree(_ => null).Found);
            Assert.False(machine.AdaptiveDistinguishingTree((_, _) => null).Found);
            Assert.False(mealy.Verify(machine, (_, _) => "unexpected"));
            Assert.False(moore.Verify(machine, (_, _) => null));
        }

        /// <summary>Checks cyclic uncertainty, locally defined inputs and budget exhaustion.</summary>
        /// <remarks>Lee and Yannakakis (1994), identification under uncertainty; constant-size examples.</remarks>
        [Fact]
        public void AdaptiveSearchRequiresAllBranchesAndDistinguishesBudgetFromFailure()
        {
            var cycle = Machine([1, 0]);
            var failed = cycle.AdaptiveHomingTree((_, _) => "same");
            Assert.Equal(SearchStatus.NotFound, failed.Status);
            Assert.Null(failed.Root);
            Assert.False(failed.Verify(cycle, (_, _) => "same"));
            var partial = Machine([0, 2, -1, -1], [-1, -1, 0, 2]);
            string Color(AbstractState state) => state.ToString() is "0" or "1" ? "left" : "right";
            Assert.True(partial.AdaptiveDistinguishingTree(Color).Verify(partial, Color));
            Assert.False(partial.AdaptiveHomingTree((q, _) => q.ToString()).Found);
            var limited = partial.AdaptiveDistinguishingTree(Color, nodeBudget: 1);
            Assert.Equal(SearchStatus.BudgetExceeded, limited.Status);
            Assert.Equal(1, limited.VisitedNodes);
            Assert.Null(limited.Root);
            var unsolvable = Machine([0, 2, 2, 3]);
            Assert.False(unsolvable.AdaptiveDistinguishingTree(Color).Found);
        }

        /// <summary>Checks cancellation before any algorithm starts its search.</summary>
        /// <remarks>CancellationToken contract; constant time per call.</remarks>
        [Fact]
        public void SearchesHonorCancellation()
        {
            var token = new CancellationToken(true);
            var machine = Machine([0, 0], [1, 1]);
            Assert.Throws<OperationCanceledException>(() => machine.IsAperiodic(cancellationToken: token));
            Assert.Throws<OperationCanceledException>(() => machine.AperiodicResetWord(token));
            Assert.Throws<OperationCanceledException>(() => machine.EulerianResetWord(token));
            Assert.Throws<OperationCanceledException>(() => machine.AdaptiveHomingTree(_ => "", cancellationToken: token));
            Assert.Throws<OperationCanceledException>(() => machine.AdaptiveDistinguishingTree((_, _) => "", cancellationToken: token));
        }

        private static void CheckReset(DeterministicFiniteAutomaton machine, ResetSearchResult result, int bound)
        {
            Assert.True(result.Found);
            Assert.Single(machine.Image(result.Word));
            Assert.InRange(result.Word.Count, 0, bound);
        }

        private static DeterministicFiniteAutomaton Machine(params int[][] columns)
        {
            var states = Enumerable.Range(0, columns[0].Length)
                .Select(q => new State(q.ToString(CultureInfo.InvariantCulture))).ToArray();
            var edges = new List<Transition>();
            for (var e = 0; e < columns.Length; e++)
            {
                var input = new Event(((char)('a' + e)).ToString(), Controllability.Controllable);
                for (var q = 0; q < states.Length; q++)
                {
                    var next = columns[e][q];
                    if (next >= 0) edges.Add(new Transition(states[q], input, states[next]));
                }
            }

            return new DeterministicFiniteAutomaton(edges, states[0], "experiment");
        }
    }
}
