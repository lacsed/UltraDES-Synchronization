using UltraDES;
using Xunit;

namespace UltraDES.Synchronization.Tests
{
    /// <summary>Checks exactness, deterministic parallel expansion and heuristic witnesses.</summary>
    public class AdvancedResetTests
    {
        /// <summary>Compares both exact searches and bounds heuristic lengths on slowly synchronizing families.</summary>
        [Fact]
        public void ClassicalFamiliesHaveExactThresholdsAndValidHeuristicWords()
        {
            for (var n = 2; n <= 9; n++)
                CheckFamily(AutomatonFamilies.Cerny(n), (n - 1) * (n - 1));
            for (var n = 3; n <= 8; n++)
                CheckFamily(AutomatonFamilies.Wielandt(n), n * n - 3 * n + 3);
        }

        private static void CheckFamily(DeterministicFiniteAutomaton automaton, int threshold)
        {
            Assert.Equal(threshold, automaton.ShortestResetWord().Count);
            var exact = automaton.ShortestResetWordBidirectional();
            Assert.Equal(threshold, exact.Count);
            Assert.Equal(1, automaton.Rank(exact));
            var beam = automaton.BeamSearchResetWord();
            Assert.Equal(threshold, beam.Count);
            Assert.Equal(1, automaton.Rank(beam));
            foreach (var word in new[] { automaton.FastSynchroResetWord(), automaton.NatarajanAlgorithm2PrimeResetWord() })
            {
                Assert.NotNull(word);
                Assert.Equal(1, automaton.Rank(word));
                Assert.InRange(word.Count, threshold, 3 * threshold);
            }
        }

        /// <summary>Checks that inclusion pruning can avoid storing the full reachable power set.</summary>
        [Fact]
        public void BidirectionalSearchHandlesAnAsymmetricFrontierWithinBudget()
        {
            var automaton = AutomatonFamilies.Cerny(20);
            var query = new ResetQuery { NodeBudget = 5000 };
            Assert.False(automaton.TryShortestResetWord(query).Exhausted);
            var word = automaton.ShortestResetWordBidirectional(query);
            Assert.Equal(19 * 19, word.Count);
            Assert.Equal(1, automaton.Rank(word));
        }

        /// <summary>Compares random total and partial searches, including constrained sources and targets.</summary>
        [Fact]
        public void RandomSearchesAgreeOnExistenceAndShortestLength()
        {
            for (var seed = 0; seed < 80; seed++)
            {
                var complete = RandomAutomata.Complete(7, 3, seed);
                Agree(complete, new ResetQuery());
                var fast = complete.FastSynchroResetWord();
                Assert.Equal(complete.IsSynchronizing(), fast != null);
                if (fast != null) Assert.Equal(1, complete.Rank(fast));

                var partial = RandomAutomata.Partial(7, 3, 0.85, seed);
                Agree(partial, new ResetQuery());
                Agree(partial, new ResetQuery
                {
                    From = partial.States.Take(3).ToArray(),
                    Into = partial.States.Skip(2).Take(3).ToArray(),
                    Singleton = seed % 2 == 0,
                    Alphabet = partial.Events.Reverse().ToArray(),
                    Enabled = (state, ev) => state.ToString() != "1" || ev.ToString() != "e0"
                });
            }
        }

        private static void Agree(DeterministicFiniteAutomaton automaton, ResetQuery query)
        {
            var expected = automaton.ShortestResetWord(query);
            foreach (var word in new[] { automaton.ShortestResetWordBidirectional(query), automaton.BeamSearchResetWord(128, query: query) })
            {
                Assert.Equal(expected?.Count, word?.Count);
                if (word == null) continue;
                var image = automaton.Image(Array.Empty<AbstractEvent>(), query.From);
                foreach (var ev in word)
                {
                    if (query.Enabled != null) Assert.All(image, state => Assert.True(query.Enabled(state, ev)));
                    image = automaton.Image(new[] { ev }, image);
                    Assert.NotNull(image);
                }
                if (query.Singleton) Assert.Single(image);
                if (query.Into != null) Assert.All(image, state => Assert.Contains(state, query.Into));
            }
        }

        /// <summary>Checks a strict inclusion meeting with a hole outside the active image.</summary>
        [Fact]
        public void CarefulSuffixMayBeUndefinedOutsideTheForwardImage()
        {
            var q = Enumerable.Range(0, 4).Select(i => new State(i.ToString())).ToArray();
            var a = new Event("a", Controllability.Controllable);
            var b = new Event("b", Controllability.Controllable);
            var transitions = q.Select((state, i) => new Transition(state, a, q[i % 2]))
                .Concat(q.Take(3).Select(state => new Transition(state, b, q[2])));
            var automaton = new DeterministicFiniteAutomaton(transitions, q[0], "strict inclusion");
            var query = new ResetQuery { Into = new[] { q[2] } };
            // Forward image {0,1} is properly contained in the backward preimage {0,1,2}.
            Assert.Equal(new AbstractEvent[] { a, b }, automaton.ShortestResetWordBidirectional(query));
            Assert.Equal(new AbstractEvent[] { a, b }, automaton.FastSynchroResetWord());
            query.Enabled = (state, ev) => !state.Equals(q[1]) || !ev.Equals(b);
            Assert.Null(automaton.ShortestResetWordBidirectional(query));
            Assert.Null(automaton.BeamSearchResetWord(query: query));
        }

