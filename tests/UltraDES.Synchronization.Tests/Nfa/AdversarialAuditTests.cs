using UltraDES.Synchronization.Nfa;
using Xunit;
using static UltraDES.Synchronization.Nfa.NfaApproximateOpacity;

namespace UltraDES.Synchronization.Tests;

public sealed class AdversarialAuditTests
{
    private static readonly bool[] Both = [false, true];
    private static int Bit(int q) => 1 << q;
    private static bool Single(int b) => b != 0 && (b & (b - 1)) == 0;
    private static int Mask(IEnumerable<int> states) => states.Aggregate(0, (b, q) => b | Bit(q));

    // Independent integer relation. No library images, partitions, closures or distances.
    private sealed class Plant
    {
        internal readonly int N, M, All, Bad, Initial, Secret;
        internal readonly int[,] Edges;
        internal readonly int[] Output;
        internal readonly IndexedNfa Api;
        internal IEnumerable<int> Members(int b) => Enumerable.Range(0, N).Where(q => (b & Bit(q)) != 0);
        internal BitSet Set(int b) => BitSet.FromIndices(N, Members(b));

        internal Plant(int id)
        {
            var rng = new Random(78123 + id);
            N = 3 + id % 3;
            M = 2 + id / 3 % 2;
            All = Bit(N) - 1;
            Bad = id / 6 % 2 == 0 ? 0 : Bit(N - 1);
            Initial = (rng.Next(All + 1) | 3) & ~Bad;
            Secret = (rng.Next(All + 1) | 1) & ~2;
            Output = Members(All).Select(q => id / 24 % 2 == 0 ? q : rng.Next(2)).ToArray();
            if (id / 24 % 2 != 0) Output[1] = Output[0];
            Edges = new int[N, M];
            var triples = new List<(int, int, int)>();
            foreach (int q in Members(All))
            for (int e = 0; e < M; e++)
            {
                if (id / 12 % 2 != 0 && ((q == 1 && e == 0) || rng.Next(4) == 0)) continue;
                int targets = Bit(rng.Next(N));
                if (rng.Next(2) == 0) targets |= Bit(rng.Next(N));
                Edges[q, e] = targets;
                foreach (int t in Members(targets)) triples.Add((q, e, t));
            }
            Api = new IndexedNfa($"seed={78123 + id}", Members(All).Select(q => new NfaStateInfo(q, $"q{q}",
                (Initial & Bit(q)) != 0, isUnsafe: (Bad & Bit(q)) != 0, isSecret: (Secret & Bit(q)) != 0,
                observation: Output[q].ToString(), cellCenter: [(double)Output[q]])),
                Enumerable.Range(0, M).Select(e => new NfaEventInfo(e, $"e{e}", e < M - 1, e == 0)), triples);
        }

        internal int Move(int b, int e, bool careful)
        {
            int post = 0;
            foreach (int q in Members(b))
            {
                if (careful && Edges[q, e] == 0) return 0;
                post |= Edges[q, e];
            }
            return post;
        }

        internal int Close(int b)
        {
            for (int i = 1; i < N; i++) b |= Move(b, M - 1, false);
            return b;
        }
    }

    private static IEnumerable<int[]> Words(int m, int length)
    {
        if (length == 0) { yield return []; yield break; }
        foreach (var prefix in Words(m, length - 1))
        for (int e = 0; e < m; e++) yield return [.. prefix, e];
    }

