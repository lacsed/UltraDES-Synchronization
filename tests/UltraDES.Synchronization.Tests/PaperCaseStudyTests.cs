using System.Linq;
using UltraDES;
using UltraDES.Synchronization;
using Xunit;

namespace UltraDES.Synchronization.Tests
{
    public class CdcOpacityTests
    {
        [Fact]
        public void FiveAgentRingExposesTheLeaderOnceTheFinalStateIsKnown()
        {
            var ring = MultiAgentCommunication.Ring();
            var leader = State(ring, "4");
            var receiver = State(ring, "2");
            var mission = MultiAgentCommunication.RingMission(5, 4, 2);
            Assert.Equal(new[] { "b", "b", "b" }, Names(mission));
            Assert.Equal(new[] { "2" }, ring.Image(mission, new[] { leader }).Select(state => state.ToString()));

            var consistent = ring.StatesLeadingTo(receiver, mission);
            Assert.Equal(new[] { "4" }, consistent.Select(state => state.ToString()).OrderBy(name => name).ToArray());

            var secret = new[] { leader };
            var others = ring.States.Where(state => !state.Equals(leader)).ToList();
            Assert.True(ring.IsInitialStateOpaque(secret, others, ring.Events).Included);
            Assert.True(ring.IsWeaklyInitialStateOpaque(secret, others));
            Assert.True(ring.IsStronglyConnected());
            Assert.False(ring.IsSynchronizing());
        }

        [Fact]
        public void FiveAgentCernyMissionHidesTheLeader()
        {
            var model = MultiAgentCommunication.Synchronizing();
            var mission = MultiAgentCommunication.SynchronizingMission(5, 2);
            Assert.Equal(17, mission.Count);
            Assert.Equal(16, AutomatonFamilies.CernyThreshold(5));
            var receiver = State(model, "2");
            var consistent = model.StatesLeadingTo(receiver, mission);
            Assert.Equal(new[] { "0", "1", "2", "3", "4" }, consistent.Select(state => state.ToString()).OrderBy(name => name).ToArray());

            var leader = State(model, "4");
            var others = model.States.Where(state => !state.Equals(leader)).ToList();
            Assert.True(model.IsComplete());
            Assert.True(model.IsInitialStateOpaque(new[] { leader }, others, model.Events).Included);
            Assert.True(model.IsWeaklyInitialStateOpaque(new[] { leader }, others));
            Assert.True(model.CarefulSynchronizationEnforcesWeakInitialStateOpacity(new[] { leader }, others));
            Assert.True(model.IsStronglyConnected());

            var secretPairs = model.States.Select(final => (Initial: leader, Final: final)).ToList();
            var nonSecretPairs = others.Select(start => (Initial: start, Final: receiver)).ToList();
            Assert.True(model.IsWeaklyInitialAndFinalStateOpaque(secretPairs, nonSecretPairs));
            var syncState = State(model, "1");
            var nonSecretAtImage = others.Select(start => (Initial: start, Final: syncState)).ToList();
            Assert.True(model.CarefulSynchronizationEnforcesWeakInitialAndFinalStateOpacity(secretPairs, nonSecretAtImage));
        }

        private static AbstractState State(DeterministicFiniteAutomaton automaton, string name)
        {
            return automaton.States.Single(state => state.ToString() == name);
        }

        private static string[] Names(System.Collections.Generic.IEnumerable<AbstractEvent> word)
        {
            return word.Select(ev => ev.ToString()).ToArray();
        }
    }

