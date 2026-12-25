using System.Numerics;
#nullable enable

namespace UltraDES.Synchronization.Nfa
{
    /// <summary>Distances between the outputs of two labeled states.</summary>
    public enum StateMetricKind
    {
        /// <summary>Euclidean distance between cell centers.</summary>
        Euclidean,

        /// <summary>Maximum absolute coordinate difference between cell centers.</summary>
        LInfinity,

        /// <summary>Zero for equal observations and positive infinity otherwise.</summary>
        DiscreteObservation
    }

    /// <summary>Observation model, state sets and search limit for approximate opacity.</summary>
    public sealed class ApproximateOpacityOptions
    {
        /// <summary>Gets or sets the inclusive, nonnegative distance tolerance (default zero).</summary>
        public double Delta { get; set; }

        /// <summary>Gets or sets the built-in distance, Euclidean by default.</summary>
        public StateMetricKind Metric { get; set; } = StateMetricKind.Euclidean;

        /// <summary>Gets or sets a nonnegative distance overriding <see cref="Metric"/>.</summary>
        public Func<NfaStateInfo, NfaStateInfo, double>? CustomDistance { get; set; }

        /// <summary>Gets or sets whether each step must also match its visible event or absence thereof.</summary>
        public bool ObserveEvents { get; set; }

        /// <summary>Gets or sets whether both runs must avoid unsafe states, including at time zero.</summary>
        public bool AvoidUnsafe { get; set; } = true;

        /// <summary>Gets or sets whether each reset command may be followed by uncontrollable moves.</summary>
        public bool UseUncontrollableReachForWord { get; set; }

        /// <summary>Gets or sets the maximum number of distinct observer nodes stored across the checks.</summary>
        public int NodeBudget { get; set; } = 200_000;

        /// <summary>Gets or sets an override for the NFA's initial states.</summary>
        public BitSet? InitialStates { get; set; }

        /// <summary>Gets or sets an override for the NFA's secret states.</summary>
        public BitSet? SecretStates { get; set; }
    }

    /// <summary>Decision or budget cutoff from an approximate opacity check.</summary>
    public sealed class ApproximateOpacityResult
    {
        internal ApproximateOpacityResult(SearchStatus status, IReadOnlyList<int>? witness, int nodes, double delta)
        {
            Status = status;
            CounterexampleStates = witness;
            ExploredNodes = nodes;
            Delta = delta;
        }

        /// <summary>Gets whether opacity was proved.</summary>
        public bool IsOpaque => Status == SearchStatus.NotFound;

        /// <summary>Gets whether opacity was decided within the budget.</summary>
        public bool IsComplete => Status != SearchStatus.BudgetExceeded;

        /// <summary>Gets the counterexample search outcome; Found means opacity is violated.</summary>
        public SearchStatus Status { get; }

        /// <summary>Gets a shortest violating sequence of state indices, or null if none was found.</summary>
        public IReadOnlyList<int>? CounterexampleStates { get; }

        /// <summary>Gets the number of distinct observer nodes discovered, including the witness node.</summary>
        public int ExploredNodes { get; }

        /// <summary>Gets the distance tolerance used.</summary>
        public double Delta { get; }
    }

    /// <summary>Initial-state opacity after a word and along its entire execution.</summary>
    public sealed class DeltaIsoResetEnforcementResult
    {
        internal DeltaIsoResetEnforcementResult(BitSet secret, BitSet nonSecret,
            ApproximateOpacityResult post, ApproximateOpacityResult full)
        {
            ReachedFromSecret = secret;
            ReachedFromNonSecret = nonSecret;
            IsPostResetDeltaIso = post.IsOpaque;
            IsFullTrajectoryDeltaIso = full.IsOpaque;
            Status = full.Status;
            CounterexampleStates = full.CounterexampleStates;
            ExploredNodes = full.ExploredNodes;
            Delta = full.Delta;
        }

        /// <summary>Gets whether opacity holds when observation starts after the word.</summary>
        public bool IsPostResetDeltaIso { get; }

        /// <summary>Gets whether opacity holds when observation starts at the initial state.</summary>
        public bool IsFullTrajectoryDeltaIso { get; }

        /// <summary>Gets whether both properties were decided.</summary>
        public bool IsComplete => Status != SearchStatus.BudgetExceeded;