    [Fact]
    public void AllSubsetsAndAllShortWords()
    {
        for (int id = 0; id < 192; id++)
        {
            var p = new Plant(id);
            for (int b = 0; b <= p.All; b++)
                Assert.Equal(p.Set(p.Close(b)), p.Api.UncontrollableReach(p.Set(b)));
            foreach (bool ur in Both)
            foreach (bool careful in Both)
            {
                int Close(int x) => ur ? p.Close(x) : x;
                var opt = new NfaDirectingSearchOptions { MaxLength = 3, Careful = careful,
                    UseUncontrollableReach = ur, ControllableEventsOnly = ur, StartStates = p.Set(p.All & ~p.Bad) };
                var first = new Dictionary<DirectingMode, (int[] Word, int Final)>();
                for (int length = 0; length <= 3; length++)
                foreach (var w in Words(p.M - (ur ? 1 : 0), length))
                {
                    int union = 0, common = p.All;
                    bool survives = true;
                    foreach (int s in p.Members(p.All & ~p.Bad))
                    {
                        int x = Close(Bit(s));
                        survives &= (x & p.Bad) == 0;
                        foreach (int e in w)
                        {
                            x = Close(p.Move(x, e, careful));
                            survives &= x != 0 && (x & p.Bad) == 0;
                        }
                        union |= x;
                        common &= x;
                    }
                    foreach (var mode in Enum.GetValues<DirectingMode>())
                    {
                        bool ok = survives && (mode switch { DirectingMode.D1 => Single(union),
                            DirectingMode.D2 => union == common, _ => common != 0 });
                        Assert.True(ok == p.Api.VerifyDirectingWord(mode, w, opt),
                            $"{id}: {mode} [{string.Join(',', w)}] UR={ur} careful={careful}");
                        if (ok) first.TryAdd(mode, (w, union));
                    }
                }
                foreach (var mode in Enum.GetValues<DirectingMode>())
                {
                    var actual = p.Api.ShortestDirectingWord(mode, opt);
                    Assert.Equal(first.TryGetValue(mode, out var goal) ? SearchStatus.Found : SearchStatus.NotFound, actual.Status);
                    Assert.Equal(goal.Word ?? Array.Empty<int>(), actual.Word);
                    Assert.Equal(p.Set(goal.Final), actual.FinalSubset);
                }
            }
        }
    }

    [Fact]
    public void BottomUpWinningSetsAndIndependentReplay()
    {
        for (int id = 0; id < 192; id++)
        foreach (bool ur in Both)
        foreach (bool observe in Both)
        foreach (bool region in Both)
        {
            var p = new Plant(id);
            int target = Bit(1) | Bit(2);
            bool exclude = id % 2 == 0;
            bool careful = id / 48 % 2 == 0;
            int Close(int b) => ur ? p.Close(b) : b;
            int start = Close(p.Initial);
            bool Goal(int b) => region ? (b & ~target) == 0 : Single(b);
            var commands = Enumerable.Range(0, p.M - 1).ToArray();
            int hidden = ur && exclude ? Mask(p.Members(p.All).Where(q => p.Edges[q, p.M - 1] != 0 &&
                commands.All(e => p.Edges[q, e] == 0))) : 0;
            // Fixed-point: hidden states that can remain inside hidden forever (uncontrollable trap/cycle).
            int trapped = hidden;
            if (trapped != 0)
            {
                bool changed = true;
                while (changed)
                {
                    changed = false;
                    foreach (int q in p.Members(trapped))
                    {
                        if ((p.Edges[q, p.M - 1] & trapped) == 0)
                        {
                            trapped &= ~Bit(q);
                            changed = true;
                        }
                    }
                }
            }
            int Post(int b, int e)
            {
                int x = Close(p.Move(b, e, careful));
                return (x & (p.Bad | trapped)) != 0 ? 0 : x & ~hidden;
            }
            Dictionary<string, int> Split(int b) => p.Members(b).GroupBy(q => p.Output[q])
                .ToDictionary(g => g.Key.ToString(), g => Mask(g));
            var roots = observe ? Split(start).Values.ToArray() : new[] { start };
            var beliefs = Enumerable.Range(1, p.All).Where(b => (b & p.Bad) == 0).ToArray();
            var win = beliefs.Where(Goal).ToHashSet();
            int? expected = null;
            for (int depth = 0; depth <= 4; depth++)
            {
                if (roots.All(win.Contains)) { expected = depth; break; }
                win = beliefs.Where(b => win.Contains(b) || commands.Any(e =>
                {
                    int x = Post(b, e);
                    return x != 0 && Split(x).Values.All(win.Contains);
                })).ToHashSet();
            }
            var opt = new NfaAdaptiveRecoveryOptions { MaxDepth = 4, ObserveInitialState = observe,
                UseUncontrollableReach = ur, ExcludeIntermediateStatesFromPost = exclude,
                TargetStates = region ? p.Set(target) : null, Careful = careful };
            var result = p.Api.SynthesizeRecoveryStrategy(opt);
            Assert.True(result.Status == (expected.HasValue ? SearchStatus.Found : SearchStatus.NotFound),
                $"{id}: UR={ur} observe={observe} region={region}");
            if (!expected.HasValue) continue;
            Assert.True(p.Api.VerifyStrategy(result.Root, opt));
            Assert.Equal(expected.Value, Replay(result.Root, start, roots.Length > 1, 4));

            int Replay(NfaRecoveryNode node, int belief, bool free, int left)
            {
                Assert.InRange(left, 0, 4);
                Assert.Equal(p.Set(belief), node.Belief);
                Assert.Equal(0, belief & p.Bad);
                int next = belief, depth = 0;
                if (free || node.IsGoal) Assert.Null(node.ActionEventIndex);
                if (!free && node.IsGoal) Assert.True(Goal(belief));
                else
                {
                    if (!free)
                    {
                        int e = node.ActionEventIndex.Value;
                        Assert.Contains(e, commands);
                        next = Post(belief, e);
                        Assert.NotEqual(0, next);
                    }
                    var parts = Split(next);
                    Assert.Equal(parts.Count, node.Branches.Count);
                    int cost = free ? 0 : 1;
                    depth = cost + parts.Max(kv => Replay(node.Branches[kv.Key], kv.Value, false, left - cost));
                }
                Assert.Equal(depth, node.Depth);
                return depth;
            }
        }
    }

