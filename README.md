# UltraDES.Synchronization

[![NuGet](https://img.shields.io/nuget/v/UltraDES.Synchronization.svg)](https://www.nuget.org/packages/UltraDES.Synchronization)
[![CI](https://github.com/lacsed/UltraDES-Synchronization/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/lacsed/UltraDES-Synchronization/actions/workflows/ci.yml)

UltraDES.Synchronization is a C# library for finding reset words, designing observation experiments, checking state-based opacity, and synthesizing supervisors. It works directly with [UltraDES](https://github.com/lacsed/UltraDES) automata and events, without modifying UltraDES.

A missing transition is undefined. A *careful* word is applied to a set only when it is defined at every state of that set. UltraDES has no observability flag on events; the observation mask is a set of events supplied by the caller.

License: [GPL-3.0-only](https://github.com/lacsed/UltraDES-Synchronization/blob/main/LICENSE).

## Installation

From your project directory, install the [NuGet package](https://www.nuget.org/packages/UltraDES.Synchronization):

```bash
dotnet add package UltraDES.Synchronization
```

The library targets `netstandard2.1`. Version 0.2.0 brings in UltraDES 3.1.2 as a NuGet dependency. Import both namespaces to use the extension methods:

```csharp
using UltraDES;
using UltraDES.Synchronization;
```

### Build from source

With the .NET 8 SDK installed, run these commands from the [repository](https://github.com/lacsed/UltraDES-Synchronization) root:

```bash
dotnet build UltraDES.Synchronization.sln -c Release
dotnet test UltraDES.Synchronization.sln -c Release --no-build
dotnet run --project benchmarks/UltraDES.Synchronization.Bench -c Release --no-build
```

To use your local checkout instead of the NuGet package, add a project reference from your application directory:

```bash
dotnet add reference path/to/src/UltraDES.Synchronization/UltraDES.Synchronization.csproj
```

The directory `reference/tac/` holds the Python code that accompanied the TAC manuscript (it is not compiled). The golden tests compare words, node counts, and safety flags with `reference/tac/results/`.

## Sources

The initial-state and recovery examples draw on the TAC manuscript (*Hiding the Initial State*, with `resetopacity.py`), the paper *Enforcing Initial-State Opacity in Multi-Agent Systems Using Synchronizing Automata*, and the TASE 2022 article (arXiv:2008.13062), whose conference version is the IFAC 2020 paper *Synchronism recovery of discrete event systems*. The sections below cite the other algorithms and give bounds for the implementations here.

### Initial-state opacity

`SynthesizeOpacityReset` is Algorithm 1 of the TAC manuscript. The letters in `forcible` are tried in the order given; that order selects which shortest word is returned when several exist.

| Goal | Method | What it asks for |
| --- | --- | --- |
| Γ_INC | `OpacityGoal.Inclusion` | certificate δ(QS, w) ⊆ δ(QNS, w) |
| Γ_SYN | `OpacityGoal.Synchronization` | \|δ(QS, w) ∪ δ(QNS, w)\| = 1, searched over pairs (the node count matches the Python oracle) |
| Γ_PUB | `OpacityGoal.Public` | the plant is ISO for the current images and for the mask `observable` |

```csharp
var table = ManufacturingCell.IndexingTable(includeGrip: false);
var secret = new[] { table.States.Single(s => s.ToString() == "2") };
var others = table.States.Where(s => s.ToString() != "2");
var move = table.Events.Where(e => e.ToString() is "rot1" or "push1");
var word = table.SynthesizeOpacityReset(secret, others, move, OpacityGoal.Inclusion);
// rot1, rot1, rot1, push1 — 47 nodes on the 240-state cell, 4 on the table
```

Also from the manuscript:

- `SatisfiesContainment` — the certificate, in O(|w| |Q0|).
- `IsAdmissible` — the word is defined on all of Q0.
- `IsInitialStateOpaque` — strong ISO: P_o(L(G, QS)) ⊆ P_o(L(G, QNS)).
- `ForcedPrefix` — the loop G_w. `IsPubliclySafe` and `IsPrivatelySafe` use that loop.
- `ShortestAnonymousWord` — shortest k-anonymous word (the margin of the estimate). k = 1 is the certificate.
- `ModularResetWord` — concatenates a careful reset of each component on that component's private letters. On the cell, `ManufacturingCell.ModularReset` returns the word of length 20 (the table's Černý word, `left³`, `abort`).
- `MergeWithCerny` — attaches C_n to the plant. `AutomatonFamilies.CernyWord` has length (n − 1)² and takes every state to the nominal state. The old transitions are unchanged.
- `PrefixOutputInsertion` — a prefix on the output channel only (the comparison with Ji, Yin, and Lafortune). It is not publicly safe when the plant is already not ISO.
- `SupervisedPrefix` — runs w on the plant and then S ‖ G from the supervisor's initial state (the corollary on supervised operation).
- `MinimumInitialEstimate` — the case-study estimator (the minimum estimate size and how many nodes the estimator has).
- `ManufacturingCell.Create()` — the cell of Section VII: 240 states, 1605 transitions, |Q0| = 40, |QS| = 8. `abort` is the only unobservable event. The forcible commands, and also `grip`, `drop`, and `take`, are marked controllable; `scan`, `finish`, `fail`, and `repair` are marked uncontrollable. That partition is not in the Python code; it is how `Controllability` is filled in.

The exact search for an arbitrary reset, which stores fewer nodes than Γ_SYN, is `ShortestResetWord` (subsets, not pairs).

### Current-state, k-step and infinite-step opacity (v0.2.0)

These checks start at the plant's initial state and consider all generated runs, regardless of marking. An observation is split into a prefix and a suffix. Opacity requires a non-secret alternative at the split with the same two observations. The delay counts **observable events** in the suffix, not plant transitions.

| Decision / report | Splits checked | Time | Space |
| --- | --- | --- | --- |
| `IsCurrentStateOpaque` / `CheckCurrentStateOpacity` | empty suffix (k = 0) | O(F(1+a)(n+h)) | O(Fn) |
| `IsKStepOpaque` / `CheckKStepOpacity` | delay at most `k`, with `k` ≥ 0 | O((F+B)(1+a)(n+h) + FBn) | O((F+B)n) |
| `IsInfiniteStepOpaque` / `CheckInfiniteStepOpacity` | any finite delay | O((F+B)(1+a)(n+h) + FBn) | O((F+B)n) |

Saboori and Hadjicostis (2011, 2012); Yin and Lafortune, *A New Approach for the Verification of Infinite-Step and K-Step Opacity Using Two-Way Observers* (2017). F and B count reachable nonempty forward and reverse estimates (each ≤ 2ⁿ; B only through depth `k` for k-step). For n states, m events, a observable events and h hidden transitions, add O(n(1+m)) time and space for indexing.

The `Check` methods return a `StateOpacityReport`. Check `IsOpaque` first: even the empty observation can reveal a secret. On failure, `Witness` is `Prefix` followed by `Suffix`, and `Estimate` contains the states compatible with both at the split. Current-state checks give a shortest witness; delayed checks minimize the delay.

`SynthesizeCurrentStateOpacitySupervisor` applies Ramadge and Wonham's safety control (1987) to the observer. The supervisor and intruder share the mask, which must include every controllable event. The supervisor is maximally permissive for generated behavior; it does not enforce marked-language nonblocking. If the initial estimate loses, `OpacitySupervisorResult.Succeeded` and `InitialStateSafe` are false and `Supervisor` is null.

Observer construction and uncontrollable predecessor pruning take O(F(1+a)(n+h)) time and O(F(n+a)) space. Emitting hidden self-loops adds O(Fm) time and space. For T emitted transitions, allow O(T(F+m)) time and O(F+m+T) sparse space for DFA construction.

### Robust reset under uncontrollable events (v0.2.0)

`ShortestRobustResetWord` extends the atomicity discussion in Alves's TAC manuscript. From all plant states, it searches for a shortest fixed command sequence that tolerates **any finite** uncontrollable sequence before, between and after commands. It does not guarantee progress under infinite preemption.

By default, commands are the events UltraDES marks controllable. Pass `controllableEvents` to specify their search order and treat every other plant event as uncontrollable. Each command must be enabled throughout the current estimate. BFS closes its image under uncontrollable events, so the final estimate must be a stable singleton or, if `targetStates` is given, a subset of that region.

`WordSearchResult.Found` can be true for the empty word. On failure, `Exhausted` distinguishes impossibility from an inconclusive budget stop (`nodeBudget` defaults to 200,000 subsets). For n states, m events, c commands, h uncontrollable transitions and R ≤ 2ⁿ stored subsets, time is O(n(1+m) + R(1+c)(n+h)) and space is O(n(1+m+R)).

### Recovery and synchronization to the initial state

Alves and Pena, IEEE TASE 19(1):486–496, 2022 (doi:10.1109/TASE.2020.3041207):

```csharp
var recovery = new Event("r", Controllability.Uncontrollable);
var resetting = plant.WithRecoveryEvent(recovery);          // IV-D1: every state goes to the initial state
resetting.ShortestResetToInitialState();                    // Definition 4
resetting.IsRecoveryPermutationReset(new[] { recovery }, new[] { recovery }); // Definition 5
resetting.IsNonblockingIgnoringEvents(new[] { recovery });  // Definition 6
```

Definition 7 (controllability with Σ_u ∪ Σ_r) is UltraDES's `IsControllable`, provided the recovery event is uncontrollable. `SynchronousProduct.Compose` materializes the whole synchronous product, including pairs unreachable from the nominal state: that is the product in which a fault may have desynchronized the plant and the supervisor.

## Classical algorithms

| Method | What it does | Complexity |
| --- | --- | --- |
| `IsSynchronizing` | a careful reset word exists. If the automaton is complete on the requested letters, the pair automaton is used | O(\|Σ\| n²) in the complete case; the power set when it is partial |
| `IsPairSynchronizable` | every pair has a word that merges it. Necessary in every case; sufficient when the letters are total | O(\|Σ\| n²) |
| `ShortestResetWord` / `ResetThreshold` | shortest careful word, by BFS on the power set, with a node budget | O(\|Σ\| 2ⁿ), cut off by `ResetQuery.NodeBudget` |
| `Image`, `Rank` | the image and \|δ(Q, w)\|. A reset has rank 1 | O(\|w\| n) |
| `EppsteinResetWord` | merges a closest pair (Eppstein, SIAM J. Comput. 1990). On a complete synchronizing automaton the length is at most (n³ − n) / 6 | O(n³ + \|Σ\| n²) |
| `GreedyResetWord` | the letter that shrinks the image the most; if none shrinks it, one Eppstein step. This is not Eppstein's own "greedy", which is `EppsteinResetWord` | |
| `CycleResetWord` | Trahtman's cycle modification of Eppstein (arXiv:0709.1197): the chosen pair word w is replaced by the power w^k at which the image size stops decreasing | O(n³ + \|Σ\| n²) plus the powers |
| `NatarajanResetWord` | Algorithm 2 of Natarajan, FOCS 1986. The paper picks any mergeable pair; this method takes the least-index pair and a shortest careful merge word | O(\|Σ\| n² + n⁴) on complete automata |
| `SynchroPResetWord` | Roman's SynchroP. Default cost: φ of the image (AMC 2009 / Sarac et al. 2021). `SynchroCost.PairwiseDelta` is the 2007 sum of distance changes | O(\|Σ\| n² + n⁴) setup; O(n³) candidates at O(nL + n²) each by default, O(n²L) for pairwise delta (L = longest pair word) |
| `SynchroPLResetWord` | the same search with the length of the merging word added to the cost. L in the name is the length term, not a lookahead | same as `SynchroPResetWord` |
| `IsMonotonic`, `ShortestMonotonicResetWord` | Eppstein's interval automaton. A shortest reset when every letter preserves a cyclic order | O(\|Σ\| n²); length at most n² − 2n + 1 |
| `ResetQuery.From` | synchronization of a subset | |
| `ResetQuery.Into` with `Singleton` | reset to a named state, or merely entry into the subset when `Singleton` is false | |
| `ResetQuery.Enabled` | an event disabled by the supervisor counts as an undefined transition | |
| `AutomatonFamilies.Cerny` | C_n, threshold (n − 1)² (Černý, 1964) | |
| `AutomatonFamilies.Wielandt` | W_n, threshold n² − 3n + 3 | |
| `RandomAutomata.Complete` / `Partial` | seeded generators, for tests and benchmarks | |
| `ObservationExperiments` | a homing word or a Moore/Mealy distinguishing word. An event mask does not serve that purpose: a fixed word has the same projection from every state. Marking can be used as a Moore output | up to nⁿ partitions; default budget 100,000 |

```csharp
var cerny = AutomatonFamilies.Cerny(4);
cerny.IsSynchronizing();             // true
var length = cerny.ShortestResetWord().Count; // 9
cerny.Rank(AutomatonFamilies.CernyWord(4,
    cerny.Events.Single(e => e.ToString() == "a"),
    cerny.Events.Single(e => e.ToString() == "b"))); // 1
```

On a partial automaton, `IsPairSynchronizable` can be true while `IsSynchronizing` is false: the words that merge the pairs do not concatenate into a word defined at every state. The pair lemma is in the TAC manuscript and holds for complete automata.

On Roman's 5-state automaton (letters a, b; rows of δ are 0,0,3,2,4 and 3,0,1,4,2), the default cost gives SynchroPL `abbabbbababba` (length 13) and SynchroP `ababbabbbababba` (length 15). The 2007 cost gives SynchroPL `abbababbababba` (length 14) and SynchroP the same 15-letter word. The Černý and Wielandt automata are monotonic, so `ShortestMonotonicResetWord` meets the known thresholds.

### Exact and heuristic reset searches (v0.2.0)

For n states and k letters, the bounds below include the cost of processing sets of states. Only the bidirectional search guarantees a shortest word. As with `ShortestResetWord`, a successful word can be empty.

| Method | Search and source | Time | Space |
| --- | --- | --- | --- |
| `ShortestResetWordBidirectional` | Forward images meet backward preimages by inclusion. Keep minimal forward sets and maximal backward sets. Kisielewicz, Kowalski and Szykuła, *Computing the shortest reset words of synchronizing automata* (2013/2015) | O(knM²) for M ≤ 2·2ⁿ stored nodes across both directions | O(knM) |
| `BeamSearchResetWord` | Keep the w smallest images at each depth (`beamWidth` = 64 by default). Forward adaptation of Roman and Szykuła, *Forward and backward synchronizing algorithms* (2015) | O(dkwn log(1+kw)) for d levels | O((d+k)wn) |
| `FastSynchroResetWord` | Minimize the sum of pair distances after one letter; at a local minimum, merge a closest pair. Variant of Kudłacik, Roman and Wagner, *Effective synchronizing algorithms* (2012) | O(kn²(1+t) + nL) for t rounds and L output letters | O(kn² + L) |
| `NatarajanAlgorithm2PrimeResetWord` | Algorithm 2′, Natarajan, *An algorithmic approach to the automated design of parts orienters* (FOCS 1986, Fig. 10, Lemma 2, doi:10.1109/SFCS.1986.5) | O(kn⁴) global phase, O(kn³) triple BFS | O(kn² + n³) |

Forward BFS, bidirectional BFS and beam search support partial automata, `From`, `Alphabet`, `Enabled` and `Into`. Bidirectional ties may differ from forward BFS. Beam search accepts an inclusive `maxDepth` (default: unlimited); a null result does not prove impossibility.

FastSynchro and Algorithm 2′ require `Singleton = true` and `Into = null`. FastSynchro succeeds on complete synchronizing automata but can fail on partial ones. Algorithm 2′ needs total, enabled letters. Even for a proper subset `From`, it first tries `NatarajanResetWord` on **all** states. If that fails, the subset search uses triples and requires monotonicity in `cyclicOrder` (default: indexed order, initial state first).

### Aperiodic and Eulerian automata (v0.2.0)

These constructions return a `ResetSearchResult`, not necessarily a shortest word. Check `Found` or `Status` (`Found` or `NotFound`) before using `Word` and `Length`: a one-state automaton needs no letters.

| Method | Hypothesis or test | Time | Space |
| --- | --- | --- | --- |
| `IsAperiodic` | On a complete DFA, enumerate the transition monoid and reject any transformation with a nontrivial cycle. Schützenberger (1965); Cho and Huynh, *Finite-automaton aperiodicity is PSPACE-complete* (1991) | expected O((k+1)nm) for m distinct transformations | O(n(m+k)) |
| `AperiodicResetWord` | Assumes a complete aperiodic DFA. Route into the unique sink component, then contract stable orders. Length ≤ n(n−1)/2. Trahtman, *The Černý conjecture for aperiodic automata* (2007) | O((k+1)n³) | O((k+1)n²) |
| `IsEulerian` | Test completeness, strong connectivity and equal in- and out-degree at every state | O(n(k+1)) | O(n(k+1)) |
| `EulerianResetWord` | Requires an Eulerian DFA. Grow preimages from a one-letter collision. Length ≤ n² − 3n + 3. Kari, *Synchronizing finite automata on Eulerian digraphs* (2003) | O(kn⁴) integer arithmetic operations | O(n² + kn) stored numbers |

`AperiodicResetWord` does not run `IsAperiodic`. To check the hypothesis separately, set `maxMonoidSize` to limit enumeration (default: 4,096, including the identity). Exceeding it throws `SynchronizationBudgetException`, not a negative decision.

### Cancellation, budgets and parallelism (v0.2.0)

```csharp
using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(2));
var query = new ResetQuery { CancellationToken = timeout.Token, NodeBudget = 5_000 };
var word = AutomatonFamilies.Cerny(20).ShortestResetWordBidirectional(query); // length 361
```

- Set `ResetQuery.CancellationToken` for query-based searches, including forward BFS and the pair heuristics. Bidirectional BFS, beam search, FastSynchro and Algorithm 2′ also accept `cancellationToken` directly; either token cancels the search. Cancellation throws `OperationCanceledException`.
- Pass `cancellationToken` directly to `ResetThreshold`, `ShortestResetToInitialState`, `IsAperiodic`, the aperiodic and Eulerian constructions, preset and adaptive experiments, `ShortestRobustResetWord`, the state-opacity checks and supervisor synthesis. The initial-state searches, including `SynthesizeOpacityReset` and `ShortestAnonymousWord`, also accept it.
- `ResetQuery.NodeBudget` is unlimited by default. `ShortestResetWord`, `ShortestResetWordBidirectional` (both parent maps) and `BeamSearchResetWord` (retained sets) throw `SynchronizationBudgetException` on a budget stop. `TryShortestResetWord` reports `Exhausted = false` instead.
- `ResetQuery.ParallelExpansion` defaults to true. Forward BFS, bidirectional BFS and beam search can expand levels of at least 64 sets in parallel, then process results in serial discovery order. Setting it to false or supplying `Enabled` makes expansion sequential. SynchroP and SynchroPL reconstruct pair words in parallel independently of this switch, preserving alphabet tie breaks.

## Adaptive observation experiments (v0.2.0)

Unlike a preset word, an adaptive tree chooses the next input from the observed output history. `AdaptiveExperiments` provides two extension methods: `AdaptiveHomingTree` identifies the **final** state and `AdaptiveDistinguishingTree` identifies the **initial** state. Both accept a Moore map `state => output` (the initial observation is free) or a Mealy map `(state, input) => output` (using the source state). Outputs are strings; null means the empty string.

Each input must be defined on every remaining state, and every output branch must succeed. Distinguishing also forbids merging starts with identical observations. The tree need not have minimum height. See Moore, *Gedanken-experiments on sequential machines* (1956), and Lee and Yannakakis, *Testing finite-state machines: State identification and verification* (1994).

```csharp
var machine = AutomatonFamilies.Cerny(4);
string Output(AbstractState state) => state.Equals(machine.InitialState) ? "home" : "away";
var tree = machine.AdaptiveHomingTree(Output);
if (tree.Found && tree.Verify(machine, Output))
{
    var leaf = tree.Root.Evaluate(machine, machine.InitialState, Output);
    Console.WriteLine(leaf.IdentifiedState);
}
```

`AdaptiveExperimentResult.Status` distinguishes `Found`, `NotFound` and `BudgetExceeded`. `VisitedNodes` counts stored state sets (`nodeBudget` defaults to 100,000); `NodeCount` counts tree nodes, including leaves, and `Height` counts worst-case inputs. For B ≤ 2ⁿ stored sets and constant-time outputs, expected time and space are O(B(k+1)n²). At height h, `AdaptiveExperimentNode.Evaluate` takes expected O(n(k+1) + h) time including indexing; `Verify` checks all starts in expected O(n(k+h+1)) time.

## Nondeterministic automata (`UltraDES.Synchronization.Nfa`)

`IndexedNfa` stores states and events by integer index and represents state sets with `BitSet`. Use `NfaJsonSerializer.FromJson` or `FromJsonFile` to import a model, `ToJson` to export it, or `dfa.ToIndexedNfa()` to convert an UltraDES DFA. For two-layer models, `ContractTwoLayer()` combines each controllable command and its uncontrollable continuations into one nondeterministic step.

### Directing words

`NfaDirectingWords` finds shortest words by breadth-first search. For a word *w* and start set S₀, compare the sets of possible final states δ(q, w) for all q in S₀:

| Method | Required final images |
| --- | --- |
| `ShortestD1Word()` | Every image is the same singleton {c}. |
| `ShortestD2Word()` | Every image is the same nonempty set. |
| `ShortestD3Word()` | All images share at least one state c. |

On complete NFAs, **D1 ⇒ D2 ⇒ D3**, and neither implication reverses in general. For D1 only, `TargetStates` replaces the singleton goal: each image must be a nonempty subset of the target, but the images may differ. `VerifyDirectingWord` checks a supplied word without searching.

Set `Careful = true` to require each event to be enabled at every active state. `UseUncontrollableReach` takes the uncontrollable-reach (UR) closure initially and after each event. With *n* = |Q|, careful D1 or D1 with total transitions on the active states explores only unions of images, with `O(|Σ| · 2^n)` subset transitions. D2, D3 and non-careful D1 on partial NFAs may need one image per start, giving `O(|Σ| · (2^n)^|S₀|)` transitions in the worst case.

References: Imreh & Steinby, *Directable nondeterministic automata*, Acta Cybernetica 14(1):105–115 (1999); Ito & Shikishima-Tsuji (2008); Martyugin (2010).

### Adaptive recovery and approximate opacity

`NfaAdaptiveRecovery.SynthesizeRecoveryStrategy` chooses actions based on state observations and minimizes the worst-case number of actions to reach a singleton or target region. It supports UR closure. `VerifyStrategy` independently replays the strategy for every possible observation. The search over belief subsets is exponential in |Q| in the worst case.

`NfaApproximateOpacity` checks approximate initial-state opacity (δ-ISO) and current-state opacity (δ-CSO). `VerifyDeltaIsoEnforcementByWord` checks δ-ISO both after a prescribed word and throughout its execution. Choose `Euclidean`, `LInfinity`, `DiscreteObservation`, or supply a state pseudometric through `CustomDistance`. The observer considers `O(|Q| · 2^|Q| · |Σ|)` state–estimate–event combinations in the worst case. See Yin, Zamani & Liu, IEEE TAC (2021), [doi:10.1109/TAC.2020.2998733](https://doi.org/10.1109/TAC.2020.2998733).

## What the tests cover

- Forward and bidirectional BFS agree on the Černý threshold for n = 2..9, (n − 1)², and the Wielandt threshold for n = 3..8, n² − 3n + 3. Bidirectional search also solves C₂₀ within 5,000 nodes.
- The heuristics return a word that does reset, and that word is no shorter than the exact word, on Černý (n ≤ 6) and on random complete automata.
- The exact BFS agrees with exhaustive enumeration up to length 6 on small complete and partial automata.
- The 240-state cell case study: the same words, the same node counts (47, 47, 2789), and the same safety flags, counterexamples, fresh reset, output prefix, and estimator (177,194 nodes on the reset of length 4; minimum estimate (2, 1)).
- The 5-state table: Γ_INC, Γ_PUB, Γ_SYN, and the k-anonymous word for k = 1..4.
- `Merge` with C_3 takes every state to the nominal state and does not change the old language.
- A recovery event, and the product of two private recovery events.
- Preset and adaptive Moore and Mealy experiments, including machines distinguishable only adaptively.
- Aperiodic and Eulerian reset bounds, cancellation, deterministic parallel expansion and budget stops.
- Robust reset under uncontrollable interleavings, delayed disclosures, current-state supervisors and local FMS recovery.

## Benchmarks

The Release command above compares forward and bidirectional BFS, SynchroP, SynchroPL, FastSynchro, beam search (width 64) and Natarajan 2′ on the same Černý automata (n = 8, 12, 14). Each row reports the median of three timed searches after a warm-up. Construction and rank checks are outside the timer. Every measured word must have rank 1 and length at least (n − 1)²; both exact searches must attain that length. On these synchronizing inputs, Algorithm 2′ uses only its global phase.

In a Release benchmark, the 240-state cell was in this order of magnitude relative to the times recorded in `reference/tac/results/case_study.json` (one recorded Python run, not a fresh rerun):

| Search | C# | Python (recorded) |
| --- | --- | --- |
| Γ_INC | 0.003 s | 0.0005 s |
| Γ_PUB | 0.19 s | 0.24 s |
| Γ_SYN | 0.011 s | 0.035 s |
| modular | < 0.001 s | 0.0001 s |

## Thesis (UFMG, 2020)

The thesis *Application of synchronizing automata to the safety of discrete-event systems* (title translated from Portuguese) is covered chapter by chapter. The numbers below are those of the thesis.

| Where | What the thesis defines | API |
| --- | --- | --- |
| Def. 3.1.1 | synchronizing with respect to the initial state, Syn_q0 | `ShortestResetToInitialState` |
| Prop. 3, Lemma 1 | parallel composition inherits synchronism when the inverse projections of the words meet | `SynchronizingSupervision.ProductResetToInitialStates` |
| Theorem 1, Cor. 5 | a synchronizing word exists that uses only uncontrollable (and recovery) events | `ShortestUncontrollableResetToInitialState` |
| Theorem 2 | the reduced supervisor remains synchronizing under the normality condition | `SynchronizingSupervision.Reduce` calls UltraDES `ReduceSupervisor` and tests Def. 3.1.1 on the result. The control cover itself was not reimplemented |
| Theorem 3, Def. 3.6.1 | the same for the localized supervisor | UltraDES `LocalizeSupervisor`, then `ShortestResetToInitialState` on each result |
| §4.1, Def. 4.2.1 | recovery event; a permutation of Σ_r synchronizes | `WithRecoveryEvent`, `IsRecoveryPermutationReset` |
| Def. 4.2.2 | nonblocking while ignoring Σ_r | `IsNonblockingIgnoringEvents` |
| Def. 4.2.3, Cor. 5 | controllability with Σ_nc ∪ Σ_r, and the synthesis | `RecoverySupervision.Monolithic`. UltraDES synthesizes with `nonBlocking: false` (Σ_r is already uncontrollable) and this library trims the states that fail to block only because of Σ_r |
| Def. 4.3.1, §4.3 | local supervisors and nonconflict without Σ_r | `RecoverySupervision.LocalModular`, `AreNonconflictingIgnoringRecovery` |
| Def. 5.1.1, Def. 5.2.1 | completion by self-loops of fictitious events | `CompleteWithSelfLoops` |
| Def. 5.1.3–5.1.4, Algorithm 1 | resynchronization word, with the match heuristic | `ResynchronizationWord` |
| Def. 5.2.2, Algorithm 2 | synchronization word for reconfiguration, with branch-and-bound on the image size | `SynchronizationWord` |

The tests reproduce the published examples: the Extended Small Factory has 18 states, 122 transitions, and 90 recovery transitions (Example 4.3); the word `b` resynchronizes the pair of Example 5.4; in Example 5.8, Algorithm 2, with alphabet `a, b, c`, returns `ab`; in the Small Factory of Example 5.9, `b2 b1 a2 b2` leads to the initial state.

### Chapter 6 — flexible manufacturing system (v0.2.0)

`ThesisFms` models the eight devices and eight unit-capacity buffers in L. V. R. Alves's thesis (UFMG, 2020, Figures 27–29). Odd numbers denote commands and even numbers uncontrollable completions. Each component has a private uncontrollable recovery event returning it to marked state 0. The model follows the figures (16 distinct recovery labels, versus 15 in the text). Use `includeRecoveryEvents: false` for Sections 6.1 and 6.2.

```csharp
using UltraDES.Synchronization.Examples;

var fms = ThesisFms.Create();
var local = fms.ComposeSubsystem(4); // robot, lathe and buffer E4
var reset = new[] { "rB4", "rr", "rt" }.Select(label => local.Events.Single(e => e.ToString() == label));
var recovered = local.Image(reset).Single().Equals(local.InitialState); // true
var last = fms.ComposeSubsystem(7, 8); // E7 and E8 share the last local problem
```

| Method | Product or components | Complexity |
| --- | --- | --- |
| `ThesisFms.Create`, `CreatePlant`, `CreateSpecification` | Build `Plants` and `Specifications` separately, or one device by name or buffer by number (1–8) | O(1) time and space for the fixed models |
| `ComposePlant` | Lazy product of the devices alone: 3,456 states, 39 events with recovery or 31 without | O(1) construction for this model; O(∏ \|Qᵢ\|) to enumerate states |
| `ComposeSubsystem`, `ComposeSystem` | Reachable product of selected buffers and devices sharing their events, or of all 16 components | O(dmN) time and O(dN) space after indexing for d components, m events and N reachable tuples |

These products precede supervisor synthesis. The tests check the components and local recovery; the thesis gives neither a reset word nor a state count for a full supervisor comparison.

## CDC 2021 — weak opacity

Dulce-Galindo, Alves, Raffo, and Pena, *Enforcing State-Based Opacity using Synchronizing Automata*, CDC 2021, doi:10.1109/CDC45484.2021.9683204.

| Where | API |
| --- | --- |
| Definition 3 (strong ISO) | `IsInitialStateOpaque` |
| Definition 5 (weak ISO) | `IsWeaklyInitialStateOpaque`. The empty word does not count: it belongs to every generated language |
| Definition 6 (weak IFO) | `IsWeaklyInitialAndFinalStateOpaque` |
| Theorem 1 and Corollary 1.1 | a complete automaton, hence a synchronizing one, is strongly ISO. The test is `IsInitialStateOpaque` on a complete automaton |
| Theorem 2 | `CarefulSynchronizationEnforcesWeakInitialStateOpacity` |
| Theorem 3 and Corollary 3.1 | `CarefulSynchronizationEnforcesWeakInitialAndFinalStateOpacity` and `IsStronglyConnected` |
| Section V | `MultiAgentCommunication`. The five-agent ring with only the event `b` takes leader 4 to agent 2 by `bbb`, and the only state compatible with final state 2 is 4. The Černý model uses `ws` of length 17 (`ab^4` three times, plus one `b`); the preimage of state 2 is `{0,1,2,3,4}` |

`StatesLeadingTo` is the backward run of Section V.

## ACC 2021 — reduction and localization

Alves and Pena, *On the Reduction and Localization of Synchronizing Supervisors*, ACC 2021. Theorems 1 and 2 are Theorems 2 and 3 of the thesis. `SynchronizingSupervision.Reduce` and `Localize` call the UltraDES reducer and localizer and test Definition 3.1.1 on the result. The control cover is not rebuilt here: UltraDES searches for a congruence, which is the hypothesis of the theorems.

The big factory of Section IV is `BigFactory`. With UltraDES 3.1.2 the monolithic supervisor has 16 states and 100 transitions, and every permutation of `r1 r2 r3 rB` is a shortest reset word (length 4). The reducer returns 8 states and 56 transitions; the localizers return 5, 5, and 3 states with 28, 28, and 15 transitions.

`RemoveGlobalSelfLoops` drops from the alphabet every event that is a self-loop at every state. In the closed loop with the plant that event never disables a plant transition and never changes the supervisor state, so plant ‖ S and plant ‖ S' have the same reachable transitions. `AddGlobalSelfLoops` puts those self-loops back. The bookkeeping self-loop τ is not removed.

After the removal the localized supervisors have 5 states and 23 transitions, 5 and 23, and 3 and 9, which are the numbers of Figure 5. The events removed are `r1` on the supervisor of M1, `r2` on that of M2, and `r3` and `b3` on that of M3. Over the alphabet that remains, `r2 rB` takes the supervisor of M1 to the initial state, `r1 rB` takes that of M2, and `rB` takes that of M3. Figure 5 assigns `r1 rB` to S_LOC,1 and `r2 rB` to S_LOC,2. In this version of UltraDES the reset that changes state is the other machine's: `r1` is a self-loop on all five states of M1's supervisor, and `r2` on all five of M2's, so the word drawn for that machine is not even in the reduced alphabet. `rB` resets the supervisor of M3, as in the figure.

The reduced supervisor, without `b3` and without `r3`, has 40 transitions, rather than the 48 of the paper. The two families are eight self-loops each, `(q, b3, q)` and `(q, r3, q)` for q from 0 to 7. Figure 4 draws `r3` on every self-loop bundle and in the word `r1 r2 r3 rB`, and it does not draw `b3`. The published 48 transitions are the 40 plus the eight self-loops of `r3`: putting only `r3` back yields 48 transitions, and the closed loop is unchanged. The eight transitions `(q, b3, q)` account for the difference between the 56 transitions in UltraDES and the 48 in the paper. Because `r3` is also a self-loop at every state, the operation removes it together with `b3`.