        /// <summary>Gets the counterexample search outcome; NotFound proves both properties.</summary>
        public SearchStatus Status { get; }

        /// <summary>Gets the word image of the secret initial states.</summary>
        public BitSet ReachedFromSecret { get; }

        /// <summary>Gets the word image of the non-secret initial states.</summary>
        public BitSet ReachedFromNonSecret { get; }

        /// <summary>Gets a violating post-reset sequence if available, otherwise a full witness or null.</summary>
        public IReadOnlyList<int>? CounterexampleStates { get; }

        /// <summary>Gets the total number of observer nodes discovered across both checks.</summary>
        public int ExploredNodes { get; }

        /// <summary>Gets the distance tolerance used.</summary>
        public double Delta { get; }
    }

    /// <summary>Exact finite-state observers for approximate opacity of labeled NFAs.</summary>
    /// <remarks>Output-only semantics follow Yin, Zamani and Liu (2021), doi:10.1109/TAC.2020.2998733.</remarks>
    public static class NfaApproximateOpacity
    {
        /// <summary>Computes a state distance. Geometric metrics require equally dimensioned cell centers.</summary>
        public static double ComputeStateDistance(NfaStateInfo a, NfaStateInfo b,
            StateMetricKind metric = StateMetricKind.Euclidean)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (b == null) throw new ArgumentNullException(nameof(b));
            if (metric == StateMetricKind.DiscreteObservation)
                return a.Observation == b.Observation ? 0 : double.PositiveInfinity;
            return CenterDistance(a.CellCenter, b.CellCenter, metric);
        }

        /// <summary>Checks whether every secret-origin run has a close non-secret-origin run.</summary>
        public static ApproximateOpacityResult CheckDeltaInitialStateOpacity(IndexedNfa nfa,
            ApproximateOpacityOptions? options = null, CancellationToken cancellationToken = default) =>
            new Observer(nfa, options ?? new ApproximateOpacityOptions(), cancellationToken).Check(current: false);

        /// <summary>Checks whether every run ending in a secret state has a close run ending outside the secret.</summary>
        public static ApproximateOpacityResult CheckDeltaCurrentStateOpacity(IndexedNfa nfa,
            ApproximateOpacityOptions? options = null, CancellationToken cancellationToken = default) =>
            new Observer(nfa, options ?? new ApproximateOpacityOptions(), cancellationToken).Check(current: true);

        /// <summary>Checks initial-state opacity both after a prescribed word and throughout its execution.</summary>
        /// <remarks>
        /// Both runs execute the prescribed letters together, then continue freely. With uncontrollable
        /// reach enabled, each command can be followed by zero or more uncontrollable steps; their state
        /// outputs are also compared. Only runs that can complete the word are tested.
        /// </remarks>
        public static DeltaIsoResetEnforcementResult VerifyDeltaIsoEnforcementByWord(IndexedNfa nfa,
            IReadOnlyList<int> word, ApproximateOpacityOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            if (word == null) throw new ArgumentNullException(nameof(word));
            return new Observer(nfa, options ?? new ApproximateOpacityOptions(), cancellationToken).Verify(word);
        }

        private static double CenterDistance(double[]? a, double[]? b, StateMetricKind metric)
        {
            if (metric != StateMetricKind.Euclidean && metric != StateMetricKind.LInfinity)
                throw new ArgumentOutOfRangeException(nameof(metric));
            if (a == null || b == null || a.Length != b.Length)
                throw new ArgumentException("Geometric distances require cell centers of equal dimension.");

            // Scale before squaring so that very small or very large coordinate differences survive.
            double scale = 0;
            for (var i = 0; i < a.Length; i++)
                scale = Math.Max(scale, Math.Abs(a[i] - b[i]));
            if (metric == StateMetricKind.LInfinity || scale == 0 || double.IsInfinity(scale)) return scale;
            double sum = 0;
            for (var i = 0; i < a.Length; i++)
            {
                var difference = (a[i] - b[i]) / scale;
                sum += difference * difference;
            }
            return scale * Math.Sqrt(sum);
        }


