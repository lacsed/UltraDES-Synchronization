#nullable enable
using UltraDES.Synchronization.Nfa;
using Xunit;

namespace UltraDES.Synchronization.Tests.Nfa
{
    /// <summary>Checks optimal observation policies and their replay under adversarial outcomes.</summary>
    public sealed class NfaAdaptiveRecoveryTests
    {
        private static IndexedNfa Disconnected() => new IndexedNfa("disconnected",
            new[]
            {
                new NfaStateInfo(0, "left", isInitial: true),
                new NfaStateInfo(1, "right", isInitial: true, observation: ""),
                new NfaStateInfo(2, "l1", observation: "L"),
                new NfaStateInfo(3, "l2", observation: "L"),
                new NfaStateInfo(4, "r1", observation: "R"),
                new NfaStateInfo(5, "r2", observation: "R")
            },
            new[] { new NfaEventInfo(0, "probe"), new NfaEventInfo(1, "align left"), new NfaEventInfo(2, "align right") },
            new[]
            {
                (0, 0, 2), (0, 0, 3), (1, 0, 4), (1, 0, 5),
                (2, 1, 2), (3, 1, 2), (4, 2, 4), (5, 2, 4)
            });

        /// <summary>Two closed components preclude a common D3 destination, but a probe selects the right action.</summary>
        [Fact]
        public void AdaptiveRecoverySucceedsWithoutAnyD3DirectingWord()
        {
            var nfa = Disconnected();
            // The two initial states stay in disjoint sets by induction on every preset word.
            var left = BitSet.FromIndices(6, new[] { 0, 2, 3 });
            var right = BitSet.FromIndices(6, new[] { 1, 4, 5 });
            foreach (var ev in nfa.Events)
            {
                Assert.True(nfa.Image(left, ev.Index).IsSubsetOf(left));
                Assert.True(nfa.Image(right, ev.Index).IsSubsetOf(right));
            }

            var shallow = new NfaAdaptiveRecoveryOptions { MaxDepth = 1 };
            Assert.Equal(SearchStatus.NotFound, nfa.SynthesizeRecoveryStrategy(shallow).Status);
            var result = nfa.SynthesizeRecoveryStrategy();

            Assert.True(result.Found);
            Assert.Equal(2, result.MaxDepth);
            var root = Assert.IsType<NfaRecoveryNode>(result.Root);
            Assert.Equal("probe", root.ActionEventName);
            Assert.Equal(2, root.Branches.Count);
            Assert.Equal("align left", root.Branches["L"].ActionEventName);
            Assert.Equal("align right", root.Branches["R"].ActionEventName);
            Assert.True(nfa.VerifyStrategy(root));
            Assert.False(nfa.VerifyStrategy(root, shallow));
            Assert.False(nfa.VerifyStrategy(root, new NfaAdaptiveRecoveryOptions { TargetStates = left }));
        }

        /// <summary>Nature chooses the destination cell; even a forced unsafe sink rules out an action.</summary>
        [Fact]
        public void TwoLayerModelWaitsForNatureAndChecksSafetyBeforeFiltering()
        {
            var nfa = new IndexedNfa("two-layer",
                new[]
                {
                    new NfaStateInfo(0, "start", isInitial: true),
                    new NfaStateInfo(1, "cell A"), new NfaStateInfo(2, "cell B"),
                    new NfaStateInfo(3, "m-risk"), new NfaStateInfo(4, "m-safe"),
                    new NfaStateInfo(5, "m-align"), new NfaStateInfo(6, "fora", isUnsafe: true)
                },
                new[]
                {
                    new NfaEventInfo(0, "risk"), new NfaEventInfo(1, "safe"), new NfaEventInfo(2, "align"),
                    new NfaEventInfo(3, "nature A", false), new NfaEventInfo(4, "nature B", false),
                    new NfaEventInfo(5, "outside", false)
                },
                new[]
                {
                    (0, 0, 3), (3, 3, 1), (3, 5, 6), (6, 5, 6),
                    (0, 1, 4), (4, 3, 1), (4, 4, 2), (1, 2, 5), (2, 2, 5), (5, 3, 1)
                });
            var target = BitSet.FromIndices(7, new[] { 1, 2 });
            var options = new NfaAdaptiveRecoveryOptions { TargetStates = target };
            var region = Assert.IsType<NfaRecoveryNode>(nfa.SynthesizeRecoveryStrategy(options).Root);

            Assert.Equal("safe", region.ActionEventName);
            Assert.Equal(1, region.Depth);
            Assert.Equal(target, region.Branches[""].Belief);
            Assert.True(nfa.VerifyStrategy(region, options));

            options.RequireSingleton = true;
            Assert.False(nfa.VerifyStrategy(region, options));
            var single = Assert.IsType<NfaRecoveryNode>(nfa.SynthesizeRecoveryStrategy(options).Root);
            Assert.Equal(2, single.Depth);
            Assert.Equal("align", single.Branches[""].ActionEventName);
            Assert.Equal(new[] { 1 }, single.Branches[""].Branches[""].Belief.ToList());
            Assert.True(nfa.VerifyStrategy(single, options));

            options.ExcludeIntermediateStatesFromPost = false;
            Assert.False(nfa.VerifyStrategy(single, options));
            Assert.Equal(SearchStatus.NotFound, nfa.SynthesizeRecoveryStrategy(options).Status);
        }

