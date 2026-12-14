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