        private static (BigInteger Mantissa, int Exponent) ToExactDyadic(double value)
        {
            if (value == 0.0) return (BigInteger.Zero, 0);
            var bits = BitConverter.DoubleToInt64Bits(value);
            var negative = (bits & (1L << 63)) != 0;
            var rawExp = (int)((bits >> 52) & 0x7FFL);
            var frac = bits & ((1L << 52) - 1);
            BigInteger mantissa;
            int exponent;
            if (rawExp == 0)
            {
                mantissa = frac;
                exponent = -1074;
            }
            else
            {
                mantissa = (1L << 52) | frac;
                exponent = rawExp - 1075;
            }
            if (negative) mantissa = -mantissa;
            return (mantissa, exponent);
        }

        private static bool IsWithinCenterDistance(double[]? a, double[]? b, double delta, StateMetricKind metric)
        {
            if (metric != StateMetricKind.Euclidean && metric != StateMetricKind.LInfinity)
                throw new ArgumentOutOfRangeException(nameof(metric));
            if (a == null || b == null || a.Length != b.Length)
                throw new ArgumentException("Geometric distances require cell centers of equal dimension.");

            // Fast path with generous safety margin; fall back to exact IEEE-754 dyadic arithmetic near the boundary.
            var approx = CenterDistance(a, b, metric);
            if (double.IsNaN(approx)) return false;
            var margin = Math.Max(delta, approx) * 1e-12 + 1e-300;
            if (approx + margin < delta) return true;
            if (approx - margin > delta) return false;

            // Exact comparison over IEEE-754 finite doubles via common power-of-two scaling.
            for (var i = 0; i < a.Length; i++)
                if (double.IsNaN(a[i]) || double.IsNaN(b[i]) || double.IsInfinity(a[i]) || double.IsInfinity(b[i]))
                    return approx <= delta;

            var (dM, dE) = ToExactDyadic(delta);
            var minExp = dE;
            var aDyadic = new (BigInteger M, int E)[a.Length];
            var bDyadic = new (BigInteger M, int E)[b.Length];
            for (var i = 0; i < a.Length; i++)
            {
                aDyadic[i] = ToExactDyadic(a[i]);
                bDyadic[i] = ToExactDyadic(b[i]);
                if (aDyadic[i].E < minExp) minExp = aDyadic[i].E;
                if (bDyadic[i].E < minExp) minExp = bDyadic[i].E;
            }

            var scaledDelta = dM << (dE - minExp);
            if (metric == StateMetricKind.LInfinity)
            {
                for (var i = 0; i < a.Length; i++)
                {
                    var diff = BigInteger.Abs((aDyadic[i].M << (aDyadic[i].E - minExp)) -
                                              (bDyadic[i].M << (bDyadic[i].E - minExp)));
                    if (diff > scaledDelta) return false;
                }
                return true;
            }

            BigInteger sumSq = BigInteger.Zero;
            for (var i = 0; i < a.Length; i++)
            {
                var diff = (aDyadic[i].M << (aDyadic[i].E - minExp)) -
                           (bDyadic[i].M << (bDyadic[i].E - minExp));
                sumSq += diff * diff;
            }
            return sumSq <= scaledDelta * scaledDelta;
        }

        private sealed class Observer
        {
            private readonly IndexedNfa _nfa;
            private readonly CancellationToken _token;
            private readonly double _delta;
            private readonly int _budget;
            private readonly bool _observeEvents;
            private readonly bool _uncontrollableReach;
            private readonly BitSet _initial;
            private readonly BitSet _secret;
            private readonly BitSet[] _neighbors;
            private readonly Dictionary<int, List<int>>[] _edges;
            private int _nodes;

            internal Observer(IndexedNfa nfa, ApproximateOpacityOptions options, CancellationToken token)
            {
                _nfa = nfa ?? throw new ArgumentNullException(nameof(nfa));
                _token = token;
                token.ThrowIfCancellationRequested();
                _delta = options.Delta;
                _budget = options.NodeBudget;
                _observeEvents = options.ObserveEvents;
                _uncontrollableReach = options.UseUncontrollableReachForWord;
                if (double.IsNaN(_delta) || _delta < 0 || double.IsInfinity(_delta))
                    throw new ArgumentOutOfRangeException(nameof(options), "Delta must be finite and nonnegative.");
                if (_budget < 0) throw new ArgumentOutOfRangeException(nameof(options), "Node budget cannot be negative.");
                var initial = options.InitialStates ?? nfa.InitialStates;
                _secret = options.SecretStates ?? nfa.SecretStates;
                if (initial.Capacity != nfa.StateCount || _secret.Capacity != nfa.StateCount)
                    throw new ArgumentException("State set capacities must equal the state count.", nameof(options));

                var allowed = options.AvoidUnsafe ? Filter(nfa.AllStates, q => !nfa.UnsafeStates.Contains(q)) : nfa.AllStates;
                _initial = Filter(initial, allowed.Contains);
                _neighbors = BuildNeighborhoods(allowed.ToList(), options.Metric, options.CustomDistance);
                _edges = new Dictionary<int, List<int>>[nfa.StateCount];
                for (var q = 0; q < nfa.StateCount; q++) _edges[q] = new Dictionary<int, List<int>>();
                foreach (var (source, ev, target) in nfa.Transitions())
                {
                    token.ThrowIfCancellationRequested();
                    if (!allowed.Contains(source) || !allowed.Contains(target)) continue;
                    if (!_edges[source].TryGetValue(ev, out var targets))
                        _edges[source].Add(ev, targets = new List<int>());
                    targets.Add(target);
                }
            }