        /// <summary>A hidden disturbance can leave the commanded state unchanged, move it, or make a shortcut unsafe.</summary>
        [Fact]
        public void SingleLayerClosureRetainsCommandableStatesAndRejectsUnsafeShortcut()
        {
            var nfa = new IndexedNfa("disturbance",
                new[]
                {
                    new NfaStateInfo(0, "start", isInitial: true),
                    new NfaStateInfo(1, "edge"), new NfaStateInfo(2, "center"),
                    new NfaStateInfo(3, "drifted", observation: "offset"),
                    new NfaStateInfo(4, "home"), new NfaStateInfo(5, "unsafe", isUnsafe: true)
                },
                new[]
                {
                    new NfaEventInfo(0, "shortcut"), new NfaEventInfo(1, "move"),
                    new NfaEventInfo(2, "finish"), new NfaEventInfo(3, "correct"),
                    new NfaEventInfo(4, "wind", isControllable: false, isObservable: false)
                },
                new[] { (0, 0, 1), (1, 4, 5), (1, 2, 4), (0, 1, 2), (2, 4, 3), (2, 2, 4), (3, 3, 4) });
            var options = new NfaAdaptiveRecoveryOptions { TargetStates = BitSet.FromIndices(6, new[] { 1, 4 }) };
            var root = Assert.IsType<NfaRecoveryNode>(nfa.SynthesizeRecoveryStrategy(options).Root);

            Assert.Equal("move", root.ActionEventName);
            Assert.Equal("finish", root.Branches[""].ActionEventName);
            Assert.Equal("correct", root.Branches["offset"].ActionEventName);
            Assert.True(nfa.VerifyStrategy(root, options));

            options.UseUncontrollableReach = false;
            var shortcut = Assert.IsType<NfaRecoveryNode>(nfa.SynthesizeRecoveryStrategy(options).Root);
            Assert.Equal("shortcut", shortcut.ActionEventName);
            Assert.False(nfa.VerifyStrategy(root, options));
            options.UseUncontrollableReach = true;
            Assert.False(nfa.VerifyStrategy(shortcut, options));
        }

        /// <summary>A fast best case cannot compensate for a longer worst case.</summary>
        [Fact]
        public void MinimizesTheLongestBranchAcrossCompetingPolicies()
        {
            var nfa = new IndexedNfa("tradeoff",
                new[]
                {
                    new NfaStateInfo(0, "start", isInitial: true), new NfaStateInfo(1, "far"),
                    new NfaStateInfo(2, "near"), new NfaStateInfo(3, "goal", observation: "done")
                },
                new[] { new NfaEventInfo(0, "gamble"), new NfaEventInfo(1, "steady"), new NfaEventInfo(2, "advance") },
                new[] { (0, 0, 3), (0, 0, 1), (0, 1, 2), (1, 2, 2), (2, 2, 3) });
            var options = new NfaAdaptiveRecoveryOptions { TargetStates = BitSet.FromIndices(4, new[] { 3 }) };

            var result = nfa.SynthesizeRecoveryStrategy(options);

            var root = Assert.IsType<NfaRecoveryNode>(result.Root);
            Assert.Equal("steady", root.ActionEventName);
            Assert.Equal(2, result.MaxDepth);
            Assert.True(nfa.VerifyStrategy(root, options));
        }

        /// <summary>A possible return to the same belief precludes guaranteed recovery in finite depth.</summary>
        [Fact]
        public void OneUnrecoverableBranchPreventsRecovery()
        {
            var nfa = new IndexedNfa("retry",
                new[] { new NfaStateInfo(0, "a"), new NfaStateInfo(1, "b"), new NfaStateInfo(2, "done", observation: "ok") },
                new[] { new NfaEventInfo(0, "try") }, new[] { (0, 0, 0), (0, 0, 2), (1, 0, 1), (1, 0, 2) });

            var result = nfa.SynthesizeRecoveryStrategy();

            Assert.Equal(SearchStatus.NotFound, result.Status);
            Assert.Null(result.Root);
            Assert.False(result.Found);
        }

