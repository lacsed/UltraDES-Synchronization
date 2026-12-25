#nullable enable
using UltraDES;
using UltraDES.Synchronization.Nfa;
using Xunit;

namespace UltraDES.Synchronization.Tests.Nfa
{
    /// <summary>Checks indexed NFA operations, conversion, JSON interchange and command contraction.</summary>
    public class NfaCoreAndJsonTests
    {
        private static IndexedNfa Example() => new IndexedNfa("branching",
            new[]
            {
                new NfaStateInfo(0, "q0", isInitial: true),
                new NfaStateInfo(1, "q1", isMarked: true),
                new NfaStateInfo(2, "q2", isSecret: true),
                new NfaStateInfo(3, "q3", isUnsafe: true)
            },
            new[]
            {
                new NfaEventInfo(0, "a"),
                new NfaEventInfo(1, "b", isControllable: false),
                new NfaEventInfo(2, "c", isControllable: false, isObservable: false),
                new NfaEventInfo(3, "d", isObservable: false)
            },
            new[]
            {
                (0, 0, 2), (0, 0, 1), (0, 0, 2), (1, 0, 1), (2, 0, 3),
                (0, 1, 1), (1, 2, 2), (2, 1, 0), (2, 3, 3), (3, 3, 1)
            });

        private static BitSet Set(params int[] indices) => BitSet.FromIndices(4, indices);

        /// <summary>Names, flags and duplicate-free target lists use the declared indices.</summary>
        [Fact]
        public void ConstructionIndexesStatesEventsAndTransitions()
        {
            var nfa = Example();

            Assert.Equal(4, nfa.StateCount);
            Assert.Equal(4, nfa.EventCount);
            Assert.Equal(Set(0), nfa.InitialStates);
            Assert.Equal(Set(1), nfa.MarkedStates);
            Assert.Equal(Set(2), nfa.SecretStates);
            Assert.Equal(Set(3), nfa.UnsafeStates);
            Assert.Equal(Set(0, 1, 2, 3), nfa.AllStates);
            Assert.Equal(new[] { 0, 3 }, nfa.ControllableEvents);
            Assert.Equal(new[] { 1, 2 }, nfa.UncontrollableEvents);
            Assert.Equal(new[] { 0, 1 }, nfa.ObservableEvents);
            Assert.Equal(new[] { 2, 3 }, nfa.UnobservableEvents);
            Assert.True(nfa.TryGetStateIndex("q2", out var state));
            Assert.Equal(2, state);
            Assert.False(nfa.TryGetEventIndex("A", out _));
            Assert.Equal(new[] { 1, 2 }, nfa.GetTargets(0, 0));
            Assert.Empty(nfa.GetTargets(3, 0));
        }

        /// <summary>Subset images ignore missing branches and compose from left to right.</summary>
        [Fact]
        public void ImagesAndDefinednessDistinguishPartialCommands()
        {
            var nfa = Example();
            var partial = Set(0, 2, 3);

            Assert.Equal(Set(1, 2, 3), nfa.Image(partial, 0));
            Assert.Equal(Set(2), nfa.ApplyWord(Set(0), new[] { 0, 2 }));
            Assert.Equal(partial, nfa.ApplyWord(partial, Array.Empty<int>()));
            Assert.True(nfa.IsDefinedOnSome(partial, 0));
            Assert.False(nfa.IsDefinedOnAll(partial, 0));
            Assert.True(nfa.IsDefinedOnAll(Set(0, 1, 2), 0));
            Assert.False(nfa.IsDefinedOnSome(Set(3), 0));
            Assert.True(nfa.IsDefinedOnAll(Set(), 0));
            Assert.False(nfa.IsDefinedOnSome(Set(), 0));
        }

        /// <summary>Strong predecessors must be enabled and have no escaping branch.</summary>
        [Fact]
        public void PreImagesRequireSomeOrAllSuccessors()
        {
            var nfa = Example();

            Assert.Equal(Set(0, 1), nfa.PreImage(Set(1), 0));
            Assert.Equal(Set(1), nfa.StrongPreImage(Set(1), 0));
            Assert.Equal(Set(0, 1), nfa.StrongPreImage(Set(1, 2), 0));
            Assert.Equal(Set(), nfa.StrongPreImage(Set(), 0));
            Assert.Equal(Set(0, 1, 2), nfa.StrongPreImage(nfa.AllStates, 0));
        }

