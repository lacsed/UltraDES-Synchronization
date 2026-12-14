# UltraDES.Synchronization

Biblioteca C# separada da [UltraDES](https://github.com/lacsed/UltraDES) (LACSED, UFMG). Não altera a UltraDES: consome o pacote NuGet **UltraDES 3.0.0** (`netstandard2.1`) e reutiliza `DeterministicFiniteAutomaton`, `State`, `Event`, `Transition`, `Controllability` e a composição paralela.

Uma transição ausente é indefinida. Uma palavra *careful* só é aplicada a um conjunto quando está definida em todos os estados desse conjunto. A UltraDES não tem observabilidade no evento; a máscara de observação é um conjunto de eventos passado pelo chamador.

Licença: **GPL-3.0**, a mesma da UltraDES. Veja [LICENSE](LICENSE).

## Compilar e testar

Requer o SDK .NET 8 (a biblioteca em si é `netstandard2.1`).

```bash
dotnet build UltraDES.Synchronization.sln
dotnet test tests/UltraDES.Synchronization.Tests/UltraDES.Synchronization.Tests.csproj
dotnet run --project benchmarks/UltraDES.Synchronization.Bench
```

Para usar noutro projeto:

```bash
dotnet add reference caminho/para/src/UltraDES.Synchronization/UltraDES.Synchronization.csproj
```

```csharp
using UltraDES;
using UltraDES.Synchronization;
```

Os identificadores e a documentação XML estão em inglês. Cada método público cita a fonte e a complexidade.

O diretório `reference/tac/` é o código Python que acompanhou o manuscrito da TAC (não é compilado). Os testes dourados comparam palavras, número de nós e as bandeiras de segurança com `reference/tac/results/`.

## Pesquisa do Lucas

Fontes lidas: o manuscrito da TAC (`Hiding the Initial State`, com `resetopacity.py`), o texto *Enforcing Initial-State Opacity in Multi-Agent Systems Using Synchronizing Automata*, e o artigo da TASE 2022 (arXiv:2008.13062), cuja versão de congresso é o IFAC 2020 *Synchronism recovery of discrete event systems*.

### Opacidade do estado inicial

`SynthesizeOpacityReset` é o Algoritmo 1 do manuscrito da TAC. As letras de `forcible` são tentadas na ordem dada; essa ordem escolhe qual palavra mais curta volta quando há várias.

| Objetivo | Método | O que pede |
| --- | --- | --- |
| Γ_INC | `OpacityGoal.Inclusion` | certificado δ(QS, w) ⊆ δ(QNS, w) |
| Γ_SYN | `OpacityGoal.Synchronization` | \|δ(QS, w) ∪ δ(QNS, w)\| = 1, na busca por pares (o número de nós bate com o Python) |
| Γ_PUB | `OpacityGoal.Public` | a planta é ISO para as imagens correntes e para a máscara `observable` |

```csharp
var table = ManufacturingCell.IndexingTable(includeGrip: false);
var secret = new[] { table.States.Single(s => s.ToString() == "2") };
var others = table.States.Where(s => s.ToString() != "2");
var move = table.Events.Where(e => e.ToString() is "rot1" or "push1");
var word = table.SynthesizeOpacityReset(secret, others, move, OpacityGoal.Inclusion);
// rot1, rot1, rot1, push1 — 47 nós na célula de 240 estados, 4 na mesa
```

Ainda no manuscrito:

