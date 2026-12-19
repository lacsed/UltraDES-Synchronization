using UltraDES.Synchronization.Examples;
using Xunit;
using DFA = UltraDES.DeterministicFiniteAutomaton;

namespace UltraDES.Synchronization.Tests
{
    /// <summary>Checks adversarial resets, delayed disclosure, safety control and the Chapter 6 model.</summary>
    public class OpacityAndRobustResetTests
    {
        private static Event Command(string name) => new Event(name, Controllability.Controllable);
        private static Event Sensor(string name) => new Event(name, Controllability.Uncontrollable);

        // Explore the product of the concrete plant with a command counter. A blocked command
        // invalidates the whole word, even when some other interleaving enables it.
        private static HashSet<AbstractState> Simulate(DFA plant, IReadOnlyList<AbstractEvent> word,
            IEnumerable<AbstractEvent> commands = null)
        {
            var alphabet = (commands ?? plant.Events.Where(e => e.IsControllable)).ToHashSet();
            Assert.All(word, ev => Assert.Contains(ev, alphabet));
            var outgoing = plant.Transitions.ToLookup(t => t.Origin);
            var pending = new Queue<(AbstractState, int)>(plant.States.Select(q => (q, 0)));
            var visited = new HashSet<(AbstractState, int)>();
            var final = new HashSet<AbstractState>();
            while (pending.TryDequeue(out var item))
            {
                if (!visited.Add(item)) continue;
                var (q, i) = item;
                foreach (var t in outgoing[q].Where(t => !alphabet.Contains(t.Trigger)))
                    pending.Enqueue((t.Destination, i));
                if (i == word.Count)
                {
                    final.Add(q);
                    continue;
                }

                var step = outgoing[q].SingleOrDefault(t => t.Trigger.Equals(word[i]));
                if (step == null) return null;
                pending.Enqueue((step.Destination, i + 1));
            }

            return final;
        }

        private static DFA InterleavingPlant(bool detour)
        {
            var q = Enumerable.Range(0, 5).Select(i => new State(i.ToString())).ToArray();
            var a = Command("a");
            var b = Command("b");
            var d = Command("d");
            var f = Command("f");
            var u = Sensor("u");
            var edges = new List<Transition>
            {
                new(q[0], a, q[0]), new(q[1], a, q[1]), new(q[2], a, q[1]),
                new(q[3], a, q[0]), new(q[4], a, q[1]),
                new(q[0], b, q[3]), new(q[1], b, q[3]),
                new(q[1], u, q[2]), new(q[2], u, q[1]),
                new(q[3], f, q[3]), new(q[4], f, q[3])
            };
            if (detour)
            {
                edges.Add(new Transition(q[0], d, q[3]));
                edges.Add(new Transition(q[1], d, q[4]));
                edges.Add(new Transition(q[2], d, q[3]));
            }

            return new DFA(edges, q[0], "Interleaving");
        }

        /// <summary>Checks a counterexample to nominal reset under non-atomic execution.</summary>
        /// <remarks>Alves, TAC atomicity discussion. Fixed instance; simulation is linear in the plant/word product.</remarks>
        [Fact]
        public void UncontrollableCycleBlocksNominalResetButAllowsLongerDetour()
        {
            var plant = InterleavingPlant(true);
            var nominal = plant.ShortestResetWord();
            Assert.Equal(new[] { "a", "b" }, nominal.Select(e => e.ToString()));
            Assert.Null(Simulate(plant, nominal));

            var result = plant.ShortestRobustResetWord();
            Assert.True(result.Found && result.Exhausted);
            Assert.Equal(new[] { "a", "d", "f" }, result.Word.Select(e => e.ToString()));
            Assert.Equal("3", Assert.Single(Simulate(plant, result.Word)).ToString());

            var limited = plant.ShortestRobustResetWord(nodeBudget: 1);
            Assert.False(limited.Found || limited.Exhausted);
            Assert.Equal(1, limited.Nodes);
            var impossible = InterleavingPlant(false).ShortestRobustResetWord();
            Assert.False(impossible.Found);
            Assert.True(impossible.Exhausted);
        }

