using System.Globalization;
using UltraDES;

namespace UltraDES.Synchronization
{
    internal static class OpacityEngine
    {
        public static WordSearchResult Synthesize(
            DeterministicFiniteAutomaton plant,
            IReadOnlyList<AbstractState> secret,
            IReadOnlyList<AbstractState> nonSecret,
            IReadOnlyList<AbstractEvent> forcible,
            OpacityGoal goal,
            IEnumerable<AbstractEvent> observable,
            int? nodeBudget,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (goal == OpacityGoal.Public && observable == null)
                throw new ArgumentException("Γ_PUB needs the observation map.", nameof(observable));

            var indexed = IndexedAutomaton.Create(plant);
            var secretSet = indexed.SetOf(secret);
            var nonSecretSet = indexed.SetOf(nonSecret);
            var alphabet = new List<int>(forcible.Count);
            foreach (var ev in forcible)
                alphabet.Add(indexed.EventIndex(ev));

            bool IsGoal(BitSet secretImage, BitSet nonSecretImage)
            {
                if (goal == OpacityGoal.Inclusion)
                    return secretImage.IsSubsetOf(nonSecretImage);
                if (goal == OpacityGoal.Synchronization)
                    return secretImage.UnionCount(nonSecretImage) == 1;
                if (secretImage.IsSubsetOf(nonSecretImage)) return true;
                var inclusion = LanguageInclusion.Projected(indexed, secretImage, indexed, nonSecretImage, observable, cancellationToken);
                return inclusion.Included;
            }

            var start = new SetPair(secretSet, nonSecretSet);
            if (IsGoal(secretSet, nonSecretSet))
                return new WordSearchResult(true, true, 1, Array.Empty<AbstractEvent>());

            var parent = new Dictionary<SetPair, Parent>();
            parent[start] = Parent.Root;
            var queue = new Queue<SetPair>();
            queue.Enqueue(start);
            var leftBuilder = new BitSet.Builder(indexed.StateCount);
            var rightBuilder = new BitSet.Builder(indexed.StateCount);

            while (queue.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var node = queue.Dequeue();
                foreach (var ev in alphabet)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (ev < 0) continue;
                    if (!indexed.TryImage(node.A, ev, null, leftBuilder)) continue;
                    if (!indexed.TryImage(node.B, ev, null, rightBuilder)) continue;
                    var next = new SetPair(leftBuilder.ToSet(), rightBuilder.ToSet());
                    if (parent.ContainsKey(next)) continue;
                    parent[next] = new Parent(node, ev);
                    if (IsGoal(next.A, next.B))
                        return new WordSearchResult(true, true, parent.Count, Word(indexed, parent, next));
                    if (nodeBudget.HasValue && parent.Count > nodeBudget.Value)
                        return new WordSearchResult(false, false, parent.Count, Array.Empty<AbstractEvent>());
                    queue.Enqueue(next);
                }
            }

            return new WordSearchResult(false, true, parent.Count, Array.Empty<AbstractEvent>());
        }