- `SatisfiesContainment` — o certificado, em O(|w| |Q0|).
- `IsAdmissible` — a palavra está definida em todo Q0.
- `IsInitialStateOpaque` — ISO forte: P_o(L(G, QS)) ⊆ P_o(L(G, QNS)).
- `ForcedPrefix` — o laço G_w. `IsPubliclySafe` e `IsPrivatelySafe` usam esse laço.
- `ShortestAnonymousWord` — palavra k-anônima mais curta (a margem da estimativa). k = 1 é o certificado.
- `ModularResetWord` — concatena um reset careful de cada componente nas letras privadas dele. Na célula, `ManufacturingCell.ModularReset` devolve a palavra de comprimento 20 (Černý da mesa, `left³`, `abort`).
- `MergeWithCerny` — cola C_n à planta. `AutomatonFamilies.CernyWord` tem comprimento (n − 1)² e leva todo estado ao estado nominal. As transições antigas ficam iguais.
- `PrefixOutputInsertion` — prefixo só no canal de saída (a comparação com Ji, Yin e Lafortune). Não é publicamente seguro se a planta já não for ISO.
- `SupervisedPrefix` — executa w na planta e depois S ‖ G a partir do estado inicial do supervisor (corolário de operação supervisionada).
- `MinimumInitialEstimate` — estimador do estudo de caso (tamanho mínimo da estimativa e quantos nós o estimador tem).
- `ManufacturingCell.Create()` — a célula da seção VII: 240 estados, 1605 transições, |Q0| = 40, |QS| = 8. `abort` é o único não observável. Os comandos forcíveis e também `grip`, `drop` e `take` estão marcados como controláveis; `scan`, `finish`, `fail` e `repair` como não controláveis. Essa partição não existe no Python; é a forma de preencher `Controllability`.

A busca exata de um reset qualquer, com menos nós que Γ_SYN, é `ShortestResetWord` (subconjuntos, não pares).

### Recuperação e sincronização com o estado inicial

Alves e Pena, IEEE TASE 19(1):486–496, 2022 (doi:10.1109/TASE.2020.3041207):

```csharp
var recovery = new Event("r", Controllability.Uncontrollable);
var resetting = plant.WithRecoveryEvent(recovery);          // IV-D1: todo estado vai ao inicial
resetting.ShortestResetToInitialState();                    // Definição 4
resetting.IsRecoveryPermutationReset(new[] { recovery }, new[] { recovery }); // Definição 5
resetting.IsNonblockingIgnoringEvents(new[] { recovery });  // Definição 6
```

A Definição 7 (controlabilidade com Σ_u ∪ Σ_r) é o `IsControllable` da UltraDES, desde que o evento de recuperação seja não controlável. `SynchronousProduct.Compose` materializa o produto síncrono inteiro, incluindo pares inalcançáveis a partir do estado nominal: é o produto em que uma falha pode ter dessincronizado planta e supervisor.

## Algoritmos clássicos

| Método | O que faz | Complexidade |
| --- | --- | --- |
| `IsSynchronizing` | existe palavra careful de reset. Se o autômato é completo nas letras pedidas, usa o autômato de pares | O(\|Σ\| n²) no caso completo; conjunto das partes se for parcial |
| `IsPairSynchronizable` | todo par tem uma palavra que o funde. Necessário sempre; suficiente quando as letras são totais | O(\|Σ\| n²) |
| `ShortestResetWord` / `ResetThreshold` | palavra careful mais curta, por BFS no conjunto das partes, com orçamento de nós | O(\|Σ\| 2ⁿ), cortado por `ResetQuery.NodeBudget` |
| `Image`, `Rank` | imagem e \|δ(Q, w)\|. Reset tem posto 1 | O(\|w\| n) |
| `EppsteinResetWord` | funde sempre o par mais próximo (Eppstein, SIAM J. Comput. 1990). No caso completo e sincronizável o comprimento é no máximo (n³ − n) / 6 | O(\|Σ\| n²) mais as fusões |
| `GreedyResetWord` | letra que mais encolhe a imagem; se nenhuma encolhe, um passo de Eppstein | |
| `CycleResetWord` | no estilo do ciclo de Trahtman: se toda letra permuta a imagem, procura uma potência seguida de uma letra que encolhe | |
| `NatarajanResetWord` | funde o par de menor índice. É o esquema anterior ao de Eppstein, não uma transcrição linha a linha do FOCS 1986 | |
| `SynchroPResetWord`, `SynchroPLResetWord` | potencial = soma das distâncias de fusão dos pares; PL olha uma letra à frente (estilo Roman, AMC 2009) | |
| `ResetQuery.From` | sincronização de um subconjunto | |
| `ResetQuery.Into` com `Singleton` | reset para um estado nomeado, ou só entrada no subconjunto se `Singleton` for falso | |
| `ResetQuery.Enabled` | evento desabilitado pelo supervisor conta como transição indefinida | |
| `AutomatonFamilies.Cerny` | C_n, limiar (n − 1)² (Černý, 1964) | |
| `AutomatonFamilies.Wielandt` | W_n, limiar n² − 3n + 3 | |
| `RandomAutomata.Complete` / `Partial` | geradores com semente, para teste e benchmark | |
| `ObservationExperiments` | palavra de homing ou de distinção de Moore/Mealy. A máscara de eventos não serve para isso: uma palavra fixa tem a mesma projeção a partir de todo estado. Pode-se usar a marcação como saída de Moore | até nⁿ partições; orçamento padrão 100 000 |

