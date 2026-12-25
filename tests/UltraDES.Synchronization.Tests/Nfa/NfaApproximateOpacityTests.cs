#nullable enable
using UltraDES.Synchronization.Nfa;
using Xunit;
using static UltraDES.Synchronization.Nfa.NfaApproximateOpacity;

namespace UltraDES.Synchronization.Tests.Nfa
{
    /// <summary>Checks approximate opacity, observer witnesses and reset-word enforcement.</summary>
    public class NfaApproximateOpacityTests
    {
        private static NfaStateInfo State(int index, double x, double y = 0, bool secret = false,
            bool initial = false, bool unsafeState = false) =>
            new NfaStateInfo(index, $"q{index}", isInitial: initial, isSecret: secret, isUnsafe: unsafeState,
                cellCenter: new[] { x, y });

        private static IndexedNfa Golden() => new IndexedNfa("two corridors",
            new[]
            {
                State(0, 0, secret: true, initial: true), State(1, 0, initial: true),
                State(2, 1, 1, secret: true), State(3, 1, 2), State(4, 2, 2)
            },
            new[] { new NfaEventInfo(0, "advance"), new NfaEventInfo(1, "reset") },
            new[]
            {
                (0, 0, 2), (1, 0, 3), (2, 0, 2), (3, 0, 3), (4, 0, 4),
                (0, 1, 4), (1, 1, 4), (2, 1, 4), (3, 1, 4), (4, 1, 4)
            });

        /// <summary>The corridors first differ at the second output and are exactly one unit apart.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void BothObserversRespectTheInclusiveThreshold(bool current)
        {
            var nfa = Golden();
            ApproximateOpacityResult Check(double delta)
            {
                var options = new ApproximateOpacityOptions { Delta = delta };
                return current ? CheckDeltaCurrentStateOpacity(nfa, options) : CheckDeltaInitialStateOpacity(nfa, options);
            }

            var exact = Check(0);
            var close = Check(1);

            Assert.False(exact.IsOpaque);
            Assert.True(exact.IsComplete);
            Assert.Equal(SearchStatus.Found, exact.Status);
            Assert.Equal(new[] { 0, 2 }, exact.CounterexampleStates);
            Assert.True(close.IsOpaque);
            Assert.True(close.IsComplete);
            Assert.Equal(SearchStatus.NotFound, close.Status);
            Assert.Null(close.CounterexampleStates);
            Assert.Equal(1, close.Delta);
        }

        /// <summary>Initial outputs alone can disclose a secret, depending on the metric.</summary>
        [Fact]
        public void GeometricMetricsAndCustomDistanceGiveDifferentNeighborhoods()
        {
            var a = State(0, 0, secret: true, initial: true);
            var b = State(1, 3, 4, initial: true);
            var nfa = new IndexedNfa("points", new[] { a, b }, Array.Empty<NfaEventInfo>(), Array.Empty<(int, int, int)>());
            var options = new ApproximateOpacityOptions { Delta = 4 };

            var euclidean = CheckDeltaInitialStateOpacity(nfa, options);
            options.Metric = StateMetricKind.LInfinity;
            var maximum = CheckDeltaInitialStateOpacity(nfa, options);
            options.CustomDistance = (left, right) => 10 * Math.Abs(left.Index - right.Index);
            var custom = CheckDeltaInitialStateOpacity(nfa, options);

            Assert.Equal(5, ComputeStateDistance(a, b));
            Assert.Equal(4, ComputeStateDistance(a, b, StateMetricKind.LInfinity));
            Assert.Equal(new[] { 0 }, euclidean.CounterexampleStates);
            Assert.True(maximum.IsOpaque);
            Assert.False(custom.IsOpaque);
        }