        public static WordSearchResult Anonymous(
            DeterministicFiniteAutomaton plant,
            IReadOnlyList<AbstractState> secret,
            IReadOnlyList<AbstractState> nonSecret,
            IReadOnlyList<AbstractEvent> forcible,
            int anonymity,
            int? nodeBudget,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (anonymity < 1) throw new ArgumentOutOfRangeException(nameof(anonymity));
            var indexed = IndexedAutomaton.Create(plant);
            var order = new List<AbstractState>(secret.Count + nonSecret.Count);
            order.AddRange(secret);
            order.AddRange(nonSecret);
            var map = new int[order.Count];
            for (var i = 0; i < order.Count; i++)
                map[i] = indexed.IndexOf(order[i]);
            var secretCount = secret.Count;

            bool IsGoal(int[] image)
            {
                for (var i = 0; i < secretCount; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var companions = 0;
                    for (var j = secretCount; j < image.Length; j++)
                    {
                        if (image[j] == image[i]) companions++;
                    }

                    if (companions < anonymity) return false;
                }

                return true;
            }

            var start = new IntMap((int[])map.Clone());
            if (IsGoal(start.Map))
                return new WordSearchResult(true, true, 1, Array.Empty<AbstractEvent>());

            var alphabet = new List<int>(forcible.Count);
            foreach (var ev in forcible)
                alphabet.Add(indexed.EventIndex(ev));

            var parent = new Dictionary<IntMap, MapParent>();
            parent[start] = MapParent.Root;
            var queue = new Queue<IntMap>();
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var node = queue.Dequeue();
                foreach (var ev in alphabet)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (ev < 0) continue;
                    var nextMap = new int[node.Map.Length];
                    var defined = true;
                    for (var i = 0; i < node.Map.Length; i++)
                    {
                        if (!indexed.IsDefined(node.Map[i], ev, null))
                        {
                            defined = false;
                            break;
                        }

                        nextMap[i] = indexed.Delta(node.Map[i], ev);
                    }

                    if (!defined) continue;
                    var next = new IntMap(nextMap);
                    if (parent.ContainsKey(next)) continue;
                    parent[next] = new MapParent(node, ev);
                    if (IsGoal(next.Map))
                        return new WordSearchResult(true, true, parent.Count, MapWord(indexed, parent, next));
                    if (nodeBudget.HasValue && parent.Count > nodeBudget.Value)
                        return new WordSearchResult(false, false, parent.Count, Array.Empty<AbstractEvent>());
                    queue.Enqueue(next);
                }
            }

            return new WordSearchResult(false, true, parent.Count, Array.Empty<AbstractEvent>());
        }

        public static ClosedLoopResult ForcedPrefix(
            DeterministicFiniteAutomaton plant,
            IReadOnlyList<AbstractEvent> word,
            DeterministicFiniteAutomaton post)
        {
            var moving = IndexedAutomaton.Create(plant);
            var after = post == null ? moving : IndexedAutomaton.Create(post);
            return BuildPrefix(moving, after, word, stay: false, landing: null);
        }

        public static ClosedLoopResult PrefixInsertion(DeterministicFiniteAutomaton plant, IReadOnlyList<AbstractEvent> prefix)
        {
            var indexed = IndexedAutomaton.Create(plant);
            return BuildPrefix(indexed, indexed, prefix, stay: true, landing: null);
        }

        public static ClosedLoopResult SupervisedPrefix(
            DeterministicFiniteAutomaton plant,
            DeterministicFiniteAutomaton supervisor,
            IReadOnlyList<AbstractEvent> word)
        {
            var product = SynchronousProduct.Compose(supervisor, plant, "S||G");
            var productIndex = IndexedAutomaton.Create(product);
            var supervisorInitial = supervisor.InitialState;
            AbstractState Land(AbstractState plantState)
            {
                var combined = AutomatonFactory.Combine(supervisorInitial, plantState);
                if (!productIndex.TryIndex(combined, out var index))
                    throw new InvalidOperationException("The supervisor did not admit the post-reset plant state.");
                return productIndex.States[index];
            }

            var moving = IndexedAutomaton.Create(plant);
            return BuildPrefix(moving, productIndex, word, stay: false, landing: Land);
        }

        public static MergeResult Merge(
            DeterministicFiniteAutomaton plant,
            AbstractState nominal,
            AbstractEvent resetLetter,
            AbstractEvent cycleLetter,
            IDictionary<AbstractState, int> suppliedPi)
        {
            if (plant.Events.Contains(resetLetter) || plant.Events.Contains(cycleLetter))
                throw new ArgumentException("The Černý letters must be fresh.");
            if (resetLetter.Equals(cycleLetter))
                throw new ArgumentException("The two Černý letters must be distinct.");

            var states = plant.States.ToList();
            var n = states.Count;
            if (n < 2) throw new ArgumentException("Merge needs at least two states.", nameof(plant));
            var pi = new Dictionary<AbstractState, int>();
            if (suppliedPi == null)
            {
                pi[nominal] = 1;
                var rest = new List<int>();
                for (var c = 0; c < n; c++)
                {
                    if (c != 1) rest.Add(c);
                }

                var cursor = 0;
                foreach (var state in states)
                {
                    if (state.Equals(nominal)) continue;
                    pi[state] = rest[cursor++];
                }
            }
            else
            {
                foreach (var pair in suppliedPi)
                    pi[pair.Key] = pair.Value;
            }

            if (pi.Count != n || !pi.TryGetValue(nominal, out var nominalIndex) || nominalIndex != 1)
                throw new ArgumentException("The bijection must send the nominal state to Černý state 1 and cover every state.");

            var inverse = new AbstractState[n];
            foreach (var pair in pi)
            {
                if (pair.Value < 0 || pair.Value >= n || inverse[pair.Value] != null)
                    throw new ArgumentException("The Černý index is not a bijection onto 0..n-1.");
                inverse[pair.Value] = pair.Key;
            }

            var transitions = plant.Transitions.ToList();
            foreach (var state in states)
            {
                var cerny = pi[state];
                var byReset = cerny == 0 ? 1 : cerny;
                var byCycle = (cerny + 1) % n;
                transitions.Add(new Transition(state, resetLetter, inverse[byReset]));
                transitions.Add(new Transition(state, cycleLetter, inverse[byCycle]));
            }

            var merged = new DeterministicFiniteAutomaton(transitions, plant.InitialState, plant.Name + "+Cerny");
            return new MergeResult(merged, pi, resetLetter, cycleLetter);
        }

        public static EstimateSnapshot MinEstimate(
            DeterministicFiniteAutomaton closedLoop,
            IReadOnlyDictionary<AbstractState, AbstractState> initialOf,
            IReadOnlyList<AbstractState> initials,
            IReadOnlyCollection<AbstractState> secret,
            IEnumerable<AbstractEvent> observable,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var indexed = IndexedAutomaton.Create(closedLoop);
            var obs = new HashSet<AbstractEvent>(observable ?? Array.Empty<AbstractEvent>());
            var unobs = new List<int>();
            var obsIndex = new List<int>();
            for (var i = 0; i < indexed.EventCount; i++)
            {
                if (obs.Contains(indexed.Events[i])) obsIndex.Add(i);
                else unobs.Add(i);
            }

            var secretAt = new bool[initials.Count];
            var secretSet = new HashSet<AbstractState>(secret);
            var seed = new List<int>(initials.Count);
            for (var i = 0; i < initials.Count; i++)
            {
                secretAt[i] = secretSet.Contains(initials[i]);
                if (!initialOf.TryGetValue(initials[i], out var start))
                    throw new ArgumentException("An initial state has no closed-loop state.", nameof(initials));
                seed.Add((i * indexed.StateCount) + indexed.IndexOf(start));
            }

            var origin = ClosePairs(indexed, seed, unobs, cancellationToken);
            var seen = new HashSet<IntMap>();
            var stack = new Stack<IntMap>();
            var root = new IntMap(origin);
            seen.Add(root);
            stack.Push(root);
            var bestTotal = int.MaxValue;
            var bestNonSecret = int.MaxValue;

            while (stack.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var node = stack.Pop();
                Score(node.Map, indexed.StateCount, secretAt, ref bestTotal, ref bestNonSecret);
                foreach (var ev in obsIndex)
                {
                    var image = new List<int>();
                    foreach (var code in node.Map)
                    {
                        var state = code % indexed.StateCount;
                        if (!indexed.IsDefined(state, ev, null)) continue;
                        var next = indexed.Delta(state, ev);
                        image.Add(((code / indexed.StateCount) * indexed.StateCount) + next);
                    }

                    if (image.Count == 0) continue;
                    var closed = ClosePairs(indexed, image, unobs, cancellationToken);
                    var nextNode = new IntMap(closed);
                    if (!seen.Add(nextNode)) continue;
                    stack.Push(nextNode);
                }
            }

            return new EstimateSnapshot(bestTotal, bestNonSecret, seen.Count);
        }

        private static void Score(int[] pairs, int stateCount, bool[] secretAt, ref int bestTotal, ref int bestNonSecret)
        {
            var present = new bool[secretAt.Length];
            var hitsSecret = false;
            foreach (var code in pairs)
            {
                var initial = code / stateCount;
                if (present[initial]) continue;
                present[initial] = true;
                if (secretAt[initial]) hitsSecret = true;
            }

            if (!hitsSecret) return;
            var total = 0;
            var nonSecret = 0;
            for (var i = 0; i < present.Length; i++)
            {
                if (!present[i]) continue;
                total++;
                if (!secretAt[i]) nonSecret++;
            }

            if (total < bestTotal || (total == bestTotal && nonSecret < bestNonSecret))
            {
                bestTotal = total;
                bestNonSecret = nonSecret;
            }
        }

        private static int[] ClosePairs(IndexedAutomaton indexed, List<int> seed, List<int> unobservable, CancellationToken cancellationToken)
        {
            var seen = new HashSet<int>();
            var stack = new List<int>(seed);
            for (var i = 0; i < stack.Count; i++)
                seen.Add(stack[i]);
            for (var p = 0; p < stack.Count; p++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var code = stack[p];
                var initial = code / indexed.StateCount;
                var state = code % indexed.StateCount;
                foreach (var ev in unobservable)
                {
                    if (!indexed.IsDefined(state, ev, null)) continue;
                    var next = (initial * indexed.StateCount) + indexed.Delta(state, ev);
                    if (!seen.Add(next)) continue;
                    stack.Add(next);
                }
            }

            stack.Sort();
            return stack.ToArray();
        }

        private static ClosedLoopResult BuildPrefix(
            IndexedAutomaton moving,
            IndexedAutomaton after,
            IReadOnlyList<AbstractEvent> word,
            bool stay,
            Func<AbstractState, AbstractState> landing)
        {
            var length = word.Count;
            var pre = new AbstractState[length][];
            for (var k = 0; k < length; k++)
            {
                pre[k] = new AbstractState[moving.StateCount];
                for (var i = 0; i < moving.StateCount; i++)
                    pre[k][i] = new State("pre:" + k.ToString(CultureInfo.InvariantCulture) + ":" + i.ToString(CultureInfo.InvariantCulture));
            }

            var post = new AbstractState[after.StateCount];
            for (var i = 0; i < after.StateCount; i++)
                post[i] = after.States[i];

            var transitions = new List<Transition>();
            for (var i = 0; i < after.StateCount; i++)
            {
                for (var e = 0; e < after.EventCount; e++)
                {
                    if (!after.IsDefined(i, e, null)) continue;
                    if (after.Events[e].Equals(AutomatonFactory.RetentionEvent)) continue;
                    transitions.Add(new Transition(post[i], after.Events[e], post[after.Delta(i, e)]));
                }
            }

            var initialOf = new Dictionary<AbstractState, AbstractState>();
            for (var i = 0; i < moving.StateCount; i++)
            {
                var origin = moving.States[i];
                initialOf[origin] = length == 0 ? Landing(origin, after, landing, post) : pre[0][i];
            }

            for (var k = 0; k < length; k++)
            {
                var ev = word[k];
                var index = moving.EventIndex(ev);
                for (var i = 0; i < moving.StateCount; i++)
                {
                    AbstractState destination;
                    if (stay)
                    {
                        destination = k + 1 < length ? pre[k + 1][i] : Landing(moving.States[i], after, landing, post);
                    }
                    else
                    {
                        if (index < 0 || !moving.IsDefined(i, index, null)) continue;
                        var next = moving.Delta(i, index);
                        destination = k + 1 < length
                            ? pre[k + 1][next]
                            : Landing(moving.States[next], after, landing, post);
                    }

                    transitions.Add(new Transition(pre[k][i], ev, destination));
                }
            }

            var required = new List<AbstractState>();
            for (var k = 0; k < length; k++)
                required.AddRange(pre[k]);
            if (length == 0)
                required.AddRange(initialOf.Values);

            var initial = initialOf[moving.States[moving.IndexOf(FindInitial(moving))]];
            var automaton = AutomatonFactory.Build(transitions, initial, moving.States.Length + "+prefix", required);
            return new ClosedLoopResult(automaton, initialOf);
        }

        private static AbstractState FindInitial(IndexedAutomaton moving)
        {
            return moving.States[0];
        }

        private static AbstractState Landing(
            AbstractState plantState,
            IndexedAutomaton after,
            Func<AbstractState, AbstractState> landing,
            AbstractState[] post)
        {
            if (landing != null) return landing(plantState);
            if (!after.TryIndex(plantState, out var index))
                throw new InvalidOperationException("The post automaton does not contain plant state '" + plantState + "'.");
            return post[index];
        }

        private static IReadOnlyList<AbstractEvent> Word(IndexedAutomaton indexed, Dictionary<SetPair, Parent> parent, SetPair goal)
        {
            var letters = new List<AbstractEvent>();
            var current = goal;
            while (true)
            {
                var link = parent[current];
                if (link.Previous == null) break;
                letters.Add(indexed.Events[link.Event]);
                current = link.Previous;
            }

            letters.Reverse();
            return letters;
        }

        private static IReadOnlyList<AbstractEvent> MapWord(IndexedAutomaton indexed, Dictionary<IntMap, MapParent> parent, IntMap goal)
        {
            var letters = new List<AbstractEvent>();
            var current = goal;
            while (true)
            {
                var link = parent[current];
                if (link.Previous == null) break;
                letters.Add(indexed.Events[link.Event]);
                current = link.Previous;
            }

            letters.Reverse();
            return letters;
        }

        private sealed class Parent
        {
            public static readonly Parent Root = new Parent(null, -1);

            public Parent(SetPair previous, int ev)
            {
                Previous = previous;
                Event = ev;
            }

            public SetPair Previous { get; }

            public int Event { get; }
        }

        private sealed class MapParent
        {
            public static readonly MapParent Root = new MapParent(null, -1);

            public MapParent(IntMap previous, int ev)
            {
                Previous = previous;
                Event = ev;
            }

            public IntMap Previous { get; }

            public int Event { get; }
        }
    }

    /// <summary>
    /// Minimum initial-state estimate along the observations of a closed loop, and the size of the estimator.
    /// </summary>
    /// <remarks>
    /// This is the estimator used in the manufacturing-cell case study of Alves, "Hiding the Initial State"
    /// (companion <c>case_study_helpers.py</c>). <see cref="Total"/> and <see cref="NonSecret"/> are the minimum,
    /// over observations that some secret initial state can produce, of the number of initial states consistent
    /// with that observation and of how many of those are non-secret. <see cref="EstimatorStates"/> is the number
    /// of reachable estimator nodes.
    /// </remarks>
    public sealed class EstimateSnapshot
    {
        /// <summary>Initializes the snapshot.</summary>
        /// <param name="total">Minimum size of an estimate that still contains a secret initial state.</param>
        /// <param name="nonSecret">Minimum number of non-secret initials inside such an estimate.</param>
        /// <param name="estimatorStates">Number of reachable estimator nodes.</param>
        public EstimateSnapshot(int total, int nonSecret, int estimatorStates)
        {
            Total = total;
            NonSecret = nonSecret;
            EstimatorStates = estimatorStates;
        }

        /// <summary>Gets the minimum estimate size over observations producible by a secret initial state.</summary>
        public int Total { get; }

        /// <summary>Gets the minimum number of non-secret initials in such an estimate.</summary>
        public int NonSecret { get; }

        /// <summary>Gets the number of reachable nodes of the initial-state estimator.</summary>
        public int EstimatorStates { get; }
    }
}