```csharp
var cerny = AutomatonFamilies.Cerny(4);
cerny.IsSynchronizing();             // true
cerny.ShortestResetWord().Count;     // 9
cerny.Rank(AutomatonFamilies.CernyWord(4,
    cerny.Events.Single(e => e.ToString() == "a"),
    cerny.Events.Single(e => e.ToString() == "b"))); // 1
```

Num autômato parcial, `IsPairSynchronizable` pode ser verdadeiro e `IsSynchronizing` falso: as palavras que fundem os pares não se concatenam numa palavra definida em todos os estados. O lema dos pares está no manuscrito da TAC e vale para autômatos completos.

## O que os testes cobrem

- Limiar da Černý para n = 2..8, (n − 1)², e da Wielandt para n = 3..8, n² − 3n + 3.
- As heurísticas devolvem uma palavra que de fato reseta, e não é mais curta que a palavra exata, na Černý (n ≤ 6) e em autômatos completos aleatórios.
- A BFS exata coincide com a enumeração exaustiva até comprimento 6 em autômatos pequenos, completos e parciais.
- Estudo de caso da célula de 240 estados: as mesmas palavras, os mesmos números de nós (47, 47, 2789) e as mesmas bandeiras de segurança, contra-exemplos, reset fresco, prefixo de saída e estimador (177 194 nós no reset de comprimento 4; estimativa mínima (2, 1)).
- Mesa de 5 estados: Γ_INC, Γ_PUB, Γ_SYN e a palavra k-anônima para k = 1..4.
- `Merge` com C_3 leva todo estado ao nominal e não muda a linguagem antiga.
- Evento de recuperação e produto de dois eventos de recuperação privados.
- Homing e distinção de Moore e Mealy.

No benchmark em Release, a célula de 240 estados ficou nesta ordem de grandeza em relação aos tempos gravados em `reference/tac/results/case_study.json` (uma corrida do Python, não uma reexecução):

| Busca | C# | Python (gravado) |
| --- | --- | --- |
| Γ_INC | 0,003 s | 0,0005 s |
| Γ_PUB | 0,19 s | 0,24 s |
| Γ_SYN | 0,011 s | 0,035 s |
| modular | < 0,001 s | 0,0001 s |

## Tese (UFMG, 2020)

A tese *Aplicação de autômatos sincronizáveis na segurança de sistemas a eventos discretos* está coberta por capítulo. Os números abaixo são os da tese.

