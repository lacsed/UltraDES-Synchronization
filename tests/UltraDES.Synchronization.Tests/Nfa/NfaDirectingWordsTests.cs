#nullable enable
using UltraDES.Synchronization.Nfa;
using Xunit;

namespace UltraDES.Synchronization.Tests.Nfa
{
    /// <summary>Checks exact directing conditions, path survival, restrictions and search limits.</summary>
    public class NfaDirectingWordsTests
    {
        private static IndexedNfa Unary(params (int Source, int Event, int Target)[] transitions) =>
            new IndexedNfa("unary", new[] { new NfaStateInfo(0, "p"), new NfaStateInfo(1, "q") },
                new[] { new NfaEventInfo(0, "a") }, transitions);

        private static IndexedNfa BranchAndDrop() => new IndexedNfa("partial",
            new[] { new NfaStateInfo(0, "p"), new NfaStateInfo(1, "q") },
            new[] { new NfaEventInfo(0, "branch"), new NfaEventInfo(1, "drop") },
            new[] { (0, 0, 0), (0, 0, 1), (1, 0, 0), (1, 0, 1), (0, 1, 0) });

        /// <summary>The images {p,q} and {q} intersect but remain unequal under every further letter.</summary>
        [Fact]
        public void D3DoesNotImplyD2OrD1()
        {
            var nfa = Unary((0, 0, 0), (0, 0, 1), (1, 0, 1));

            var result = nfa.ShortestD3Word();

            Assert.True(result.Found);
            Assert.Equal(DirectingMode.D3, result.Mode);
            Assert.Equal(new[] { 0 }, result.Word);
            Assert.Equal(nfa.AllStates, result.FinalSubset);
            Assert.True(nfa.VerifyDirectingWord(DirectingMode.D3, result.Word));
            Assert.False(nfa.VerifyDirectingWord(DirectingMode.D2, result.Word));
            Assert.False(nfa.IsD2Directable());
            Assert.False(nfa.IsD1Directable());
        }

        /// <summary>Every nonempty word has the same two-element image from each start.</summary>
        [Fact]
        public void D2ImpliesD3ButNotD1()
        {
            var nfa = Unary((0, 0, 0), (0, 0, 1), (1, 0, 0), (1, 0, 1));

            var result = nfa.ShortestD2Word();

            Assert.Equal(new[] { "a" }, result.WordNames);
            Assert.True(nfa.IsD3Directable());
            Assert.True(nfa.VerifyDirectingWord(DirectingMode.D2, result.Word));
            Assert.True(nfa.VerifyDirectingWord(DirectingMode.D3, result.Word));
            Assert.False(nfa.VerifyDirectingWord(DirectingMode.D1, result.Word));
            Assert.Equal(SearchStatus.NotFound, nfa.ShortestD1Word().Status);
        }

        /// <summary>A complete deterministic reset satisfies all three definitions.</summary>
        [Theory]
        [InlineData(DirectingMode.D1)]
        [InlineData(DirectingMode.D2)]
        [InlineData(DirectingMode.D3)]
        public void D1ResetIsShortestForEveryMode(DirectingMode mode)
        {
            var nfa = Unary((0, 0, 1), (1, 0, 1));

            var result = nfa.ShortestDirectingWord(mode);

            Assert.Equal(SearchStatus.Found, result.Status);
            Assert.Equal(new[] { 0 }, result.Word);
            Assert.Equal(new[] { 1 }, result.FinalSubset.ToList());
            Assert.True(nfa.VerifyDirectingWord(mode, result.Word));
            Assert.False(nfa.VerifyDirectingWord(mode, Array.Empty<int>()));
        }

        /// <summary>A permutation cannot direct in any mode, and empty images cannot witness D2.</summary>
        [Fact]
        public void DisjointOrDeadImagesNeverDirect()
        {
            var swap = Unary((0, 0, 1), (1, 0, 0));
            var dead = Unary();

            Assert.False(swap.IsD1Directable());
            Assert.False(swap.IsD2Directable());
            Assert.False(swap.IsD3Directable());
            Assert.False(dead.IsD2Directable());
            Assert.False(dead.VerifyDirectingWord(DirectingMode.D2, new[] { 0 }));

            // An unreachable dead state must not force D1 to track both permutations of the starts.
            var restricted = new IndexedNfa("restricted swap",
                swap.States.Append(new NfaStateInfo(2, "unreachable")), swap.Events, new[] { (0, 0, 1), (1, 0, 0) });
            var options = new NfaDirectingSearchOptions
            {
                StartStates = BitSet.FromIndices(3, new[] { 0, 1 }), NodeBudget = 1
            };
            Assert.Equal(SearchStatus.NotFound, restricted.ShortestD1Word(options).Status);
        }