    // Enumerate concrete suffixes backwards, merging only identical possible decoy starts.
    private static int? Disclosure(Plant p, bool current, bool visible, int delta, bool safe)
    {
        int allowed = safe ? p.All & ~p.Bad : p.All;
        int Near(int q) => Mask(p.Members(allowed).Where(r => Math.Abs(p.Output[q] - p.Output[r]) <= delta));
        var todo = new Queue<(int Q, int Decoys, int Length)>();
        var seen = new HashSet<(int, int)>();
        foreach (int q in p.Members(current ? allowed & p.Secret : allowed))
            todo.Enqueue((q, Near(q) & (current ? ~p.Secret : allowed), 0));
        while (todo.TryDequeue(out var entry))
        {
            var (q, decoys, length) = entry;
            if (!seen.Add((q, decoys))) continue;
            if ((Bit(q) & p.Initial & (current ? allowed : p.Secret)) != 0 &&
                (decoys & p.Initial & (current ? allowed : ~p.Secret)) == 0) return length;
            foreach (int from in p.Members(allowed))
            for (int e = 0; e < p.M; e++)
            {
                if ((p.Edges[from, e] & Bit(q)) == 0) continue;
                int pre = 0;
                foreach (int r in p.Members(Near(from)))
                for (int f = 0; f < p.M; f++)
                    if ((!visible || (e == 0) == (f == 0)) && (p.Edges[r, f] & decoys) != 0) pre |= Bit(r);
                todo.Enqueue((from, pre, length + 1));
            }
        }
        return null;
    }

    [Fact]
    public void ReverseRunEnumerationForBothOpacityNotions()
    {
        for (int id = 0; id < 192; id++)
        {
            var p = new Plant(id);
            foreach (bool current in Both)
            foreach (bool visible in Both)
            foreach (bool safe in Both)
            for (int delta = 0; delta <= 1; delta++)
            {
                var opt = new ApproximateOpacityOptions { Delta = delta, ObserveEvents = visible, AvoidUnsafe = safe };
                var actual = current ? CheckDeltaCurrentStateOpacity(p.Api, opt) : CheckDeltaInitialStateOpacity(p.Api, opt);
                int? expected = Disclosure(p, current, visible, delta, safe);
                Assert.True(actual.IsComplete && actual.IsOpaque == !expected.HasValue &&
                    expected == actual.CounterexampleStates?.Count - 1,
                    $"{id}: CSO={current} visible={visible} safe={safe} delta={delta}");
            }
        }
    }

    // Characterization tests pin down differences between contracts; not equivalence claims.
    private static IndexedNfa Model(NfaStateInfo[] states, params (int, int, int)[] edges) =>
        new("audit", states, [new(0, "a"), new(1, "b"), new(2, "u", false, false)], edges);