        /// <summary>Discrete observations work without geometry and never match different labels at finite delta.</summary>
        [Fact]
        public void DiscreteObservationUsesLabelsOnly()
        {
            var a = new NfaStateInfo(0, "a", isInitial: true, isSecret: true, observation: "red");
            var b = new NfaStateInfo(1, "b", isInitial: true, observation: "red");
            var c = new NfaStateInfo(2, "c", observation: "blue");
            var nfa = new IndexedNfa("colors", new[] { a, b, c }, new[] { new NfaEventInfo(0, "go") },
                new[] { (0, 0, 2), (1, 0, 1) });
            var options = new ApproximateOpacityOptions { Metric = StateMetricKind.DiscreteObservation, Delta = 1e6 };

            var result = CheckDeltaInitialStateOpacity(nfa, options);

            Assert.Equal(0, ComputeStateDistance(a, b, options.Metric));
            Assert.Equal(double.PositiveInfinity, ComputeStateDistance(a, c, options.Metric));
            Assert.Equal(new[] { 0, 2 }, result.CounterexampleStates);
        }

        /// <summary>Different events are indistinguishable in output-only mode or if both are hidden.</summary>
        [Theory]
        [InlineData(false, true, true, true)]
        [InlineData(true, true, true, false)]
        [InlineData(true, false, true, false)]
        [InlineData(true, false, false, true)]
        public void VisibilityConstrainsMatchesAtEachStep(bool observe, bool visibleA, bool visibleB, bool expected)
        {
            var nfa = new IndexedNfa("labels", new[] { State(0, 0, secret: true, initial: true), State(1, 0, initial: true) },
                new[] { new NfaEventInfo(0, "a", isObservable: visibleA), new NfaEventInfo(1, "b", isObservable: visibleB) },
                new[] { (0, 0, 0), (1, 1, 1) });
            var options = new ApproximateOpacityOptions { ObserveEvents = observe };

            var iso = CheckDeltaInitialStateOpacity(nfa, options);
            var cso = CheckDeltaCurrentStateOpacity(nfa, options);

            Assert.Equal(expected, iso.IsOpaque);
            Assert.Equal(expected, cso.IsOpaque);
        }

        /// <summary>Two histories can reach the same state but retain different possible alternatives.</summary>
        [Fact]
        public void NondeterministicHistoriesCannotSpliceTogetherDifferentMatches()
        {
            var nfa = new IndexedNfa("fork", new[]
            {
                State(0, 0, secret: true, initial: true), State(1, 0, initial: true),
                State(2, 1), State(3, 2), State(4, 1), State(5, 2),
                State(6, 3), State(7, 3), State(8, 3), State(9, 4)
            }, new[] { new NfaEventInfo(0, "go") }, new[]
            {
                (0, 0, 2), (0, 0, 3), (1, 0, 4), (1, 0, 5),
                (2, 0, 6), (3, 0, 6), (4, 0, 7), (5, 0, 8), (6, 0, 9), (7, 0, 9)
            });

            var result = CheckDeltaInitialStateOpacity(nfa);

            Assert.Equal(new[] { 0, 3, 6, 9 }, result.CounterexampleStates);
        }

        /// <summary>Current-state opacity must also inspect runs that start outside the secret.</summary>
        [Fact]
        public void CurrentStateCheckUsesOverriddenSetsAndAllOrigins()
        {
            var nfa = Golden();
            var options = new ApproximateOpacityOptions
            {
                InitialStates = BitSet.FromIndices(5, new[] { 1 }),
                SecretStates = BitSet.FromIndices(5, new[] { 3 })
            };

            var iso = CheckDeltaInitialStateOpacity(nfa, options);
            var cso = CheckDeltaCurrentStateOpacity(nfa, options);

            Assert.True(iso.IsOpaque);
            Assert.Equal(new[] { 1, 3 }, cso.CounterexampleStates);
        }