        /// <summary>Branching preserves the union but allows both starts to survive the partial letter.</summary>
        [Fact]
        public void PartialResetNeedsDistinctTuplesWithTheSameUnion()
        {
            var nfa = BranchAndDrop();
            var careful = new NfaDirectingSearchOptions { Careful = true, NodeBudget = 1 };

            var result = nfa.ShortestD1Word();

            Assert.False(nfa.VerifyDirectingWord(DirectingMode.D1, new[] { 1 }));
            Assert.Equal(new[] { 0, 1 }, result.Word);
            Assert.Equal(new[] { "branch", "drop" }, result.WordNames);
            Assert.True(nfa.VerifyDirectingWord(DirectingMode.D1, result.Word));
            Assert.False(nfa.VerifyDirectingWord(DirectingMode.D1, result.Word, careful));
            Assert.Equal(SearchStatus.NotFound, nfa.ShortestD1Word(careful).Status);
        }

        /// <summary>The target relaxes the singleton requirement but cannot excuse a lost start.</summary>
        [Fact]
        public void TargetAllowsDistinctNonemptyImagesOnly()
        {
            var states = Enumerable.Range(0, 4).Select(i => new NfaStateInfo(i, $"q{i}", isInitial: i < 2));
            var nfa = new IndexedNfa("target", states, new[] { new NfaEventInfo(0, "lose"), new NfaEventInfo(1, "move") },
                new[] { (0, 0, 2), (0, 1, 2), (1, 1, 3) });
            var options = new NfaDirectingSearchOptions { TargetStates = BitSet.FromIndices(4, new[] { 2, 3 }) };

            var result = nfa.ShortestD1Word(options);

            Assert.Equal(new[] { 1 }, result.Word);
            Assert.Equal(options.TargetStates, result.FinalSubset);
            Assert.False(nfa.VerifyDirectingWord(DirectingMode.D1, new[] { 0 }, options));
            Assert.True(nfa.VerifyDirectingWord(DirectingMode.D1, result.Word, options));
            Assert.False(nfa.VerifyDirectingWord(DirectingMode.D2, result.Word, options));
            Assert.False(nfa.VerifyDirectingWord(DirectingMode.D3, result.Word, options));
            Assert.False(nfa.IsD1Directable());
        }

        /// <summary>An unsafe branch invalidates the entire step even if a safe common state exists.</summary>
        [Fact]
        public void UnsafeOutcomesAreRejectedRatherThanFiltered()
        {
            var nfa = new IndexedNfa("unsafe", new[]
            {
                new NfaStateInfo(0, "p"), new NfaStateInfo(1, "q"), new NfaStateInfo(2, "bad", isUnsafe: true)
            }, new[] { new NfaEventInfo(0, "risk") }, new[] { (0, 0, 0), (0, 0, 2), (1, 0, 0) });
            var allow = new NfaDirectingSearchOptions { AvoidUnsafe = false };

            var result = nfa.ShortestD3Word(allow);

            Assert.Equal(new[] { 0, 2 }, result.FinalSubset.ToList());
            Assert.False(nfa.IsD3Directable());
            Assert.False(nfa.VerifyDirectingWord(DirectingMode.D3, result.Word));
            Assert.True(nfa.VerifyDirectingWord(DirectingMode.D3, result.Word, allow));
        }

