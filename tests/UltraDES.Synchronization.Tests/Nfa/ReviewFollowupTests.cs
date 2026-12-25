using UltraDES.Synchronization;
using UltraDES.Synchronization.Nfa;
using Xunit;

namespace UltraDES.Synchronization.Tests;

public sealed class ReviewFollowupTests
{
    [Fact]
    public void ControllableEventsOnlyDoesNotFallBackToUncontrollableEvents()
    {
        var states = new[]
        {
            new NfaStateInfo(0, "a", isInitial: true, observation: "x"),
            new NfaStateInfo(1, "b", isInitial: true, observation: "y"),
        };
        var events = new[] { new NfaEventInfo(0, "u", isControllable: false) };
        var nfa = new IndexedNfa("all-uncontrollable", states, events, new[] { (0, 0, 1), (1, 0, 1) });
        var opt = new NfaAdaptiveRecoveryOptions
        {
            ControllableEventsOnly = true,
            UseUncontrollableReach = false,
            ObserveInitialState = false,
            Careful = true,
            AvoidUnsafe = true,
            MaxDepth = 3,
        };
        var result = nfa.SynthesizeRecoveryStrategy(opt);
        Assert.False(result.Found);
        Assert.Equal(SearchStatus.NotFound, result.Status);
    }

    [Fact]
    public void ControllableEventsOnlyStillUsesControllableCommands()
    {
        var states = new[]
        {
            new NfaStateInfo(0, "a", isInitial: true),
            new NfaStateInfo(1, "b", isInitial: true),
        };
        var events = new[]
        {
            new NfaEventInfo(0, "c", isControllable: true),
            new NfaEventInfo(1, "u", isControllable: false),
        };
        var nfa = new IndexedNfa("mixed", states, events, new[] { (0, 0, 0), (1, 0, 0), (0, 1, 1), (1, 1, 1) });
        var opt = new NfaAdaptiveRecoveryOptions
        {
            ControllableEventsOnly = true,
            UseUncontrollableReach = false,
            ObserveInitialState = false,
            MaxDepth = 3,
        };
        var result = nfa.SynthesizeRecoveryStrategy(opt);
        Assert.True(result.Found);
        Assert.Equal("c", result.Root!.ActionEventName);
    }

    [Theory]
    [InlineData(DirectingMode.D1)]
    [InlineData(DirectingMode.D2)]
    [InlineData(DirectingMode.D3)]
    public void UnsafeInitialStatesAreRejectedWithoutUncontrollableClosure(DirectingMode mode)
    {
        var singleton = new IndexedNfa("unsafe-singleton",
            new[] { new NfaStateInfo(0, "bad", isInitial: true, isUnsafe: true), new NfaStateInfo(1, "ok") },
            new[] { new NfaEventInfo(0, "a", isControllable: true) },
            new[] { (0, 0, 0), (1, 0, 1) });
        var opt = new NfaDirectingSearchOptions
        {
            AvoidUnsafe = true,
            Careful = true,
            UseUncontrollableReach = false,
            StartStates = BitSet.FromIndices(2, new[] { 0 }),
        };
        Assert.Equal(SearchStatus.NotFound, singleton.ShortestDirectingWord(mode, opt).Status);
        Assert.False(singleton.VerifyDirectingWord(mode, Array.Empty<int>(), opt));

        var later = new IndexedNfa("unsafe-then-safe",
            new[]
            {
                new NfaStateInfo(0, "bad", isInitial: true, isUnsafe: true),
                new NfaStateInfo(1, "bad2", isInitial: true, isUnsafe: true),
                new NfaStateInfo(2, "ok"),
            },
            new[] { new NfaEventInfo(0, "a", isControllable: true) },
            new[] { (0, 0, 2), (1, 0, 2), (2, 0, 2) });
        var laterOpt = new NfaDirectingSearchOptions { AvoidUnsafe = true, Careful = true, UseUncontrollableReach = false };
        Assert.Equal(SearchStatus.NotFound, later.ShortestDirectingWord(mode, laterOpt).Status);
        Assert.False(later.VerifyDirectingWord(mode, new[] { 0 }, laterOpt));
    }

    [Fact]
    public void UnsafeInitialStatesRemainAllowedWhenUnsafeAvoidanceIsDisabled()
    {
        var nfa = new IndexedNfa("unsafe-allowed",
            new[] { new NfaStateInfo(0, "bad", isInitial: true, isUnsafe: true) },
            new[] { new NfaEventInfo(0, "a", isControllable: true) },
            new[] { (0, 0, 0) });
        var opt = new NfaDirectingSearchOptions { AvoidUnsafe = false, Careful = false, UseUncontrollableReach = false };
        Assert.True(nfa.ShortestD1Word(opt).Found);
    }

    [Fact]
    public void MissingObservationCoordinatesFailLoudly()
    {
        var nfa = Sample();
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ObservationCoordinateMap.LoadAndValidate("{\"states\":[]}", nfa));
        Assert.Contains("observation_coordinates", ex.Message);
    }

    [Fact]
    public void UnknownObservationLabelFailsLoudly()
    {
        var nfa = new IndexedNfa("bad-label",
            new[] { new NfaStateInfo(0, "q0", isInitial: true, observation: "Z_9_9") },
            new[] { new NfaEventInfo(0, "H", isControllable: true) },
            new[] { (0, 0, 0) });
        var json = "{\"observation_coordinates\":{\"Z_0_0\":[0.25,0.25]}}";
        var ex = Assert.Throws<InvalidOperationException>(() => ObservationCoordinateMap.LoadAndValidate(json, nfa));
        Assert.Contains("Z_9_9", ex.Message);
    }

    [Fact]
    public void ValidObservationCoordinatesLoad()
    {
        var nfa = Sample();
        var json = "{\"observation_coordinates\":{\"Z_0_0\":[0.25,0.25],\"Z_0_1\":[0.25,0.75]}}";
        var coords = ObservationCoordinateMap.LoadAndValidate(json, nfa);
        Assert.Equal(0.5, ObservationCoordinateMap.Distance(coords, nfa.States[0], nfa.States[1]));
    }

    private static IndexedNfa Sample() => new("obs",
        new[]
        {
            new NfaStateInfo(0, "q0", isInitial: true, observation: "Z_0_0"),
            new NfaStateInfo(1, "q1", isInitial: true, observation: "Z_0_1"),
        },
        new[] { new NfaEventInfo(0, "H", isControllable: true) },
        new[] { (0, 0, 0), (1, 0, 1) });
}