| Onde | O que a tese define | API |
| --- | --- | --- |
| Def. 3.1.1 | sincronizável em relação ao estado inicial, Syn_q0 | `ShortestResetToInitialState` |
| Prop. 3, Lema 1 | a composição paralela herda o sincronismo quando as projeções inversas das palavras se encontram | `SynchronizingSupervision.ProductResetToInitialStates` |
| Teorema 1, Cor. 5 | existe palavra de sincronismo só com eventos não controláveis (e de recuperação) | `ShortestUncontrollableResetToInitialState` |
| Teorema 2 | o supervisor reduzido continua sincronizável sob a condição de normalidade | `SynchronizingSupervision.Reduce` chama `ReduceSupervisor` da UltraDES e testa a Def. 3.1.1 no resultado. A cobertura de controle em si não foi reimplementada |
| Teorema 3, Def. 3.6.1 | o mesmo para o supervisor localizado | `LocalizeSupervisor` da UltraDES, e em seguida `ShortestResetToInitialState` em cada resultado |
| §4.1, Def. 4.2.1 | evento de recuperação; permutação de Σ_r sincroniza | `WithRecoveryEvent`, `IsRecoveryPermutationReset` |
| Def. 4.2.2 | não-bloqueio ignorando Σ_r | `IsNonblockingIgnoringEvents` |
| Def. 4.2.3, Cor. 5 | controlabilidade com Σ_nc ∪ Σ_r, e a síntese | `RecoverySupervision.Monolithic`. A UltraDES sintetiza com `nonBlocking: false` (Σ_r já é não controlável) e esta biblioteca poda os estados que só deixam de bloquear por causa de Σ_r |
| Def. 4.3.1, §4.3 | supervisores locais e não-conflito sem Σ_r | `RecoverySupervision.LocalModular`, `AreNonconflictingIgnoringRecovery` |
| Def. 5.1.1, Def. 5.2.1 | completar com auto-laços de eventos falsos | `CompleteWithSelfLoops` |
| Def. 5.1.3–5.1.4, Algoritmo 1 | palavra de ressincronização, com a heurística do match | `ResynchronizationWord` |
| Def. 5.2.2, Algoritmo 2 | palavra de sincronização para reconfiguração, com o branch-and-bound do tamanho da imagem | `SynchronizationWord` |

O estudo de caso do capítulo 6 (o SFM de oito dispositivos) não entra como teste dourado: a tese não publica a palavra nem a contagem de estados desse supervisor. O que ela publica com número fechado foi testado: a Pequena Fábrica Estendida fica com 18 estados, 122 transições e 90 transições de recuperação (Exemplo 4.3); a palavra `b` ressincroniza o par do Exemplo 5.4; no Exemplo 5.8 o Algoritmo 2, com o alfabeto `a, b, c`, devolve `ab`; na Pequena Fábrica do Exemplo 5.9, `b2 b1 a2 b2` leva ao estado inicial.

## CDC 2021 — opacidade fraca

Dulce-Galindo, Alves, Raffo e Pena, *Enforcing State-Based Opacity using Synchronizing Automata*, CDC 2021, doi:10.1109/CDC45484.2021.9683204.

| Onde | API |
| --- | --- |
| Definição 3 (ISO forte) | `IsInitialStateOpaque` |
| Definição 5 (ISO fraca) | `IsWeaklyInitialStateOpaque`. A palavra vazia não conta: ela está em toda linguagem gerada |
| Definição 6 (IFO fraca) | `IsWeaklyInitialAndFinalStateOpaque` |
| Teorema 1 e Corolário 1.1 | autômato completo, logo sincronizável, é ISO forte. O teste é `IsInitialStateOpaque` num autômato completo |
| Teorema 2 | `CarefulSynchronizationEnforcesWeakInitialStateOpacity` |
| Teorema 3 e Corolário 3.1 | `CarefulSynchronizationEnforcesWeakInitialAndFinalStateOpacity` e `IsStronglyConnected` |
| Seção V | `MultiAgentCommunication`. O anel de cinco agentes com só o evento `b` leva o líder 4 ao agente 2 por `bbb`, e o único estado compatível com o estado final 2 é o 4. O modelo de Černý usa `ws` de comprimento 17 (`ab^4` três vezes, mais um `b`); a pré-imagem do estado 2 é `{0,1,2,3,4}` |