        /// <summary>Checks the final closure and explicit alphabet on a fixed three-state example.</summary>
        /// <remarks>Alves, TAC atomicity discussion. O(1) for this fixed instance.</remarks>
        [Fact]
        public void FinalInterleavingPreventsSingletonButPreservesTargetRegion()
        {
            var x = new State("x");
            var y = new State("y");
            var z = new State("z");
            var a = Command("a");
            var u = Sensor("u");
            var plant = new DFA(new Transition[] { new(x, a, y), new(y, a, y), new(z, a, y), new(y, u, z) }, x, "After");
            Assert.False(plant.ShortestRobustResetWord().Found);
            var target = new HashSet<AbstractState> { y, z };
            var region = plant.ShortestRobustResetWord(target);
            Assert.True(region.Found);
            Assert.True(target.SetEquals(Simulate(plant, region.Word)));
            var explicitCommands = new[] { a, u };
            var result = plant.ShortestRobustResetWord(explicitCommands);
            Assert.True(result.Found);
            Assert.Equal(y, Assert.Single(Simulate(plant, result.Word, explicitCommands)));
            var empty = plant.ShortestRobustResetWord(plant.States.ToHashSet());
            Assert.True(empty.Found);
            Assert.Empty(empty.Word);
            Assert.True(Simulate(plant, empty.Word).SetEquals(plant.States));
        }

        /// <summary>Checks shortest and empty current-state witnesses on a fixed observer.</summary>
        /// <remarks>Yin and Lafortune (2017), zero delay. O(1) for this fixed observer.</remarks>
        [Fact]
        public void CurrentStateWitnessIdentifiesTheEntireSecretEstimate()
        {
            var initial = new State("initial");
            var secret = new State("secret");
            var other = new State("other");
            var a = Command("a");
            var h = Sensor("h");
            var plant = new DFA(new Transition[] { new(initial, a, secret), new(secret, h, other) }, initial, "CSO");
            var secrets = new[] { secret, other };
            var visible = new[] { a };
            var report = plant.CheckCurrentStateOpacity(secrets, visible);
            Assert.False(report.IsOpaque);
            Assert.False(plant.IsCurrentStateOpaque(secrets, visible));
            Assert.False(plant.IsKStepOpaque(secrets, visible, 0));
            Assert.Equal(a, Assert.Single(report.Witness));
            Assert.True(report.Estimate.ToHashSet().SetEquals(secrets));
            Assert.True(plant.IsCurrentStateOpaque(new[] { secret }, visible));
            var immediate = plant.CheckCurrentStateOpacity(new[] { initial }, visible);
            Assert.False(immediate.IsOpaque);
            Assert.Empty(immediate.Witness);
            Assert.Equal(initial, Assert.Single(immediate.Estimate));
            Assert.Throws<ArgumentOutOfRangeException>(() => plant.IsKStepOpaque(secrets, visible, -1));
        }

        /// <summary>Checks the first revealing delay of a pair of finite observation branches.</summary>
        /// <param name="delay">Number of visible events needed to distinguish the branches after a.</param>
        /// <remarks>Saboori and Hadjicostis (2011, 2012). O(1) for the two fixed instances.</remarks>
        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public void LaterObservationRevealsOnlyThePast(int delay)
        {
            var q = Enumerable.Range(0, 7).Select(i => new State(i.ToString())).ToArray();
            var a = Command("a");
            var b = Command("b");
            var c = Command("c");
            var visible = new[] { a, b, c };
            var secrets = new[] { q[2] };
            var edges = new List<Transition>
            {
                new(q[0], Sensor("h"), q[1]), new(q[0], a, q[2]), new(q[1], a, q[3]),
                new(q[2], b, q[4]), new(q[4], c, q[6])
            };
            if (delay == 2) edges.Add(new Transition(q[3], b, q[5]));
            var plant = new DFA(edges, q[0], "Delayed");
            Assert.True(plant.IsCurrentStateOpaque(secrets, visible));
            Assert.True(plant.IsKStepOpaque(secrets, visible, 0));
            Assert.True(plant.IsKStepOpaque(secrets, visible, delay - 1));
            Assert.False(plant.IsKStepOpaque(secrets, visible, delay));
            Assert.False(plant.IsInfiniteStepOpaque(secrets, visible));
            var report = plant.CheckInfiniteStepOpacity(secrets, visible);
            Assert.Equal(a, Assert.Single(report.Prefix));
            Assert.Equal(visible.Skip(1).Take(delay), report.Suffix);
            Assert.Equal(q[2], Assert.Single(report.Estimate));
        }