        /// <summary>A common singleton erases origin information but does not erase a revealing prefix.</summary>
        [Theory]
        [InlineData(0, false)]
        [InlineData(1, true)]
        public void DirectingWordSeparatesPostResetAndFullTrajectoryOpacity(double delta, bool full)
        {
            var nfa = Golden();
            var word = new[] { 0, 1 };
            var options = new ApproximateOpacityOptions { Delta = delta };

            var result = VerifyDeltaIsoEnforcementByWord(nfa, word, options);

            Assert.Equal(BitSet.FromIndices(5, new[] { 4 }), result.ReachedFromSecret);
            Assert.Equal(result.ReachedFromSecret, result.ReachedFromNonSecret);
            Assert.True(result.IsComplete);
            Assert.True(result.IsPostResetDeltaIso);
            Assert.Equal(full, result.IsFullTrajectoryDeltaIso);
            Assert.Equal(delta, result.Delta);
            if (full) Assert.Null(result.CounterexampleStates);
            else Assert.Equal(new[] { 0, 2, 4 }, result.CounterexampleStates);
        }

        /// <summary>Close reset endpoints do not guarantee close continuations.</summary>
        [Fact]
        public void PostResetObserverChecksArbitraryContinuations()
        {
            var nfa = new IndexedNfa("diverging", new[]
            {
                State(0, 0, secret: true, initial: true), State(1, 0, initial: true),
                State(2, 1), State(3, 1), State(4, 2)
            }, new[] { new NfaEventInfo(0, "go") }, new[] { (0, 0, 2), (1, 0, 3), (2, 0, 4) });

            var result = VerifyDeltaIsoEnforcementByWord(nfa, new[] { 0 });

            Assert.True(result.IsComplete);
            Assert.False(result.IsPostResetDeltaIso);
            Assert.False(result.IsFullTrajectoryDeltaIso);
            Assert.Equal(new[] { 2, 4 }, result.CounterexampleStates);
        }

        /// <summary>The same word is required of alternatives, even for an output-only observer.</summary>
        [Fact]
        public void MatchingRunCannotSubstituteAnotherCommandDuringTheWord()
        {
            var nfa = new IndexedNfa("decoy", new[]
            {
                State(0, 0, secret: true, initial: true), State(1, 0, initial: true),
                State(2, 1), State(3, 2), State(4, 3)
            }, new[] { new NfaEventInfo(0, "go"), new NfaEventInfo(1, "other") },
                new[] { (0, 0, 2), (1, 0, 3), (1, 1, 2), (2, 0, 4), (3, 0, 4) });

            var free = CheckDeltaInitialStateOpacity(nfa);
            var forced = VerifyDeltaIsoEnforcementByWord(nfa, new[] { 0, 0 });

            Assert.True(free.IsOpaque);
            Assert.True(forced.IsPostResetDeltaIso);
            Assert.False(forced.IsFullTrajectoryDeltaIso);
            Assert.Equal(new[] { 0, 2, 4 }, forced.CounterexampleStates);
        }

        /// <summary>The full observer retains only prefix-compatible alternatives when the word ends.</summary>
        [Fact]
        public void ContinuationCannotUseAnAlternativeLostDuringTheWord()
        {
            var nfa = new IndexedNfa("prefix history", new[]
            {
                State(0, 0, secret: true, initial: true), State(1, 0, initial: true), State(2, 1, initial: true),
                State(3, 2), State(4, 2), State(5, 3)
            }, new[] { new NfaEventInfo(0, "go") }, new[] { (0, 0, 3), (1, 0, 4), (2, 0, 3), (3, 0, 5) });

            var result = VerifyDeltaIsoEnforcementByWord(nfa, new[] { 0 });

            Assert.True(result.IsPostResetDeltaIso);
            Assert.False(result.IsFullTrajectoryDeltaIso);
            Assert.Equal(new[] { 0, 3, 5 }, result.CounterexampleStates);
        }