        /// <summary>Safe commands agree after projecting the reflexive closure onto the retained layer.</summary>
        [Fact]
        public void TwoLayerCommandsMatchSafeContractionOnRetainedStates()
        {
            var states = Enumerable.Range(0, 7).Select(i => new NfaStateInfo(i, $"q{i}", isInitial: i < 2, isUnsafe: i == 2));
            var nfa = new IndexedNfa("two layers", states, new[]
            {
                new NfaEventInfo(0, "n0", isControllable: false), new NfaEventInfo(1, "risk"),
                new NfaEventInfo(2, "n2", isControllable: false), new NfaEventInfo(3, "safe")
            }, new[]
            {
                (0, 1, 3), (1, 1, 4), (3, 0, 0), (3, 2, 2), (4, 0, 0),
                (0, 3, 5), (1, 3, 6), (5, 0, 0), (6, 0, 0)
            });
            var contracted = nfa.ContractTwoLayer(excludeUnsafeTransitions: true);
            var commands = new NfaDirectingSearchOptions
            {
                ControllableEventsOnly = true, UseUncontrollableReach = true, Careful = true
            };

            var weak = nfa.ShortestD3Word(commands);
            var reset = contracted.ShortestD1Word(new NfaDirectingSearchOptions { Careful = true });

            Assert.Equal(new[] { "safe" }, weak.WordNames);
            Assert.Equal(reset.WordNames, weak.WordNames);
            Assert.Equal(new[] { 0, 5, 6 }, weak.FinalSubset.ToList());
            Assert.Equal(reset.FinalSubset.ToList(), weak.FinalSubset.ToList().Where(i => i < contracted.StateCount));
            // Reflexive closure retains both intermediate states; contraction does not.
            Assert.False(nfa.IsD1Directable(commands));
            commands.TargetStates = BitSet.FromIndices(7, new[] { 0, 5, 6 });
            Assert.Equal(reset.WordNames, nfa.ShortestD1Word(commands).WordNames);
            commands.AvoidUnsafe = false;
            Assert.False(nfa.VerifyDirectingWord(DirectingMode.D3, new[] { 1 }, commands));
            commands.Careful = false;
            Assert.True(nfa.VerifyDirectingWord(DirectingMode.D3, new[] { 1 }, commands));
            Assert.False(nfa.VerifyDirectingWord(DirectingMode.D3, new[] { 3, 0 }, commands));
        }

        /// <summary>Initial closure acts on each start separately and may already give a common successor.</summary>
        [Fact]
        public void InitialClosureCanDirectWithoutAnyCommands()
        {
            var nfa = new IndexedNfa("initial closure", Unary().States,
                new[] { new NfaEventInfo(0, "n", isControllable: false) }, new[] { (0, 0, 1) });
            var options = new NfaDirectingSearchOptions
            {
                UseUncontrollableReach = true, ControllableEventsOnly = true, MaxLength = 0
            };

            var result = nfa.ShortestD3Word(options);

            Assert.True(result.Found);
            Assert.Empty(result.Word);
            Assert.Equal(nfa.AllStates, result.FinalSubset);
            Assert.False(nfa.IsD2Directable(options));
            Assert.False(nfa.IsD1Directable(options));
            options.UseUncontrollableReach = false;
            Assert.False(nfa.IsD3Directable(options));
        }

        /// <summary>An explicit singleton overrides the default starts; no starts cannot give a witness.</summary>
        [Fact]
        public void EmptyWordStillRequiresANonemptyStart()
        {
            var nfa = Unary();
            var options = new NfaDirectingSearchOptions { StartStates = BitSet.FromIndices(2, new[] { 1 }) };

            var result = nfa.ShortestD1Word(options);

            Assert.True(result.Found);
            Assert.Empty(result.Word);
            Assert.Equal(options.StartStates, result.FinalSubset);
            Assert.Equal(1, result.ExploredNodes);
            options.StartStates = BitSet.FromIndices(2, Array.Empty<int>());
            Assert.False(nfa.IsD1Directable(options));
        }

        /// <summary>The length bound is inclusive and the node budget counts the root and the goal.</summary>
        [Fact]
        public void NodeBudgetIsDistinctFromLengthLimit()
        {
            var nfa = BranchAndDrop();
            var options = new NfaDirectingSearchOptions { NodeBudget = 2 };

            var result = nfa.ShortestD1Word(options);

            Assert.Equal(SearchStatus.BudgetExceeded, result.Status);
            Assert.Equal(2, result.ExploredNodes);
            Assert.False(result.Found);
            Assert.Empty(result.Word);
            Assert.Throws<SynchronizationBudgetException>(() => nfa.IsD1Directable(options));
            options.MaxLength = 1;
            Assert.Equal(SearchStatus.NotFound, nfa.ShortestD1Word(options).Status);
            options.MaxLength = 2;
            options.NodeBudget = 3;
            Assert.True(nfa.IsD1Directable(options));
        }

        /// <summary>Cancellation interrupts the search even if the root would be a goal.</summary>
        [Fact]
        public void PreCanceledTokenStopsBeforeRoot()
        {
            var token = new CancellationToken(canceled: true);
            var nfa = Unary();
            var options = new NfaDirectingSearchOptions { TargetStates = nfa.AllStates };

            var error = Assert.Throws<OperationCanceledException>(() => nfa.ShortestD1Word(options, token));

            Assert.Equal(token, error.CancellationToken);
        }
    }
}