            private static BitSet Filter(BitSet set, Func<int, bool> keep) =>
                BitSet.FromIndices(set.Capacity, set.ToList().Where(keep));

            private BitSet[] BuildNeighborhoods(List<int> states, StateMetricKind metric,
                Func<NfaStateInfo, NfaStateInfo, double>? distance)
            {
                var masks = new BitSet[_nfa.StateCount];
                var builder = new BitSet.Builder(_nfa.StateCount);
                // CellCenter returns a defensive copy. Read it once per state, not per pair, and use exact boundary checks.
                if (distance == null && metric != StateMetricKind.DiscreteObservation)
                {
                    var centers = new double[]?[_nfa.StateCount];
                    foreach (var q in states) centers[q] = _nfa.States[q].CellCenter;
                    foreach (var q in states)
                    {
                        builder.Clear();
                        foreach (var r in states)
                        {
                            _token.ThrowIfCancellationRequested();
                            if (IsWithinCenterDistance(centers[q], centers[r], _delta, metric)) builder.Add(r);
                        }
                        masks[q] = builder.ToSet();
                    }
                    return masks;
                }
                distance ??= (a, b) => ComputeStateDistance(a, b, metric);
                foreach (var q in states)
                {
                    builder.Clear();
                    foreach (var r in states)
                    {
                        _token.ThrowIfCancellationRequested();
                        var d = distance(_nfa.States[q], _nfa.States[r]);
                        if (double.IsNaN(d) || d < 0)
                            throw new ArgumentException("Distances must be nonnegative numbers.", nameof(distance));
                        if (d <= _delta) builder.Add(r);
                    }
                    masks[q] = builder.ToSet();
                }
                return masks;
            }

            internal ApproximateOpacityResult Check(bool current) => current
                ? Search(_initial, _initial, Array.Empty<int>(), current: true)
                : Search(Filter(_initial, _secret.Contains), Filter(_initial, q => !_secret.Contains(q)), Array.Empty<int>());

            internal DeltaIsoResetEnforcementResult Verify(IReadOnlyList<int> word)
            {
                var secret = Filter(_initial, _secret.Contains);
                var nonSecret = Filter(_initial, q => !_secret.Contains(q));
                var fromSecret = secret;
                var fromNonSecret = nonSecret;
                foreach (var ev in word)
                {
                    _token.ThrowIfCancellationRequested();
                    if ((uint)ev >= (uint)_nfa.EventCount) throw new ArgumentOutOfRangeException(nameof(word));
                    fromSecret = ApplyLetter(fromSecret, ev);
                    fromNonSecret = ApplyLetter(fromNonSecret, ev);
                }

                // Reached sets may overlap: secrecy here describes the origin, not the endpoint.
                var post = Search(fromSecret, fromNonSecret, Array.Empty<int>());
                // Forgetting the prefix only adds alternatives. A post-reset violation refutes both checks.
                var full = post.IsOpaque && word.Count != 0 && fromSecret.Count != 0
                    ? Search(secret, nonSecret, word) : post;
                return new DeltaIsoResetEnforcementResult(fromSecret, fromNonSecret, post, full);
            }