        /// <summary>Forces Algorithm 2′ to use its cyclic gap, including wraparound, after global failure.</summary>
        [Fact]
        public void TripleSearchResetsOnlyTheDesignatedBlock()
        {
            var q = Enumerable.Range(0, 4).Select(i => new State(i.ToString())).ToArray();
            var a = new Event("a", Controllability.Controllable);
            var automaton = new DeterministicFiniteAutomaton(
                q.Select((state, i) => new Transition(state, a, q[i / 2 * 2])), q[0], "two blocks");
            Assert.Null(automaton.NatarajanAlgorithm2PrimeResetWord());
            var query = new ResetQuery { From = new[] { q[0], q[1] } };
            var word = automaton.NatarajanAlgorithm2PrimeResetWord(query, q);
            Assert.Equal(new AbstractEvent[] { a }, word);
            Assert.Single(automaton.Image(word, query.From));
            Assert.Equal(2, automaton.Rank(word));
            Assert.Null(automaton.NatarajanAlgorithm2PrimeResetWord(query, new[] { q[0], q[2], q[1], q[3] }));
            query.From = new[] { q[1], q[2] };
            Assert.Null(automaton.NatarajanAlgorithm2PrimeResetWord(query, q));

            var cerny = AutomatonFamilies.Cerny(5);
            query.From = cerny.States.Take(2);
            Assert.Equal(cerny.NatarajanResetWord(), cerny.NatarajanAlgorithm2PrimeResetWord(query));
        }