    [Fact]
    public void EmptyDeadSingletonAndUnreachableStarts()
    {
        var empty = Model([]);
        var one = Model([new(0, "p")]);
        var dead = Model([new(0, "p", true), new(1, "q")]);
        foreach (var mode in Enum.GetValues<DirectingMode>())
        {
            Assert.False(empty.ShortestDirectingWord(mode).Found);
            Assert.True(one.VerifyDirectingWord(mode, []));
            Assert.True(dead.VerifyDirectingWord(mode, []));
            Assert.False(dead.ShortestDirectingWord(mode, new() { StartStates = dead.AllStates }).Found);
        }
        // Classical D2: equal empty images. API: nonempty D2 only.
        Assert.Empty(dead.GetTargets(0, 0));
        Assert.Empty(dead.GetTargets(1, 0));
        Assert.False(dead.VerifyDirectingWord(DirectingMode.D2, [0], new() { StartStates = dead.AllStates }));
        Assert.False(empty.SynthesizeRecoveryStrategy().Found);
    }

    [Fact]
    public void UnsafeRootChangesWhenIdentityClosureIsEnabled()
    {
        var n = Model([new(0, "bad", true, isUnsafe: true)]);
        Assert.False(n.ShortestD1Word().Found); // unsafe initial state is rejected even without UR closure
        Assert.False(n.ShortestD1Word(new() { UseUncontrollableReach = true }).Found);
        Assert.False(n.SynthesizeRecoveryStrategy().Found);
    }

    [Fact]
    public void MiddleDriftCanDisableOrRedirectSecondCommand()
    {
        var states = new NfaStateInfo[] { new(0, "s", true), new(1, "x"), new(2, "y") };
        foreach (bool redirect in Both)
        {
            var edges = new List<(int, int, int)> { (0, 0, 1), (1, 2, 2), (1, 1, 0) };
            if (redirect) edges.Add((2, 1, 2));
            var n = Model(states, edges.ToArray());
            var opt = new NfaDirectingSearchOptions { ControllableEventsOnly = true, Careful = true };
            Assert.True(n.VerifyDirectingWord(DirectingMode.D1, [0, 1], opt));
            opt.UseUncontrollableReach = true;
            Assert.False(n.VerifyDirectingWord(DirectingMode.D1, [0, 1], opt));
            opt.Careful = false;
            Assert.Equal(!redirect, n.VerifyDirectingWord(DirectingMode.D1, [0, 1], opt));
        }
    }

    [Fact]
    public void ContractionLosesGridDeadlockAndInitialDrift()
    {
        var grid = Model([new(0, "s", true, cellIndex: [0]), new(1, "dead")], (0, 0, 0), (0, 0, 1));
        Assert.False(grid.VerifyDirectingWord(DirectingMode.D1, [0]));
        Assert.False(grid.ContractTwoLayer(true).VerifyDirectingWord(DirectingMode.D1, [0])); // fixed: grid deadlock is retained
        var drift = Model([new(0, "s", true), new(1, "bad", isUnsafe: true), new(2, "g")], (0, 2, 1), (0, 0, 2));
        var robust = new NfaDirectingSearchOptions { UseUncontrollableReach = true, Careful = true, ControllableEventsOnly = true };
        Assert.False(drift.VerifyDirectingWord(DirectingMode.D1, [0], robust));
        Assert.True(drift.ContractTwoLayer(true).VerifyDirectingWord(DirectingMode.D1, [0], robust));
    }

    [Fact]
    public void UnsafePairDeletionCanEnableNonCarefulWord()
    {
        var n = Model([new(0, "s", true), new(1, "x"), new(2, "bad", isUnsafe: true)],
            (0, 0, 0), (0, 0, 1), (0, 1, 0), (1, 1, 2));
        Assert.False(n.VerifyDirectingWord(DirectingMode.D1, [0, 1]));
        var c = n.ContractTwoLayer(true);
        Assert.True(c.VerifyDirectingWord(DirectingMode.D1, [0, 1]));
        Assert.False(c.VerifyDirectingWord(DirectingMode.D1, [0, 1], new() { Careful = true }));
    }