        /// <summary>A revealing dead branch that cannot execute the whole word is not a run of that word.</summary>
        [Fact]
        public void OnlyCompletedExecutionsOfTheWordMatter()
        {
            var nfa = new IndexedNfa("partial", new[]
            {
                State(0, 0, secret: true, initial: true), State(1, 0, initial: true), State(2, 1), State(3, 2)
            }, new[] { new NfaEventInfo(0, "go") }, new[] { (0, 0, 2), (0, 0, 3), (1, 0, 3), (3, 0, 3) });

            var result = VerifyDeltaIsoEnforcementByWord(nfa, new[] { 0, 0 });

            Assert.True(result.IsPostResetDeltaIso);
            Assert.True(result.IsFullTrajectoryDeltaIso);
            Assert.Null(result.CounterexampleStates);
        }

        /// <summary>When no event is prescribed, both checks coincide with ordinary initial-state opacity.</summary>
        [Fact]
        public void EmptyWordPreservesTheInitialPartitionAndUsesOneSearch()
        {
            var nfa = Golden();
            var iso = CheckDeltaInitialStateOpacity(nfa);

            var result = VerifyDeltaIsoEnforcementByWord(nfa, Array.Empty<int>());

            Assert.Equal(BitSet.FromIndices(5, new[] { 0 }), result.ReachedFromSecret);
            Assert.Equal(BitSet.FromIndices(5, new[] { 1 }), result.ReachedFromNonSecret);
            Assert.Equal(iso.IsOpaque, result.IsPostResetDeltaIso);
            Assert.Equal(iso.IsOpaque, result.IsFullTrajectoryDeltaIso);
            Assert.Equal(iso.ExploredNodes, result.ExploredNodes);
            Assert.Equal(iso.CounterexampleStates, result.CounterexampleStates);
        }

        /// <summary>Uncontrollable steps contribute outputs, and closure cannot cross an unsafe state.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void UncontrollableReachRespectsIntermediateOutputsAndSafety(bool avoidUnsafe)
        {
            var nfa = new IndexedNfa("commands", new[]
            {
                State(0, 0, secret: true, initial: true), State(1, 0, initial: true),
                State(2, 1), State(3, 1), State(4, 2), State(5, 3), State(6, 4),
                State(7, 5, unsafeState: true), State(8, 6)
            }, new[] { new NfaEventInfo(0, "command"), new NfaEventInfo(1, "drift", isControllable: false) },
                new[]
                {
                    (0, 0, 2), (1, 0, 3), (2, 1, 4), (3, 1, 5), (4, 0, 6), (5, 0, 6),
                    (6, 1, 7), (7, 1, 8), (8, 1, 6)
                });
            var options = new ApproximateOpacityOptions { UseUncontrollableReachForWord = true, AvoidUnsafe = avoidUnsafe };

            var result = VerifyDeltaIsoEnforcementByWord(nfa, new[] { 0, 0 }, options);

            Assert.Equal(avoidUnsafe ? new[] { 6 } : new[] { 6, 7, 8 }, result.ReachedFromSecret.ToList());
            Assert.Equal(result.ReachedFromSecret, result.ReachedFromNonSecret);
            Assert.True(result.IsPostResetDeltaIso);
            Assert.False(result.IsFullTrajectoryDeltaIso);
            Assert.Equal(new[] { 0, 2, 4, 6 }, result.CounterexampleStates);
        }

        /// <summary>An uncontrollable event may occur before the same event is prescribed by the word.</summary>
        [Fact]
        public void InterveningMoveNeedNotConsumeTheNextLetter()
        {
            var nfa = new IndexedNfa("repeated drift", new[]
            {
                State(0, 0, secret: true, initial: true), State(1, 0, initial: true),
                State(2, 1), State(3, 1), State(4, 2), State(5, 2), State(6, 3)
            }, new[]
            {
                new NfaEventInfo(0, "start"), new NfaEventInfo(1, "drift", isControllable: false),
                new NfaEventInfo(2, "other", isControllable: false)
            }, new[] { (0, 0, 2), (1, 0, 3), (2, 1, 4), (3, 1, 5), (4, 1, 6), (5, 2, 6) });
            var options = new ApproximateOpacityOptions { UseUncontrollableReachForWord = true };

            var result = VerifyDeltaIsoEnforcementByWord(nfa, new[] { 0, 1 }, options);

            Assert.True(result.IsPostResetDeltaIso);
            Assert.Equal(new[] { 0, 2, 4, 6 }, result.CounterexampleStates);
        }

