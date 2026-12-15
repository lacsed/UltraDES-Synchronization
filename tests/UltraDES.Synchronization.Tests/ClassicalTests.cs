using UltraDES;
using UltraDES.Synchronization;
using Xunit;

namespace UltraDES.Synchronization.Tests
{
    public class ClassicalTests
    {
        [Fact]
        public void CernyThresholdMatchesTheSquare()
        {
            for (var n = 2; n <= 8; n++)
            {
                var automaton = AutomatonFamilies.Cerny(n);
                var reset = automaton.Events.Single(e => e.ToString() == "a");
                var cycle = automaton.Events.Single(e => e.ToString() == "b");
                var word = AutomatonFamilies.CernyWord(n, reset, cycle);

                Assert.Equal(AutomatonFamilies.CernyThreshold(n), (n - 1) * (n - 1));
                Assert.Equal((n - 1) * (n - 1), word.Count);
                Assert.True(automaton.IsSynchronizing());
                Assert.True(automaton.IsPairSynchronizable());
                Assert.True(automaton.IsComplete());
                Assert.Equal((n - 1) * (n - 1), automaton.ResetThreshold());

                var shortest = automaton.ShortestResetWord();
                Assert.Equal((n - 1) * (n - 1), shortest.Count);
                Assert.Equal(1, automaton.Rank(word));
                Assert.Equal("1", automaton.Image(word).Single().ToString());
                Assert.Equal(n, automaton.Rank(System.Array.Empty<AbstractEvent>()));
            }
        }

        [Fact]
        public void WielandtThresholdMatchesTheFormula()
        {
            for (var n = 3; n <= 8; n++)
            {
                var automaton = AutomatonFamilies.Wielandt(n);
                Assert.Equal(AutomatonFamilies.WielandtThreshold(n), automaton.ResetThreshold());
                var word = automaton.ShortestResetWord();
                Assert.Equal("1", automaton.Image(word).Single().ToString());
            }
        }

        [Fact]
        public void HeuristicsResetCernyAndRandomAutomata()
        {
            for (var n = 2; n <= 6; n++)
            {
                var automaton = AutomatonFamilies.Cerny(n);
                var exact = automaton.ResetThreshold().Value;
                AssertResets(automaton, automaton.EppsteinResetWord(), exact);
                AssertResets(automaton, automaton.GreedyResetWord(), exact);
                AssertResets(automaton, automaton.CycleResetWord(), exact);
                AssertResets(automaton, automaton.NatarajanResetWord(), exact);
                AssertResets(automaton, automaton.SynchroPResetWord(), exact);
                AssertResets(automaton, automaton.SynchroPLResetWord(), exact);
                var bound = (n * n * n - n) / 6;
                Assert.True(automaton.EppsteinResetWord().Count <= bound);
                Assert.True(automaton.IsMonotonic());
                var monotonic = automaton.ShortestMonotonicResetWord();
                Assert.NotNull(monotonic);
                Assert.Equal(exact, monotonic.Count);
                Assert.Equal(1, automaton.Rank(monotonic));
            }

            for (var seed = 0; seed < 12; seed++)
            {
                var automaton = RandomAutomata.Complete(6, 2, seed);
                if (!automaton.IsSynchronizing()) continue;
                AssertResets(automaton, automaton.EppsteinResetWord(), automaton.ResetThreshold().Value);
                AssertResets(automaton, automaton.GreedyResetWord(), automaton.ResetThreshold().Value);
                AssertResets(automaton, automaton.CycleResetWord(), automaton.ResetThreshold().Value);
                AssertResets(automaton, automaton.NatarajanResetWord(), automaton.ResetThreshold().Value);
                AssertResets(automaton, automaton.SynchroPResetWord(), automaton.ResetThreshold().Value);
                AssertResets(automaton, automaton.SynchroPLResetWord(), automaton.ResetThreshold().Value);
            }
        }