        /// <summary>Checks depth, budget and empty-word boundaries.</summary>
        [Fact]
        public void BeamLimitsAndQueryGoalsAreRespected()
        {
            var automaton = AutomatonFamilies.Cerny(4);
            Assert.Throws<ArgumentOutOfRangeException>(() => automaton.BeamSearchResetWord(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => automaton.BeamSearchResetWord(maxDepth: -1));
            Assert.Null(automaton.BeamSearchResetWord(maxDepth: 8));
            Assert.Equal(9, automaton.BeamSearchResetWord(maxDepth: 9).Count);
            var query = new ResetQuery { NodeBudget = 1 };
            Assert.Throws<SynchronizationBudgetException>(() => automaton.BeamSearchResetWord(query: query));
            Assert.Throws<SynchronizationBudgetException>(() => automaton.ShortestResetWordBidirectional(query));
            query.From = new[] { automaton.InitialState };
            Assert.Empty(automaton.BeamSearchResetWord(maxDepth: 0, query: query));
            Assert.Empty(automaton.ShortestResetWordBidirectional(query));
            Assert.Empty(automaton.FastSynchroResetWord(query));
            query.From = Array.Empty<AbstractState>();
            Assert.Null(automaton.ShortestResetWordBidirectional(query));
            query.From = null;
            query.NodeBudget = null;
            query.Into = new[] { automaton.InitialState };
            Agree(automaton, query);
            query.Enabled = (_, ev) => ev.ToString() != "a";
            Agree(automaton, query);
        }

        /// <summary>Forces levels of 126 subsets in both directions and compares scheduled and serial results.</summary>
        [Fact]
        public void WideFrontiersPreserveWordsAndNodeCounts()
        {
            var q = Enumerable.Range(0, 10).Select(i => new State(i.ToString())).ToArray();
            var letters = Enumerable.Range(1, 9).Select(i => new Event("a" + i, Controllability.Controllable)).ToArray();
            var transitions = letters.SelectMany((ev, i) => q.Select((state, j) =>
                new Transition(state, ev, j == i + 1 ? q[0] : state)));
            var automaton = new DeterministicFiniteAutomaton(transitions, q[0], "independent collapses");
            var serial = new ResetQuery { Alphabet = letters, ParallelExpansion = false };
            var parallel = new ResetQuery { Alphabet = letters };
            var expected = automaton.TryShortestResetWord(serial);
            Assert.Equal(512, expected.Nodes);
            Assert.Equal<AbstractEvent>(letters, expected.Word);
            var both = automaton.ShortestResetWordBidirectional(serial);
            var beam = automaton.BeamSearchResetWord(query: serial);
            Assert.Equal(9, both.Count);
            Assert.Equal(9, beam.Count);
            Assert.Equal(1, automaton.Rank(both));
            Assert.Equal(1, automaton.Rank(beam));
            for (var i = 0; i < 4; i++)
            {
                var actual = automaton.TryShortestResetWord(parallel);
                Assert.Equal(expected.Nodes, actual.Nodes);
                Assert.Equal(expected.Word, actual.Word);
                Assert.Equal(both, automaton.ShortestResetWordBidirectional(parallel));
                Assert.Equal(beam, automaton.BeamSearchResetWord(query: parallel));
            }
            parallel.NodeBudget = 200;
            var stopped = automaton.TryShortestResetWord(parallel);
            Assert.False(stopped.Exhausted);
            Assert.Equal(201, stopped.Nodes);
        }

        /// <summary>Repeats Roman's five-state experiment for both published scoring rules.</summary>
        [Fact]
        public void ParallelPairTablesPreserveRomanWords()
        {
            var q = Enumerable.Range(0, 5).Select(i => new State(i.ToString())).ToArray();
            var a = new Event("a", Controllability.Controllable);
            var b = new Event("b", Controllability.Controllable);
            int[] byA = { 0, 0, 3, 2, 4 };
            int[] byB = { 3, 0, 1, 4, 2 };
            var automaton = new DeterministicFiniteAutomaton(q.SelectMany((state, i) => new[]
            {
                new Transition(state, a, q[byA[i]]), new Transition(state, b, q[byB[i]])
            }), q[0], "Roman");
            var query = new ResetQuery { Alphabet = new[] { a, b } };
            for (var i = 0; i < 10; i++)
            {
                Assert.Equal("ababbabbbababba", string.Concat(automaton.SynchroPResetWord(query)));
                Assert.Equal("abbabbbababba", string.Concat(automaton.SynchroPLResetWord(query)));
                Assert.Equal("ababbabbbababba", string.Concat(automaton.SynchroPResetWord(query, SynchroCost.PairwiseDelta)));
                Assert.Equal("abbababbababba", string.Concat(automaton.SynchroPLResetWord(query, SynchroCost.PairwiseDelta)));
            }
        }

        /// <summary>Checks cancellation before indexing or accepting a trivial goal.</summary>
        [Fact]
        public void PreCanceledSearchesThrow()
        {
            var automaton = AutomatonFamilies.Cerny(4);
            var token = new CancellationToken(true);
            var query = new ResetQuery { CancellationToken = token, From = new[] { automaton.InitialState } };
            Assert.Throws<OperationCanceledException>(() => automaton.ShortestResetWord(query));
            Assert.Throws<OperationCanceledException>(() => automaton.TryShortestResetWord(query));
            Assert.Throws<OperationCanceledException>(() => automaton.ShortestResetWordBidirectional(cancellationToken: token));
            Assert.Throws<OperationCanceledException>(() => automaton.BeamSearchResetWord(cancellationToken: token));
            Assert.Throws<OperationCanceledException>(() => automaton.FastSynchroResetWord(query));
            Assert.Throws<OperationCanceledException>(() => automaton.NatarajanAlgorithm2PrimeResetWord(query));
            Assert.Throws<OperationCanceledException>(() => automaton.SynchroPResetWord(query));
            Assert.Throws<OperationCanceledException>(() => automaton.SynchroPLResetWord(query));
            Assert.Throws<OperationCanceledException>(() => automaton.ShortestMooreHomingWord(_ => "x", cancellationToken: token));
            Assert.Throws<OperationCanceledException>(() => automaton.SynthesizeOpacityReset(
                automaton.States, automaton.States, automaton.Events, OpacityGoal.Inclusion, cancellationToken: token));
            Assert.Throws<OperationCanceledException>(() => automaton.ShortestAnonymousWord(
                automaton.States, automaton.States, automaton.Events, 1, cancellationToken: token));
        }

        /// <summary>Triggers cancellation inside guard and output callbacks without timing assumptions.</summary>
        [Fact]
        public void CancellationDuringExpansionInterruptsSearch()
        {
            var automaton = AutomatonFamilies.Cerny(8);
            foreach (var search in new Action<ResetQuery>[]
            {
                query => automaton.ShortestResetWord(query),
                query => automaton.ShortestResetWordBidirectional(query),
                query => automaton.BeamSearchResetWord(query: query),
                query => automaton.FastSynchroResetWord(query),
                query => automaton.NatarajanAlgorithm2PrimeResetWord(query),
                query => automaton.SynchroPLResetWord(query)
            })
            {
                using var source = new CancellationTokenSource();
                var calls = 0;
                var query = new ResetQuery
                {
                    CancellationToken = source.Token,
                    Enabled = (_, _) =>
                    {
                        if (++calls == 12) source.Cancel();
                        return true;
                    }
                };
                var error = Assert.Throws<OperationCanceledException>(() => search(query));
                Assert.Equal(source.Token, error.CancellationToken);
            }

            using var output = new CancellationTokenSource();
            Assert.Throws<OperationCanceledException>(() => automaton.ShortestMealyDistinguishingWord((state, _) =>
            {
                output.Cancel();
                return state.ToString();
            }, cancellationToken: output.Token));
        }
    }
}