        /// <summary>Each closure follows its own event set, including cycles and zero-length paths.</summary>
        [Fact]
        public void ReachabilityIsReflexiveAndTransitive()
        {
            var nfa = Example();

            Assert.Equal(Set(0, 1, 2), nfa.UncontrollableReach(Set(0)));
            Assert.Equal(Set(1, 2, 3), nfa.UnobservableReach(Set(1)));
            Assert.Equal(Set(0), nfa.UnobservableReach(Set(0)));
            Assert.Equal(Set(), nfa.UncontrollableReach(Set()));
        }

        /// <summary>Images and closures can cross a 64-bit word boundary in either direction.</summary>
        [Fact]
        public void MultiwordSubsetsRetainHighStateIndices()
        {
            var states = Enumerable.Range(0, 66).Select(i => new NfaStateInfo(i, $"q{i}", isInitial: i == 63));
            var nfa = new IndexedNfa("boundary", states, new[] { new NfaEventInfo(0, "n", isControllable: false) },
                new[] { (63, 0, 64), (63, 0, 65), (64, 0, 0) });

            var image = nfa.Image(nfa.InitialStates, 0);

            Assert.Equal(new[] { 64, 65 }, image.ToList());
            Assert.Equal(nfa.InitialStates, nfa.StrongPreImage(image, 0));
            Assert.Equal(new[] { 0, 63, 64, 65 }, nfa.UncontrollableReach(nfa.InitialStates).ToList());
        }

        /// <summary>Input and output arrays cannot mutate an indexed automaton.</summary>
        [Fact]
        public void MetadataAndEventPartitionsAreSnapshots()
        {
            var index = new[] { 2 };
            var extra = new Dictionary<string, double> { ["scale"] = 3 };
            var nfa = new IndexedNfa("grid", new[] { new NfaStateInfo(0, "q", cellIndex: index) },
                new[] { new NfaEventInfo(0, "a") }, Array.Empty<(int, int, int)>(), new NfaAbstractionParams(extra: extra));

            index[0] = 4;
            extra.Clear();
            nfa.States[0].CellIndex![0] = 5;
            nfa.ControllableEvents[0] = 6;

            Assert.Equal(2, nfa.States[0].CellIndex![0]);
            Assert.Equal(3, nfa.AbstractionParams!.Extra!["scale"]);
            Assert.Equal(0, nfa.ControllableEvents[0]);
        }