        [Fact]
        public void RomanFiveStateExampleMatchesBothSynchroCosts()
        {
            var states = new State[5];
            for (var i = 0; i < states.Length; i++)
                states[i] = new State(i.ToString(System.Globalization.CultureInfo.InvariantCulture), i == 0 ? Marking.Marked : Marking.Unmarked);
            var a = new Event("a", Controllability.Controllable);
            var b = new Event("b", Controllability.Controllable);
            int[] byA = { 0, 0, 3, 2, 4 };
            int[] byB = { 3, 0, 1, 4, 2 };
            var transitions = new Transition[10];
            for (var i = 0; i < 5; i++)
            {
                transitions[(2 * i)] = new Transition(states[i], a, states[byA[i]]);
                transitions[(2 * i) + 1] = new Transition(states[i], b, states[byB[i]]);
            }

            var automaton = new DeterministicFiniteAutomaton(transitions, states[0], "A0");
            var query = new ResetQuery { Alphabet = new[] { a, b } };

            Assert.Equal("abbabbbababba", string.Join("", Names(automaton.SynchroPLResetWord(query))));
            Assert.Equal(13, automaton.SynchroPLResetWord(query).Count);
            Assert.Equal("ababbabbbababba", string.Join("", Names(automaton.SynchroPResetWord(query))));
            Assert.Equal(15, automaton.SynchroPResetWord(query).Count);
            Assert.Equal("abbababbababba", string.Join("", Names(automaton.SynchroPLResetWord(query, SynchroCost.PairwiseDelta))));
            Assert.Equal("ababbabbbababba", string.Join("", Names(automaton.SynchroPResetWord(query, SynchroCost.PairwiseDelta))));
            Assert.Equal(1, automaton.Rank(automaton.SynchroPLResetWord(query, SynchroCost.PairwiseDelta)));
            Assert.NotNull(automaton.NatarajanResetWord(query));
            Assert.Equal(1, automaton.Rank(automaton.NatarajanResetWord(query)));
        }

        [Fact]
        public void WielandtIsMonotonicAndTheIntervalSearchMeetsTheThreshold()
        {
            for (var n = 3; n <= 6; n++)
            {
                var automaton = AutomatonFamilies.Wielandt(n);
                Assert.True(automaton.IsMonotonic());
                var word = automaton.ShortestMonotonicResetWord();
                Assert.Equal(automaton.ResetThreshold().Value, word.Count);
                Assert.Equal(1, automaton.Rank(word));
                var bound = (n * n) - (2 * n) + 1;
                Assert.True(word.Count <= bound);
            }
        }

        [Fact]
        public void ExactSearchAgreesWithBruteForceOnSmallAutomata()
        {
            for (var seed = 0; seed < 25; seed++)
            {
                var complete = RandomAutomata.Complete(seed % 3 + 2, 2, seed);
                Agree(complete);
                var partial = RandomAutomata.Partial(4, 2, 0.75, seed + 100);
                Agree(partial);
            }

            var stuck = Identity(2);
            Assert.False(stuck.IsSynchronizing());
            Assert.False(stuck.IsPairSynchronizable());
            Assert.Null(stuck.ShortestResetWord());
        }

        [Fact]
        public void PairTestAgreesWithThePowerSetOnCompleteAutomata()
        {
            for (var seed = 0; seed < 20; seed++)
            {
                var automaton = RandomAutomata.Complete(5, 2, seed);
                Assert.Equal(automaton.IsPairSynchronizable(), automaton.IsSynchronizing());
            }
        }

        [Fact]
        public void CarefulSynchronizationTreatsHolesAndDisabledEventsAsUndefined()
        {
            var q0 = new State("0");
            var q1 = new State("1");
            var a = new Event("a", Controllability.Controllable);
            var b = new Event("b", Controllability.Controllable);
            var automaton = new DeterministicFiniteAutomaton(
                new[]
                {
                    new Transition(q0, a, q1),
                    new Transition(q0, b, q0),
                    new Transition(q1, b, q0)
                },
                q0,
                "partial");

            Assert.False(automaton.IsComplete());
            var word = automaton.ShortestResetWord();
            Assert.Equal(new[] { "b" }, Names(word));
            Assert.Null(automaton.Image(new[] { a }));

            var guarded = automaton.ShortestResetWord(new ResetQuery
            {
                Enabled = (state, ev) => !(state.Equals(q0) && ev.Equals(b))
            });
            Assert.Null(guarded);
        }

        [Fact]
        public void SubsetSynchronizationAndSyncIntoAState()
        {
            var automaton = AutomatonFamilies.Cerny(4);
            var one = automaton.States.Single(state => state.ToString() == "1");
            var intoOne = automaton.ShortestResetWord(new ResetQuery { Into = new[] { one } });
            Assert.Equal(9, intoOne.Count);
            Assert.Equal("1", automaton.Image(intoOne).Single().ToString());

            var zero = automaton.InitialState;
            var pair = automaton.ShortestResetWord(new ResetQuery { From = new[] { zero, one } });
            Assert.NotNull(pair);
            Assert.Single(automaton.Image(pair, new[] { zero, one }));

            var toInitial = automaton.ShortestResetToInitialState();
            Assert.Equal("0", automaton.Image(toInitial).Single().ToString());
        }