`StatesLeadingTo` é a execução para trás da Seção V.

## ACC 2021 — redução e localização

Alves e Pena, *On the Reduction and Localization of Synchronizing Supervisors*, ACC 2021. Os Teoremas 1 e 2 são os Teoremas 2 e 3 da tese. `SynchronizingSupervision.Reduce` e `Localize` chamam o redutor e o localizador da UltraDES e testam a Definição 3.1.1 no resultado. A cobertura de controle não é reconstruída aqui: a UltraDES procura uma congruência, que é a hipótese dos teoremas.

A fábrica grande da Seção IV está em `BigFactory`. Com a UltraDES 3.0.0 o supervisor monolítico tem 16 estados e 100 transições, e qualquer permutação de `r1 r2 r3 rB` é uma palavra de reset mais curta (comprimento 4). O redutor devolve 8 estados e 56 transições; os localizadores devolvem 5, 5 e 3 estados com 28, 28 e 15 transições.

`RemoveGlobalSelfLoops` tira do alfabeto cada evento que é auto-laço em todos os estados. No laço fechado com a planta esse evento nunca desabilita uma transição da planta e nunca muda o estado do supervisor, então planta ‖ S e planta ‖ S' têm as mesmas transições alcançáveis. `AddGlobalSelfLoops` recoloca esses auto-laços. O auto-laço de livro τ não é removido.

Depois da remoção os localizados ficam com 5 estados e 23 transições, 5 e 23, e 3 e 9, que são os números da Figura 5. Os eventos retirados são `r1` no supervisor de M1, `r2` no de M2, e `r3` e `b3` no de M3. Sobre o alfabeto que sobra, `r2 rB` leva o supervisor de M1 ao inicial, `r1 rB` leva o de M2, e `rB` leva o de M3. A Figura 5 atribui `r1 rB` a S_LOC,1 e `r2 rB` a S_LOC,2. Nesta versão da UltraDES o reset que muda de estado é o da outra máquina: `r1` é auto-laço nos cinco estados do supervisor de M1, e `r2` nos cinco do de M2, então a palavra desenhada para essa máquina nem está no alfabeto reduzido. `rB` reseta o supervisor de M3, como na figura.

O reduzido, sem `b3` e sem `r3`, fica com 40 transições, não com as 48 do artigo. As duas famílias são oito auto-laços cada, `(q, b3, q)` e `(q, r3, q)` para q de 0 a 7. A Figura 4 desenha `r3` em todo feixe de auto-laço e na palavra `r1 r2 r3 rB`, e não desenha `b3`. As 48 transições publicadas são as 40 mais os oito auto-laços de `r3`: recolocar só `r3` devolve 48 transições, e o laço fechado continua o mesmo. As oito transições `(q, b3, q)` são o que separa as 56 da UltraDES 3.0 das 48 do artigo. Como `r3` também é auto-laço em todo estado, a operação o remove junto com `b3`.

## Ainda não implementado / precisa do Lucas

- **DEDS 2023**. Não há artigo de sincronização com o Lucas como primeiro autor. *A multi-objective approach for manufacturing systems with multiple production routes* (Alves, Rafael, Batista, Pena) é de rotas de produção e ficou de fora.
- **SynchroP / SynchroPL** (Roman, 2009): o artigo é pago e não foi relido linha a linha. A implementação é o potencial da soma das distâncias de pares, com desempate pela ordem do alfabeto e um passo de Eppstein quando o passo não muda o conjunto.
- **Natarajan, FOCS 1986**: não foi relido linha a linha. O método funde o par de menor índice.
- Palavra de reset robusta a eventos incontroláveis no meio da palavra (trabalho futuro do manuscrito da TAC).
- O SFM do capítulo 6 da tese, no nível de um teste dourado com a palavra publicada. Os componentes estão só na figura.