        /// <summary>Checks reverse hidden reach and termination on a cyclic observer.</summary>
        /// <remarks>Yin and Lafortune (2017). O(1) for this fixed observer, independent of the delay bound.</remarks>
        [Fact]
        public void HiddenPredecessorRemainsAnAlternativeAtEveryDelay()
        {
            var x = new State("x");
            var y = new State("y");
            var secret = new State("s");
            var a = Command("a");
            var b = Command("b");
            var plant = new DFA(new Transition[]
            {
                new(x, a, y), new(y, Sensor("h"), secret), new(secret, b, x)
            }, x, "Cycle");
            Assert.True(plant.IsInfiniteStepOpaque(new[] { secret }, new[] { a, b }));
            Assert.True(plant.IsKStepOpaque(new[] { secret }, new[] { a, b }, int.MaxValue));
            Assert.False(plant.IsInfiniteStepOpaque(new[] { secret }, plant.Events));
        }

        /// <summary>Checks uncontrollable predecessor pruning and actual closed-loop opacity.</summary>
        /// <remarks>Ramadge and Wonham (1987) safety control. O(1) for the fixed plant.</remarks>
        [Fact]
        public void SupervisorRemovesOnlyTheUnsafeBranchAndPreservesHiddenAlternatives()
        {
            var x = new State("x");
            var y = new State("y");
            var secret = new State("secret");
            var safe = Command("safe");
            var risk = Command("risk");
            var alarm = Sensor("alarm");
            var tick = Sensor("tick");
            var h = Sensor("hidden");
            var visible = new[] { safe, risk, alarm, tick };
            var plant = new DFA(new Transition[]
            {
                new(x, h, secret), new(x, safe, x), new(secret, safe, secret), new(x, tick, x),
                new(x, risk, y), new(y, alarm, secret)
            }, x, "Plant");
            var secrets = new[] { secret };
            Assert.False(plant.IsCurrentStateOpaque(secrets, visible));
            var result = plant.SynthesizeCurrentStateOpacitySupervisor(secrets, visible);
            Assert.True(result.Succeeded && result.InitialStateSafe);
            var supervisor = result.Supervisor;
            Assert.True(supervisor.Events.ToHashSet().SetEquals(plant.Events));
            Assert.True(supervisor.IsControllable(plant));
            var loop = plant.ParallelCompositionWith(supervisor);
            var protectedStates = loop.States.Where(q => q.S[0].Equals(secret)).ToArray();
            Assert.NotEmpty(protectedStates);
            Assert.True(loop.IsCurrentStateOpaque(protectedStates, visible));
            Assert.True(loop.Transitions.Select(t => t.Trigger).ToHashSet().SetEquals(new[] { safe, h, tick }));
            Assert.Throws<ArgumentException>(() => plant.SynthesizeCurrentStateOpacitySupervisor(secrets, new[] { risk }));
        }

        /// <summary>Checks that the same command is enabled or disabled according to the observation.</summary>
        /// <remarks>Ramadge and Wonham (1987) safety control. O(1) for the fixed plant.</remarks>
        [Fact]
        public void SupervisorPreservesEverySafeUseOfACommand()
        {
            var x = new State("x");
            var y = new State("y");
            var secret = new State("secret");
            var advance = Command("advance");
            var back = Sensor("back");
            var plant = new DFA(new Transition[]
            {
                new(x, advance, y), new(y, advance, secret), new(y, back, x)
            }, x, "Selective");
            var result = plant.SynthesizeCurrentStateOpacitySupervisor(new[] { secret }, plant.Events);
            Assert.True(result.Succeeded);
            var loop = plant.ParallelCompositionWith(result.Supervisor);
            Assert.Equal(2, loop.Size);
            var initial = new[] { loop.InitialState };
            Assert.Null(loop.Image(new[] { advance, advance }, initial));
            Assert.Equal(loop.InitialState, Assert.Single(loop.Image(new[] { advance, back }, initial)));
        }

        /// <summary>Checks immediate and inevitable disclosure, and a safe supervisor allowing only the empty word.</summary>
        /// <remarks>Ramadge and Wonham (1987) safety control. O(1) for the fixed plants.</remarks>
        [Fact]
        public void InitialLosingRegionIsDistinctFromDisablingAllCommands()
        {
            var x = new State("x");
            var y = new State("y");
            var z = new State("z");
            var plant = new DFA(new Transition[] { new(x, Sensor("u"), y), new(y, Sensor("v"), z) }, x, "Inevitable");
            foreach (var secret in new[] { x, z })
            {
                var result = plant.SynthesizeCurrentStateOpacitySupervisor(new[] { secret }, plant.Events);
                Assert.False(result.Succeeded || result.InitialStateSafe);
                Assert.Null(result.Supervisor);
            }

            var avoidable = new DFA(new Transition[] { new(x, Command("go"), z) }, x, "Avoidable");
            var control = avoidable.SynthesizeCurrentStateOpacitySupervisor(new[] { z }, avoidable.Events);
            Assert.True(control.Succeeded);
            Assert.Single(control.Supervisor.States);
            Assert.Empty(avoidable.ParallelCompositionWith(control.Supervisor).Transitions);
        }