        /// <summary>Unsafe matches cannot hide a secret when the safe subgraph is selected.</summary>
        [Fact]
        public void UnsafeAlternativeIsRemovedFromTheObserver()
        {
            var nfa = new IndexedNfa("safety", new[]
            {
                State(0, 0, secret: true, initial: true), State(1, 0, initial: true),
                State(2, 1), State(3, 1, unsafeState: true)
            }, new[] { new NfaEventInfo(0, "go") }, new[] { (0, 0, 2), (1, 0, 3) });

            var safe = CheckDeltaInitialStateOpacity(nfa);
            var unrestricted = CheckDeltaInitialStateOpacity(nfa, new ApproximateOpacityOptions { AvoidUnsafe = false });

            Assert.Equal(new[] { 0, 2 }, safe.CounterexampleStates);
            Assert.True(unrestricted.IsOpaque);
        }

        /// <summary>Search limits never certify opacity or invent a witness, including across the two reset checks.</summary>
        [Fact]
        public void BudgetCutoffIsInconclusive()
        {
            var nfa = Golden();
            var options = new ApproximateOpacityOptions { NodeBudget = 1, Delta = 1 };

            var iso = CheckDeltaInitialStateOpacity(nfa, options);
            var cso = CheckDeltaCurrentStateOpacity(nfa, options);
            var reset = VerifyDeltaIsoEnforcementByWord(nfa, new[] { 1 }, options);

            foreach (var check in new[] { iso, cso })
            {
                Assert.Equal(SearchStatus.BudgetExceeded, check.Status);
                Assert.False(check.IsComplete);
                Assert.False(check.IsOpaque);
                Assert.Null(check.CounterexampleStates);
                Assert.Equal(1, check.ExploredNodes);
            }
            Assert.Equal(SearchStatus.BudgetExceeded, reset.Status);
            Assert.False(reset.IsComplete);
            Assert.True(reset.IsPostResetDeltaIso);
            Assert.False(reset.IsFullTrajectoryDeltaIso);
            Assert.Equal(1, reset.ExploredNodes);
        }

        /// <summary>All entry points honor cancellation before evaluating any distances.</summary>
        [Fact]
        public void CancellationPreemptsTheObserver()
        {
            var nfa = Golden();
            var token = new CancellationToken(canceled: true);
            var options = new ApproximateOpacityOptions { CustomDistance = (_, _) => throw new InvalidOperationException() };

            Assert.Throws<OperationCanceledException>(() => CheckDeltaInitialStateOpacity(nfa, options, token));
            Assert.Throws<OperationCanceledException>(() => CheckDeltaCurrentStateOpacity(nfa, options, token));
            Assert.Throws<OperationCanceledException>(() => VerifyDeltaIsoEnforcementByWord(nfa, new[] { 0 }, options, token));
        }

        /// <summary>Invalid geometry cannot silently change a distance comparison.</summary>
        [Fact]
        public void InvalidMetricsAndTolerancesAreRejected()
        {
            var nfa = Golden();
            var missing = new NfaStateInfo(0, "unknown");
            var options = new ApproximateOpacityOptions { CustomDistance = (_, _) => double.NaN };

            Assert.Throws<ArgumentException>(() => ComputeStateDistance(missing, nfa.States[0]));
            Assert.Throws<ArgumentException>(() => CheckDeltaCurrentStateOpacity(nfa, options));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                CheckDeltaInitialStateOpacity(nfa, new ApproximateOpacityOptions { Delta = -1 }));
        }
    }
}