    [Fact]
    public void AdaptiveRecoveryRejectsUncontrollableIntermediateTrap()
    {
        NfaStateInfo[] states = [new(0, "s", true), new(1, "goal"), new(2, "trap")];
        var n = Model(states, (0, 0, 1), (0, 0, 2), (2, 2, 2));
        var opt = new NfaAdaptiveRecoveryOptions { TargetStates = BitSet.FromIndices(3, [1]), MaxDepth = 1 };
        Assert.False(n.SynthesizeRecoveryStrategy(opt).Found);
        var dead = Model(states, (0, 0, 1), (0, 0, 2));
        Assert.False(dead.SynthesizeRecoveryStrategy(opt).Found);
        opt.ExcludeIntermediateStatesFromPost = false;
        Assert.False(n.SynthesizeRecoveryStrategy(opt).Found);
    }

    [Fact]
    public void FreeObservationVersusBlindAtZeroDepth()
    {
        var n = Model([new(0, "s", true), new(1, "t", true, observation: "x")]);
        var opt = new NfaAdaptiveRecoveryOptions { MaxDepth = 0 };
        var policy = n.SynthesizeRecoveryStrategy(opt).Root;
        Assert.Equal(0, policy.Depth);
        Assert.True(n.VerifyStrategy(policy, opt));
        opt.ObserveInitialState = false;
        Assert.False(n.VerifyStrategy(policy, opt));
        Assert.False(n.SynthesizeRecoveryStrategy(opt).Found);
    }

    [Fact]
    public void CompletedWordsCanBeVacuousAndPostCanForgetDisclosure()
    {
        var n = Model([new(0, "secret", true, isSecret: true), new(1, "public", true, observation: "")],
            (0, 0, 1), (1, 0, 1), (1, 1, 1));
        var opt = new ApproximateOpacityOptions { Metric = StateMetricKind.DiscreteObservation };
        var vacuous = VerifyDeltaIsoEnforcementByWord(n, [1], opt);
        Assert.Empty(vacuous.ReachedFromSecret.ToList());
        Assert.True(vacuous.IsFullTrajectoryDeltaIso && vacuous.IsPostResetDeltaIso);
        var merge = VerifyDeltaIsoEnforcementByWord(n, [0], opt);
        Assert.True(merge.IsPostResetDeltaIso);
        Assert.False(merge.IsFullTrajectoryDeltaIso);
        Assert.False(n.SynthesizeRecoveryStrategy(new() { MaxDepth = 0 }).Found);
    }

    [Fact]
    public void ExactIntegerRadiusMustIncludeBoundary()
    {
        // 4 + 196 + 529 = 729 = 27^2. No input representation error.
        var n = Model([new(0, "secret", true, isSecret: true, cellCenter: [0, 0, 0]),
            new(1, "public", true, cellCenter: [2, 14, 23])]);
        var opt = new ApproximateOpacityOptions { Delta = 27 };
        var iso = CheckDeltaInitialStateOpacity(n, opt);
        var cso = CheckDeltaCurrentStateOpacity(n, opt);
        Assert.True(iso.IsOpaque && cso.IsOpaque,
            $"distance={ComputeStateDistance(n.States[0], n.States[1]):R}, ISO={iso.Status}, CSO={cso.Status}");
    }

    [Fact]
    public void BelowIntegerRadiusMustNotCertifyOpacity()
    {
        // 4 + 100 + 121 = 225 = 15^2, strictly above the supplied tolerance squared.
        var n = Model([new(0, "secret", true, isSecret: true, cellCenter: [0, 0, 0]),
            new(1, "public", true, cellCenter: [2, 10, 11])], (0, 0, 1), (1, 0, 1));
        var opt = new ApproximateOpacityOptions { Delta = Math.BitDecrement(15d) };
        var iso = CheckDeltaInitialStateOpacity(n, opt);
        var cso = CheckDeltaCurrentStateOpacity(n, opt);
        var reset = VerifyDeltaIsoEnforcementByWord(n, [0], opt);
        Assert.True(iso.Status == SearchStatus.Found && cso.Status == SearchStatus.Found &&
            reset.IsPostResetDeltaIso && reset.Status == SearchStatus.Found,
            $"distance={ComputeStateDistance(n.States[0], n.States[1]):R}, ISO={iso.Status}, CSO={cso.Status}, full={reset.Status}");
    }
}