        [Fact]
        public void GlobalSelfLoopsRoundTripAndRejectARealEdge()
        {
            var idle = new State("0", Marking.Marked);
            var busy = new State("1");
            var start = new Event("a", Controllability.Controllable);
            var finish = new Event("b", Controllability.Uncontrollable);
            var loop = new Event("e", Controllability.Uncontrollable);
            var automaton = new DeterministicFiniteAutomaton(
                new[]
                {
                    new Transition(idle, start, busy),
                    new Transition(busy, finish, idle),
                    new Transition(idle, loop, idle),
                    new Transition(busy, loop, busy)
                },
                idle,
                "G");

            var stripped = automaton.RemoveGlobalSelfLoops();
            Assert.Equal(2, stripped.Transitions.Count());
            Assert.DoesNotContain(stripped.Events, ev => ev.Equals(loop));
            Assert.Same(stripped, stripped.RemoveGlobalSelfLoops());

            var restored = stripped.AddGlobalSelfLoops(new[] { loop });
            Assert.Equal(4, restored.Transitions.Count());
            Assert.Equal(2, restored.Transitions.Count(transition => transition.Trigger.Equals(loop) && transition.Origin.Equals(transition.Destination)));
            Assert.Throws<ArgumentException>(() => automaton.AddGlobalSelfLoops(new[] { start }));
        }

        private static void AssertResets(DeterministicFiniteAutomaton automaton, System.Collections.Generic.IReadOnlyList<AbstractEvent> word, int exact)
        {
            Assert.NotNull(word);
            Assert.Equal(1, automaton.Rank(word));
            Assert.True(word.Count >= exact);
        }

        private static void Agree(DeterministicFiniteAutomaton automaton)
        {
            var letters = new System.Collections.Generic.List<AbstractEvent>();
            foreach (var ev in automaton.Events)
            {
                if (!ev.Equals(SynchronousProduct.RetentionEvent)) letters.Add(ev);
            }

            var exact = automaton.TryShortestResetWord(new ResetQuery { Alphabet = letters });
            var brute = Brute(automaton, letters, 6);
            if (exact.Found && exact.Word.Count <= 6)
                Assert.Equal(exact.Word.Count, brute);
            else if (!exact.Found && exact.Exhausted)
                Assert.Null(brute);
            else if (brute.HasValue)
                Assert.True(exact.Found && exact.Word.Count == brute.Value);
        }

        private static int? Brute(DeterministicFiniteAutomaton automaton, System.Collections.Generic.List<AbstractEvent> letters, int maxLength)
        {
            var chosen = new AbstractEvent[maxLength];
            for (var length = 0; length <= maxLength; length++)
            {
                if (Find(automaton, letters, chosen, 0, length)) return length;
            }

            return null;
        }

        private static bool Find(DeterministicFiniteAutomaton automaton, System.Collections.Generic.List<AbstractEvent> letters, AbstractEvent[] chosen, int position, int length)
        {
            if (position == length)
            {
                var word = new AbstractEvent[length];
                System.Array.Copy(chosen, word, length);
                var image = automaton.Image(word);
                return image != null && image.Count == 1;
            }

            foreach (var letter in letters)
            {
                chosen[position] = letter;
                if (Find(automaton, letters, chosen, position + 1, length)) return true;
            }

            return false;
        }

        private static DeterministicFiniteAutomaton Identity(int states)
        {
            var q = new State[states];
            var transitions = new System.Collections.Generic.List<Transition>();
            var a = new Event("a", Controllability.Controllable);
            for (var i = 0; i < states; i++)
            {
                q[i] = new State(i.ToString(System.Globalization.CultureInfo.InvariantCulture));
                transitions.Add(new Transition(q[i], a, q[i]));
            }

            return new DeterministicFiniteAutomaton(transitions, q[0], "id");
        }

        private static string[] Names(System.Collections.Generic.IEnumerable<AbstractEvent> word)
        {
            var list = new System.Collections.Generic.List<string>();
            foreach (var ev in word) list.Add(ev.ToString());
            return list.ToArray();
        }
    }
}