        /// <summary>Invalid state sets, indices and transitions fail at the public boundary.</summary>
        [Fact]
        public void InvalidIndicesAreRejectedEvenForEmptySubsets()
        {
            var nfa = Example();

            Assert.Throws<ArgumentOutOfRangeException>(() => Set(4));
            Assert.Throws<ArgumentOutOfRangeException>(() => nfa.Image(Set(), 4));
            Assert.Throws<ArgumentException>(() => nfa.Image(BitSet.FromIndices(5, new[] { 1 }), 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new IndexedNfa("invalid", nfa.States, nfa.Events,
                new[] { (0, 0, 4) }));
        }

        /// <summary>DFA conversion retains the source graph and supports an alternative initial set.</summary>
        [Fact]
        public void DfaConversionPreservesFlagsAndAllowsStateAnnotations()
        {
            var a = new State("a", Marking.Unmarked);
            var b = new State("b", Marking.Marked);
            var go = new Event("go", Controllability.Controllable);
            var back = new Event("back", Controllability.Uncontrollable);
            var dfa = new DeterministicFiniteAutomaton(new[] { new Transition(a, go, b), new Transition(b, back, a) }, a, "cycle");

            var nfa = IndexedNfa.FromDeterministicFiniteAutomaton(dfa);
            var annotated = dfa.ToIndexedNfa(new[] { a, b }, new[] { b }, s => s.IsMarked ? "done" : null);

            Assert.Equal(dfa.Name, nfa.Name);
            Assert.Equal(nfa.GetStateIndex("a"), Assert.Single(nfa.InitialStates.ToList()));
            Assert.Equal(nfa.GetStateIndex("b"), Assert.Single(nfa.MarkedStates.ToList()));
            foreach (var ev in dfa.Events)
            {
                var indexed = nfa.Events[nfa.GetEventIndex(ev.ToString())];
                Assert.Equal(ev.IsControllable, indexed.IsControllable);
                Assert.True(indexed.IsObservable);
            }
            foreach (var edge in dfa.Transitions)
            {
                var targets = nfa.GetTargets(nfa.GetStateIndex(edge.Origin.ToString()), nfa.GetEventIndex(edge.Trigger.ToString()));
                Assert.Equal(nfa.GetStateIndex(edge.Destination.ToString()), Assert.Single(targets));
            }
            Assert.False(nfa.HasTransition(nfa.GetStateIndex("a"), nfa.GetEventIndex("back")));
            Assert.Equal(annotated.AllStates, annotated.InitialStates);
            Assert.Equal(annotated.MarkedStates, annotated.SecretStates);
            Assert.Equal("done", annotated.States[annotated.GetStateIndex("b")].Observation);
        }

        private const string Compact = """
            {
              "name":"grid", "states":["0 0","q1","fora"], "events":["u","n"],
              "controllability":{"u":true,"n":false}, "observability":{"n":false},
              "transitions":[["0 0","u","q1"],["q1","n","fora"]],
              "secret_set":["q1"], "marked_states":["0 0"], "unsafe_states":["fora"],
              "observation_map":{"0 0":"y0","q1":"y1"},
              "cell_labels":{"0 0":{"index":[0,0],"center":[-2.0,-2.0]}},
              "params":{"epsilon":0.5,"eta":0.6667,"tau":0.75,"domain":[[-2,2],[-3,4]],"gain":2.5}
            }
            """;

        private const string Rich = """
            {
              "name":"test\n\"grid\"", "states":[
                {"name":"q0","initial":true,"observation":"\u03b1","cell_index":[1,0],"cell_center":[0.25,-1]},
                {"name":"q1","initial":false,"marked":true,"secret":true,"index":[2,0],"center":[1,-1],"label":"A\\B"},
                {"name":"q2","unsafe":true}
              ],
              "events":[{"name":"u","controllable":true,"observable":false},{"name":"n","controllable":false}],
              "transitions":[{"source":"q0","event":"u","target":["q1","q2"]},{"from":"q1","event":"n","to":"q0"}],
              "parameters":{"domain_lower":[-2,-3],"domain_upper":[2,4],"extra":{"my gain":1.25e-10}}
            }
            """;

        /// <summary>Compact documents can attach annotations by name and omit the initial set.</summary>
        [Fact]
        public void CompactJsonCombinesSideMapsAndDefaultsToSafeStates()
        {
            var nfa = NfaJsonSerializer.FromJson(Compact);

            Assert.Equal(new[] { 0, 1 }, nfa.InitialStates.ToList());
            Assert.Equal(0, Assert.Single(nfa.MarkedStates.ToList()));
            Assert.Equal(1, Assert.Single(nfa.SecretStates.ToList()));
            Assert.Equal(2, Assert.Single(nfa.UnsafeStates.ToList()));
            Assert.Equal(1, Assert.Single(nfa.UncontrollableEvents));
            Assert.Equal(1, Assert.Single(nfa.UnobservableEvents));
            Assert.Equal(1, Assert.Single(nfa.GetTargets(0, 0)));
            Assert.Equal("y0", nfa.States[0].Observation);
            Assert.Equal(new[] { 0, 0 }, nfa.States[0].CellIndex);
            Assert.Equal(new[] { -2.0, -2.0 }, nfa.States[0].CellCenter);
            var parameters = nfa.AbstractionParams!;
            Assert.Equal(0.5, parameters.Epsilon);
            Assert.Equal(0.6667, parameters.Eta);
            Assert.Equal(0.75, parameters.Tau);
            Assert.Equal(new[] { -2.0, -3.0 }, parameters.DomainLower);
            Assert.Equal(new[] { 2.0, 4.0 }, parameters.DomainUpper);
            Assert.Equal(2.5, parameters.Extra!["gain"]);
        }

        /// <summary>Rich documents support inline metadata and multiple destinations.</summary>
        [Fact]
        public void RichJsonAcceptsAliasesAndTargetArrays()
        {
            var nfa = NfaJsonSerializer.FromJson(Rich);

            Assert.Equal(0, Assert.Single(nfa.InitialStates.ToList()));
            Assert.Equal(new[] { 1, 2 }, nfa.GetTargets(0, 0));
            Assert.Equal(0, Assert.Single(nfa.GetTargets(1, 1)));
            Assert.False(nfa.Events[0].IsObservable);
            Assert.False(nfa.Events[1].IsControllable);
            Assert.Equal("α", nfa.States[0].Observation);
            Assert.Equal(new[] { 1, 0 }, nfa.States[0].CellIndex);
            Assert.Equal(new[] { 1.0, -1.0 }, nfa.States[1].CellCenter);
            Assert.Equal("A\\B", nfa.States[1].Label);
            Assert.True(nfa.States[1].IsMarked);
            Assert.True(nfa.States[1].IsSecret);
            Assert.True(nfa.States[2].IsUnsafe);
            Assert.Equal(1.25e-10, nfa.AbstractionParams!.Extra!["my gain"]);
        }

        /// <summary>State names alone never imply unsafety.</summary>
        [Fact]
        public void UnsafeStateNamesAreOptIn()
        {
            const string json = """{"states":["unsafe","fora"],"events":[],"transitions":[]}""";

            var plain = NfaJsonSerializer.FromJson(json);
            var flagged = NfaJsonSerializer.FromJson(json, new[] { "fora" });

            Assert.Equal(plain.AllStates, plain.InitialStates);
            Assert.Equal(1, Assert.Single(flagged.UnsafeStates.ToList()));
            Assert.Equal(0, Assert.Single(flagged.InitialStates.ToList()));
        }

        /// <summary>Both input formats preserve the full indexed graph and optional metadata on disk.</summary>
        [Theory]
        [InlineData(Compact)]
        [InlineData(Rich)]
        [InlineData("""{"states":["q"],"events":[],"initial":[],"transitions":[]}""")]
        [InlineData("""{"states":[{"name":"a\"b","observation":"  ","label":"\t\r\n","cell_index":null}],"events":[],"params":{"epsilon":1.2345678901234567,"extra":{"a/b":1}}}""")]
        public void JsonRoundTripPreservesAllFields(string json)
        {
            var original = NfaJsonSerializer.FromJson(json);
            var path = Path.GetTempFileName();
            try
            {
                var output = NfaJsonSerializer.ToJson(original);
                using var document = System.Text.Json.JsonDocument.Parse(output);
                File.WriteAllText(path, output);
                var copy = NfaJsonSerializer.FromJsonFile(path);

                Assert.Equal(original.Name, copy.Name);
                Assert.Equal(original.StateCount, copy.StateCount);
                Assert.Equal(original.EventCount, copy.EventCount);
                Assert.Equal(original.InitialStates, copy.InitialStates);
                Assert.Equal(original.MarkedStates, copy.MarkedStates);
                Assert.Equal(original.SecretStates, copy.SecretStates);
                Assert.Equal(original.UnsafeStates, copy.UnsafeStates);
                foreach (var state in original.States)
                {
                    var other = copy.States[state.Index];
                    Assert.Equal(state.Name, other.Name);
                    Assert.Equal(state.Observation, other.Observation);
                    Assert.Equal(state.Label, other.Label);
                    Assert.Equal(state.CellIndex, other.CellIndex);
                    Assert.Equal(state.CellCenter, other.CellCenter);
                    foreach (var ev in original.Events)
                        Assert.Equal(original.GetTargets(state.Index, ev.Index), copy.GetTargets(state.Index, ev.Index));
                }
                foreach (var ev in original.Events)
                {
                    var other = copy.Events[ev.Index];
                    Assert.Equal(ev.Name, other.Name);
                    Assert.Equal(ev.IsControllable, other.IsControllable);
                    Assert.Equal(ev.IsObservable, other.IsObservable);
                }
                Assert.Equal(original.AbstractionParams?.Epsilon, copy.AbstractionParams?.Epsilon);
                Assert.Equal(original.AbstractionParams?.Eta, copy.AbstractionParams?.Eta);
                Assert.Equal(original.AbstractionParams?.Tau, copy.AbstractionParams?.Tau);
                Assert.Equal(original.AbstractionParams?.DomainLower, copy.AbstractionParams?.DomainLower);
                Assert.Equal(original.AbstractionParams?.DomainUpper, copy.AbstractionParams?.DomainUpper);
                Assert.Equal(original.AbstractionParams?.Extra, copy.AbstractionParams?.Extra);
            }
            finally
            {
                File.Delete(path);
            }
        }

        /// <summary>Broken transition references and malformed triples are not silently discarded.</summary>
        [Theory]
        [InlineData("""["q","a","missing"]""")]
        [InlineData("""["q","missing","q"]""")]
        [InlineData("""["q","a"]""")]
        public void InvalidTransitionsAreRejected(string transition)
        {
            var json = $$"""{"states":["q"],"events":["a"],"transitions":[{{transition}}]}""";

            Assert.Throws<FormatException>(() => NfaJsonSerializer.FromJson(json));
        }

        /// <summary>Contraction removes intermediate states and can forbid a whole unsafe command.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TwoLayerContractionFiltersCommandsPerSource(bool excludeUnsafe)
        {
            var plant = NfaJsonSerializer.FromJson("""
                {
                  "states":["q0","m0","q1","m1","fora"], "events":["n0","u","n1","n2"],
                  "initialStates":"q0", "markedStates":["q1"], "secretStates":["q0"], "forbidden_states":["fora"],
                  "controllability":{"n0":false,"n1":false,"n2":false}, "observability":{"u":false},
                  "transitions":[["q0","u","m0"],["m0","n0","q0"],["m0","n1","q1"],["m0","n2","fora"],
                                 ["q1","u","m1"],["m1","n0","q0"],["m1","n1","q1"]]
                }
                """);

            var nfa = plant.ContractTwoLayer(excludeUnsafe);

            Assert.Equal(new[] { "q0", "q1", "fora" }, nfa.States.Select(s => s.Name));
            Assert.Equal("u", Assert.Single(nfa.Events).Name);
            Assert.False(nfa.Events[0].IsObservable);
            Assert.Equal(0, Assert.Single(nfa.InitialStates.ToList()));
            Assert.Equal(nfa.InitialStates, nfa.SecretStates);
            Assert.Equal(1, Assert.Single(nfa.MarkedStates.ToList()));
            Assert.Equal(2, Assert.Single(nfa.UnsafeStates.ToList()));
            Assert.Equal(excludeUnsafe ? Array.Empty<int>() : new[] { 0, 1, 2 }, nfa.GetTargets(0, 0));
            Assert.Equal(new[] { 0, 1 }, nfa.GetTargets(1, 0));
        }

        /// <summary>Missing cells identify multiple hidden steps, while the unsafe sink remains explicit.</summary>
        [Fact]
        public void GridContractionTraversesUncontrollableCycles()
        {
            var plant = NfaJsonSerializer.FromJson("""
                {
                  "states":["q","m","m2","fora"], "events":["u","n"], "initial":"q", "unsafeStates":["fora"],
                  "cells":{"q":{"index":[1],"center":[0.5]}}, "parameters":{"tau":0.5},
                  "controllability":{"n":false}, "transitions":[["q","u","m"],["m","n","m2"],
                  {"from":"m2","event":"n","to":["q","m","fora"]}]
                }
                """);

            var nfa = plant.ContractTwoLayer();
            var safe = plant.ContractTwoLayer(excludeUnsafeTransitions: true);

            Assert.Equal(new[] { "q", "fora" }, nfa.States.Select(s => s.Name));
            Assert.Equal(new[] { 0, 1 }, nfa.GetTargets(0, 0));
            Assert.False(safe.HasTransition(0, 0));
            Assert.Equal(0.5, nfa.AbstractionParams!.Tau);
            Assert.Equal(new[] { 1 }, nfa.States[0].CellIndex);
        }
    }
}