            private BitSet ApplyLetter(BitSet states, int ev)
            {
                var image = Post(states, ev);
                if (!_uncontrollableReach) return image;

                // Use the safe subgraph throughout the closure, not just at its endpoints.
                var reached = new HashSet<int>(image.ToList());
                var pending = new Queue<int>(reached);
                while (pending.Count != 0)
                {
                    _token.ThrowIfCancellationRequested();
                    foreach (var (e, targets) in _edges[pending.Dequeue()])
                    {
                        if (_nfa.Events[e].IsControllable) continue;
                        foreach (var target in targets)
                            if (reached.Add(target)) pending.Enqueue(target);
                    }
                }
                return BitSet.FromIndices(_nfa.StateCount, reached);
            }

            // A null event denotes an unlabeled step: any event in output-only mode, hidden events otherwise.
            private BitSet Post(BitSet states, int? exactEvent, bool uncontrollableOnly = false)
            {
                var result = new BitSet.Builder(_nfa.StateCount);
                foreach (var state in states.ToList())
                {
                    _token.ThrowIfCancellationRequested();
                    if (exactEvent.HasValue)
                    {
                        if (_edges[state].TryGetValue(exactEvent.Value, out var matches))
                            foreach (var target in matches) result.Add(target);
                        continue;
                    }
                    foreach (var (ev, targets) in _edges[state])
                    {
                        if (_observeEvents && _nfa.Events[ev].IsObservable) continue;
                        if (uncontrollableOnly && _nfa.Events[ev].IsControllable) continue;
                        foreach (var target in targets) result.Add(target);
                    }
                }
                return result.ToSet();
            }

            private ApproximateOpacityResult Search(BitSet starts, BitSet alternatives, IReadOnlyList<int> word,
                bool current = false)
            {
                // The list is both a FIFO and a compact parent map. Once the word is consumed,
                // position stays fixed and the observer key reduces to (actual state, estimate).
                var queue = new List<(int State, BitSet Estimate, int Position, int Parent)>();
                var seen = new HashSet<(int, BitSet, int)>();

                ApproximateOpacityResult? Visit(int state, BitSet candidates, int position, int parent)
                {
                    _token.ThrowIfCancellationRequested();
                    var estimate = Filter(candidates, _neighbors[state].Contains);
                    if (!seen.Add((state, estimate, position))) return null;
                    if (_nodes >= _budget)
                        return new ApproximateOpacityResult(SearchStatus.BudgetExceeded, null, _nodes, _delta);
                    _nodes++;
                    queue.Add((state, estimate, position, parent));

                    // A partial run that cannot finish the prescribed word is not a counterexample.
                    if (position < word.Count) return null;
                    var violation = current ? _secret.Contains(state) && estimate.IsSubsetOf(_secret) : estimate.Count == 0;
                    if (!violation) return null;

                    var path = new List<int> { state };
                    for (var i = parent; i >= 0; i = queue[i].Parent) path.Add(queue[i].State);
                    path.Reverse();
                    return new ApproximateOpacityResult(SearchStatus.Found, path.AsReadOnly(), _nodes, _delta);
                }

                foreach (var state in starts.ToList())
                {
                    var result = Visit(state, alternatives, 0, -1);
                    if (result != null) return result;
                }

                for (var i = 0; i < queue.Count; i++)
                {
                    _token.ThrowIfCancellationRequested();
                    var (state, estimate, position, _) = queue[i];
                    var forcing = position < word.Count;
                    if (forcing)
                    {
                        var command = word[position];
                        if (_edges[state].TryGetValue(command, out var outcomes))
                        {
                            var image = Post(estimate, command);
                            foreach (var target in outcomes)
                            {
                                var result = Visit(target, image, position + 1, i);
                                if (result != null) return result;
                            }
                        }
                        if (!_uncontrollableReach || position == 0) continue;
                    }

                    // Intervening uncontrollable moves do not consume the next prescribed letter.
                    // After the final letter every continuation is admissible.
                    BitSet? unlabeled = null;
                    foreach (var (ev, targets) in _edges[state])
                    {
                        if (forcing && _nfa.Events[ev].IsControllable) continue;
                        var image = _observeEvents && _nfa.Events[ev].IsObservable
                            ? Post(estimate, ev)
                            : unlabeled ??= Post(estimate, null, uncontrollableOnly: forcing);
                        foreach (var target in targets)
                        {
                            var result = Visit(target, image, position, i);
                            if (result != null) return result;
                        }
                    }
                }
                return new ApproximateOpacityResult(SearchStatus.NotFound, null, _nodes, _delta);
            }
        }
    }
}