    public class AccBigFactoryTests
    {
        [Fact]
        public void PublishedSupervisorReductionAndLocalizationCounts()
        {
            DeterministicFiniteAutomaton.Multicore = false;
            var factory = BigFactory.Create();
            var supervisor = factory.Synthesize();
            Assert.Equal(16, supervisor.Size);
            Assert.Equal(100, supervisor.Transitions.Count());

            var plant = DeterministicFiniteAutomaton.ParallelComposition(
                new[] { factory.Machine1, factory.Machine2, factory.Machine3 },
                false);
            var reduced = SynchronizingSupervision.Reduce(plant, supervisor, out var reducedResets);
            Assert.True(reducedResets);
            Assert.Equal(8, reduced.Size);

            foreach (var permutation in Permutations(factory.Resets.ToList()))
            {
                Assert.True(supervisor.Image(permutation).Single().Equals(supervisor.InitialState));
                Assert.True(reduced.Image(permutation).Single().Equals(reduced.InitialState));
            }

            Assert.Equal(4, supervisor.ShortestResetToInitialState().Count);

            var localized = SynchronizingSupervision.Localize(
                plant,
                supervisor,
                new[] { factory.Machine1, factory.Machine2, factory.Machine3 },
                out var allReset);
            Assert.True(allReset);
            var first = localized.Single(item => item.Name.Contains("(M1)"));
            var second = localized.Single(item => item.Name.Contains("(M2)"));
            var third = localized.Single(item => item.Name.Contains("(M3)"));
            Assert.Equal(5, first.Size);
            Assert.Equal(5, second.Size);
            Assert.Equal(3, third.Size);

            var trimmed = reduced.RemoveGlobalSelfLoops();
            var local1 = first.RemoveGlobalSelfLoops();
            var local2 = second.RemoveGlobalSelfLoops();
            var local3 = third.RemoveGlobalSelfLoops();
            Assert.Equal(8, trimmed.Size);
            Assert.Equal(40, trimmed.Transitions.Count());
            Assert.Equal(23, local1.Transitions.Count());
            Assert.Equal(23, local2.Transitions.Count());
            Assert.Equal(9, local3.Transitions.Count());
            Assert.Equal(new[] { "b3", "r3" }, Dropped(reduced, trimmed));
            Assert.Equal(new[] { "r1" }, Dropped(first, local1));
            Assert.Equal(new[] { "r2" }, Dropped(second, local2));
            Assert.Equal(new[] { "b3", "r3" }, Dropped(third, local3));

            AssertSameClosedLoop(plant, reduced, trimmed);
            AssertSameClosedLoop(plant, first, local1);
            AssertSameClosedLoop(plant, second, local2);
            AssertSameClosedLoop(plant, third, local3);

            Assert.Equal(new[] { "r2", "rB" }, Names(local1.ShortestResetToInitialState()));
            Assert.Equal(new[] { "r1", "rB" }, Names(local2.ShortestResetToInitialState()));
            Assert.Equal(new[] { "rB" }, Names(local3.ShortestResetToInitialState()));
            Assert.Equal(local1.InitialState, local1.Image(new[] { factory.Reset2, factory.ResetBuffer }).Single());
            Assert.Equal(local2.InitialState, local2.Image(new[] { factory.Reset1, factory.ResetBuffer }).Single());
            Assert.Equal(local3.InitialState, local3.Image(new[] { factory.ResetBuffer }).Single());
            Assert.Null(local1.Image(new[] { factory.Reset1, factory.ResetBuffer }));
            Assert.Null(local2.Image(new[] { factory.Reset2, factory.ResetBuffer }));
            Assert.False(ResetsToInitial(first, factory.Reset1, factory.ResetBuffer));
            Assert.False(ResetsToInitial(second, factory.Reset2, factory.ResetBuffer));

            var withReset3 = trimmed.AddGlobalSelfLoops(new[] { factory.Reset3 });
            Assert.Equal(48, withReset3.Transitions.Count());
            Assert.Equal(8, withReset3.Transitions.Count(transition =>
                transition.Trigger.Equals(factory.Reset3)
                && transition.Origin.Equals(transition.Destination)));
            AssertSameClosedLoop(plant, reduced, withReset3);
            var restored = trimmed.AddGlobalSelfLoops(reduced.Events.Where(ev => !new HashSet<AbstractEvent>(trimmed.Events).Contains(ev)));
            Assert.Equal(reduced.Transitions.Count(), restored.Transitions.Count());
            Assert.Same(trimmed, trimmed.RemoveGlobalSelfLoops());
        }

        private static void AssertSameClosedLoop(
            DeterministicFiniteAutomaton plant,
            DeterministicFiniteAutomaton supervisor,
            DeterministicFiniteAutomaton trimmed)
        {
            var left = Signature(SynchronousProduct.Compose(plant, supervisor, "with"));
            var right = Signature(SynchronousProduct.Compose(plant, trimmed, "without"));
            Assert.Empty(left.Except(right));
            Assert.Empty(right.Except(left));
        }

        private static string[] Dropped(DeterministicFiniteAutomaton original, DeterministicFiniteAutomaton trimmed)
        {
            var kept = new HashSet<AbstractEvent>(trimmed.Events);
            return original.Events.Where(ev => !kept.Contains(ev)).Select(ev => ev.ToString()).OrderBy(name => name).ToArray();
        }

        private static bool ResetsToInitial(DeterministicFiniteAutomaton automaton, params AbstractEvent[] word)
        {
            var image = automaton.Image(word);
            return image != null && image.Count == 1 && image.Single().Equals(automaton.InitialState);
        }

        private static HashSet<string> Signature(DeterministicFiniteAutomaton product)
        {
            var outgoing = new Dictionary<AbstractState, List<Transition>>();
            foreach (var transition in product.Transitions)
            {
                if (!outgoing.TryGetValue(transition.Origin, out var list))
                {
                    list = new List<Transition>();
                    outgoing[transition.Origin] = list;
                }

                list.Add(transition);
            }

            var seen = new HashSet<AbstractState> { product.InitialState };
            var stack = new List<AbstractState> { product.InitialState };
            var signature = new HashSet<string>();
            for (var i = 0; i < stack.Count; i++)
            {
                if (!outgoing.TryGetValue(stack[i], out var list)) continue;
                foreach (var transition in list)
                {
                    signature.Add(transition.Origin + " -" + transition.Trigger + "-> " + transition.Destination);
                    if (seen.Add(transition.Destination)) stack.Add(transition.Destination);
                }
            }

            return signature;
        }

        private static string[] Names(System.Collections.Generic.IEnumerable<AbstractEvent> word)
        {
            return word.Select(ev => ev.ToString()).ToArray();
        }

        private static System.Collections.Generic.IEnumerable<AbstractEvent[]> Permutations(System.Collections.Generic.List<AbstractEvent> events)
        {
            if (events.Count == 0)
            {
                yield return System.Array.Empty<AbstractEvent>();
                yield break;
            }

            for (var i = 0; i < events.Count; i++)
            {
                var head = events[i];
                var rest = events.Where((_, index) => index != i).ToList();
                foreach (var tail in Permutations(rest))
                {
                    var word = new AbstractEvent[tail.Length + 1];
                    word[0] = head;
                    System.Array.Copy(tail, 0, word, 1, tail.Length);
                    yield return word;
                }
            }
        }
    }
}