        /// <summary>Checks pre-canceled calls before expensive subset construction.</summary>
        /// <remarks>CancellationToken contract. O(1) for this fixed input.</remarks>
        [Fact]
        public void SearchesRespectCancellation()
        {
            var plant = InterleavingPlant(true);
            var token = new CancellationToken(true);
            var secrets = new[] { plant.InitialState };
            Assert.Throws<OperationCanceledException>(() => plant.ShortestRobustResetWord(cancellationToken: token));
            Assert.Throws<OperationCanceledException>(() => plant.IsCurrentStateOpaque(secrets, plant.Events, token));
            Assert.Throws<OperationCanceledException>(() => plant.IsKStepOpaque(secrets, plant.Events, 1, token));
            Assert.Throws<OperationCanceledException>(() => plant.IsInfiniteStepOpaque(secrets, plant.Events, token));
            Assert.Throws<OperationCanceledException>(() => plant.SynthesizeCurrentStateOpacitySupervisor(secrets, plant.Events, token));
        }

        /// <summary>Checks the fixed component sizes and private resets of Alves (2020), Figures 28 and 29.</summary>
        /// <remarks>O(1) for the fixed sixteen components.</remarks>
        [Fact]
        public void ThesisComponentsMatchBothRecoveryVariants()
        {
            var fms = ThesisFms.Create();
            var plain = ThesisFms.Create(includeRecoveryEvents: false);
            Assert.Equal(new long[] { 2, 2, 6, 2, 3, 4, 3, 2 }, fms.Plants.Select(p => p.Size));
            Assert.Equal(new long[] { 2, 2, 3, 4, 2, 2, 3, 3 }, fms.Specifications.Select(s => s.Size));
            Assert.Equal(new[] { 2, 2, 10, 2, 4, 5, 4, 2 }, plain.Plants.Select(p => p.Events.Count()));
            Assert.Equal(new[] { 2, 2, 4, 7, 2, 2, 4, 4 }, plain.Specifications.Select(s => s.Events.Count()));
            var product = fms.ComposePlant();
            Assert.Equal(3456, product.Size);
            Assert.Equal(39, product.Events.Count());
            Assert.Equal(31, plain.ComposePlant().Events.Count());

            var resets = new HashSet<AbstractEvent>();
            foreach (var component in fms.Plants.Concat(fms.Specifications))
            {
                var reset = Assert.Single(component.Events, e => e.ToString().StartsWith("r", StringComparison.Ordinal));
                Assert.True(resets.Add(reset));
                Assert.False(reset.IsControllable);
                Assert.Equal(component.InitialState, Assert.Single(component.Image(new[] { reset })));
                Assert.Equal(component.InitialState, Assert.Single(component.MarkedStates));
            }
        }

        /// <summary>Replays the Chapter 6 local reset and checks the combined E7/E8 problem without global synthesis.</summary>
        /// <remarks>Alves (2020), Chapter 6. O(1) for the fixed local products.</remarks>
        [Fact]
        public void LocalFmsRecoveryResetsRobotLatheAndBuffer()
        {
            var fms = ThesisFms.Create();
            var local = fms.ComposeSubsystem(4);
            var word = new[] { "rB4", "rr", "rt" }.Select(label => local.Events.Single(e => e.ToString() == label));
            Assert.Equal(local.InitialState, Assert.Single(local.Image(word)));
            Assert.Null(local.Image(new[] { Command("51") }, new[] { local.InitialState }));
            Assert.Single(local.Image(new[] { Command("33"), Sensor("34"), Command("51") }, new[] { local.InitialState }));

            var combined = fms.ComposeSubsystem(7, 8);
            var expected = new[] { fms.Robot, fms.Assembly, fms.C3, fms.Painting, fms.Specifications[6], fms.Specifications[7] };
            Assert.True(combined.Events.ToHashSet().SetEquals(expected.SelectMany(p => p.Events)));
        }
    }
}