        /// <summary>Initial closure precedes the free observation and the latter consumes no action depth.</summary>
        [Fact]
        public void InitialObservationCanRecoverAtDepthZero()
        {
            var nfa = new IndexedNfa("initial drift",
                new[] { new NfaStateInfo(0, "initial", isInitial: true), new NfaStateInfo(1, "other", observation: "seen") },
                new[] { new NfaEventInfo(0, "drift", false, false) }, new[] { (0, 0, 1) });
            var options = new NfaAdaptiveRecoveryOptions { MaxDepth = 0 };
            var root = Assert.IsType<NfaRecoveryNode>(nfa.SynthesizeRecoveryStrategy(options).Root);

            Assert.Equal(nfa.AllStates, root.Belief);
            Assert.Null(root.ActionEventIndex);
            Assert.Equal(0, root.Depth);
            Assert.True(root.Branches[""].IsGoal);
            Assert.True(root.Branches["seen"].IsGoal);
            Assert.True(nfa.VerifyStrategy(root, options));

            options.ObserveInitialState = false;
            Assert.False(nfa.VerifyStrategy(root, options));
            Assert.Equal(SearchStatus.NotFound, nfa.SynthesizeRecoveryStrategy(options).Status);
            options.InitialUncontrollableClosure = false;
            var leaf = Assert.IsType<NfaRecoveryNode>(nfa.SynthesizeRecoveryStrategy(options).Root);
            Assert.True(leaf.IsGoal);
            Assert.Equal(nfa.InitialStates, leaf.Belief);
        }

        /// <summary>Without explicit initials the belief excludes unsafe states, and partial inputs need permission.</summary>
        [Fact]
        public void CarefulSearchRequiresEveryPossibleStateToEnableTheAction()
        {
            var nfa = new IndexedNfa("partial",
                new[] { new NfaStateInfo(0, "a"), new NfaStateInfo(1, "b"), new NfaStateInfo(2, "bad", isUnsafe: true) },
                new[] { new NfaEventInfo(0, "undefined"), new NfaEventInfo(1, "partial") }, new[] { (0, 1, 1) });
            var options = new NfaAdaptiveRecoveryOptions { Careful = false, MaxDepth = 1 };
            var root = Assert.IsType<NfaRecoveryNode>(nfa.SynthesizeRecoveryStrategy(options).Root);

            Assert.Equal(new[] { 0, 1 }, root.Belief.ToList());
            Assert.Equal(1, root.ActionEventIndex);
            Assert.True(nfa.VerifyStrategy(root, options));
            Assert.False(nfa.VerifyStrategy(root));
            Assert.Equal(SearchStatus.NotFound, nfa.SynthesizeRecoveryStrategy().Status);
        }

        /// <summary>An uncontrollable action is selectable by default only in the absence of commands.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ActionAlphabetFallsBackToAllEventsWhenNecessary(bool hasCommand)
        {
            var events = new List<NfaEventInfo> { new NfaEventInfo(0, "merge", false) };
            if (hasCommand) events.Add(new NfaEventInfo(1, "disabled"));
            var nfa = new IndexedNfa("alphabet",
                new[] { new NfaStateInfo(0, "a", isInitial: true), new NfaStateInfo(1, "b") },
                events, new[] { (0, 0, 1), (1, 0, 1) });
            var options = new NfaAdaptiveRecoveryOptions { StartStates = nfa.AllStates, UseUncontrollableReach = false };

            Assert.Equal(!hasCommand, nfa.SynthesizeRecoveryStrategy(options).Found);
            options.ControllableEventsOnly = false;
            var root = Assert.IsType<NfaRecoveryNode>(nfa.SynthesizeRecoveryStrategy(options).Root);
            Assert.Equal("merge", root.ActionEventName);
            Assert.True(nfa.VerifyStrategy(root, options));
            options.ControllableEventsOnly = true;
            Assert.Equal(!hasCommand, nfa.VerifyStrategy(root, options));
        }

        /// <summary>Stopping mid-search never returns a partial policy or an impossibility claim.</summary>
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(5)]
        public void BudgetAppliesAcrossDepthIterations(int budget)
        {
            var result = Disconnected().SynthesizeRecoveryStrategy(new NfaAdaptiveRecoveryOptions { NodeBudget = budget });

            Assert.Equal(SearchStatus.BudgetExceeded, result.Status);
            Assert.Equal(budget, result.ExploredNodes);
            Assert.Null(result.Root);
        }

        /// <summary>Cancellation interrupts synthesis before even a zero-depth search.</summary>
        [Fact]
        public void CancelledSearchThrows()
        {
            var token = new CancellationToken(canceled: true);
            Assert.Throws<OperationCanceledException>(() => Disconnected().SynthesizeRecoveryStrategy(cancellationToken: token));
        }
    }
}
