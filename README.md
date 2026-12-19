# UltraDES.Synchronization

[![NuGet](https://img.shields.io/nuget/v/UltraDES.Synchronization.svg)](https://www.nuget.org/packages/UltraDES.Synchronization)
[![CI](https://github.com/lacsed/UltraDES-Synchronization/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/lacsed/UltraDES-Synchronization/actions/workflows/ci.yml)

UltraDES.Synchronization is a C# library for finding reset words, checking state-based opacity, and designing recovery supervisors. It works directly with [UltraDES](https://github.com/lacsed/UltraDES) automata and events, without modifying UltraDES.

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
dotnet run --project benchmarks/UltraDES.Synchronization.Bench -c Release
```

To use your local checkout instead of the NuGet package, add a project reference from your application directory:

```bash
dotnet add reference path/to/src/UltraDES.Synchronization/UltraDES.Synchronization.csproj
```

Identifiers, XML documentation, and this README are in English. Every public method cites its source and its complexity.

The directory `reference/tac/` holds the Python code that accompanied the TAC manuscript (it is not compiled). The golden tests compare words, node counts, and safety flags with `reference/tac/results/`.

## Sources

Sources read: the TAC manuscript (`Hiding the Initial State`, with `resetopacity.py`), the paper *Enforcing Initial-State Opacity in Multi-Agent Systems Using Synchronizing Automata*, and the TASE 2022 article (arXiv:2008.13062), whose conference version is the IFAC 2020 paper *Synchronism recovery of discrete event systems*.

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
| `NatarajanResetWord` | Algorithm 2 of Natarajan, FOCS 1986. The paper picks any mergeable pair; this method takes the least-index pair and a shortest careful merge word | |
| `SynchroPResetWord` | Roman's SynchroP. Default cost: φ of the image (AMC 2009 / Sarac et al. 2021). `SynchroCost.PairwiseDelta` is the 2007 sum of distance changes | O(n⁵ + \|Σ\| n²) |
| `SynchroPLResetWord` | the same search with the length of the merging word added to the cost. L is that length reward, not a lookahead | O(n⁵ + \|Σ\| n²) |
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
cerny.ShortestResetWord().Count;     // 9
cerny.Rank(AutomatonFamilies.CernyWord(4,
    cerny.Events.Single(e => e.ToString() == "a"),
    cerny.Events.Single(e => e.ToString() == "b"))); // 1
```

On a partial automaton, `IsPairSynchronizable` can be true while `IsSynchronizing` is false: the words that merge the pairs do not concatenate into a word defined at every state. The pair lemma is in the TAC manuscript and holds for complete automata.

On Roman's 5-state automaton (letters a, b; rows of δ are 0,0,3,2,4 and 3,0,1,4,2), the default cost gives SynchroPL `abbabbbababba` (length 13) and SynchroP `ababbabbbababba` (length 15). The 2007 cost gives SynchroPL `abbababbababba` (length 14) and SynchroP the same 15-letter word. The Černý and Wielandt automata are monotonic, so `ShortestMonotonicResetWord` meets the known thresholds.

## What the tests cover

- The Černý threshold for n = 2..8, (n − 1)², and the Wielandt threshold for n = 3..8, n² − 3n + 3.
- The heuristics return a word that does reset, and that word is no shorter than the exact word, on Černý (n ≤ 6) and on random complete automata.
- The exact BFS agrees with exhaustive enumeration up to length 6 on small complete and partial automata.
- The 240-state cell case study: the same words, the same node counts (47, 47, 2789), and the same safety flags, counterexamples, fresh reset, output prefix, and estimator (177,194 nodes on the reset of length 4; minimum estimate (2, 1)).
- The 5-state table: Γ_INC, Γ_PUB, Γ_SYN, and the k-anonymous word for k = 1..4.
- `Merge` with C_3 takes every state to the nominal state and does not change the old language.
- A recovery event, and the product of two private recovery events.
- Moore and Mealy homing and distinguishing.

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

The case study of Chapter 6 (the eight-device FMS) is not a golden test: the thesis publishes neither the word nor the state count of that supervisor. What it publishes with a closed number was tested: the Extended Small Factory has 18 states, 122 transitions, and 90 recovery transitions (Example 4.3); the word `b` resynchronizes the pair of Example 5.4; in Example 5.8, Algorithm 2, with alphabet `a, b, c`, returns `ab`; in the Small Factory of Example 5.9, `b2 b1 a2 b2` leads to the initial state.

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

## Not yet implemented / open items

- A reset word robust to uncontrollable events in the middle of the word (future work of the TAC manuscript).
- The FMS of Chapter 6 of the thesis, at the level of a golden test with a published word. The components appear only in the figure.
