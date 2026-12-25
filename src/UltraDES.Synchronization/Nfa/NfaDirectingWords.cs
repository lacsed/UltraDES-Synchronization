#nullable enable

namespace UltraDES.Synchronization.Nfa
{
    /// <summary>Specifies the required relationship between the images of the starting states.</summary>
    /// <remarks>
    /// On complete NFAs the standard conditions form a strict hierarchy: D1 implies D2, and D2 implies D3.
    /// See Imreh and Steinby, “Directable nondeterministic automata”, Acta Cybernetica 14(1):105–115 (1999).
    /// </remarks>
    public enum DirectingMode
    {
        /// <summary>Strong: every start has the same singleton image {c}, unless a target set is specified.</summary>
        D1,

        /// <summary>Uniform: all images are equal and nonempty.</summary>
        D2,

        /// <summary>Weak: the intersection of all starting-state images is nonempty.</summary>
        D3
    }

    /// <summary>Restrictions and search limits for NFA directing words.</summary>
    public sealed class NfaDirectingSearchOptions
    {
        /// <summary>Gets or sets the maximum number of distinct nodes, including the root and goal.</summary>
        public int NodeBudget { get; set; } = 200_000;

        /// <summary>Gets or sets the inclusive word length limit, or null for no limit.</summary>
        public int? MaxLength { get; set; }

        /// <summary>Gets or sets whether every active state must enable each chosen event.</summary>
        public bool Careful { get; set; }

        /// <summary>Gets or sets whether to reject a step if any outcome is unsafe.</summary>
        public bool AvoidUnsafe { get; set; } = true;

        /// <summary>Gets or sets whether only controllable events may occur in the word.</summary>
        public bool ControllableEventsOnly { get; set; }

        /// <summary>Gets or sets whether to take reflexive uncontrollable closure initially and after each event.</summary>
        /// <remarks>Careful controllable commands must have safe closures even if unsafe avoidance is disabled.</remarks>
        public bool UseUncontrollableReach { get; set; }

        /// <summary>Gets or sets the starts, defaulting to initial states or, if none, all safe states.</summary>
        public BitSet? StartStates { get; set; }

        /// <summary>Gets or sets a target set for D1 only, replacing the singleton goal.</summary>
        /// <remarks>Each start must have a nonempty image contained in the target. The images may differ.</remarks>
        public BitSet? TargetStates { get; set; }
    }

    /// <summary>Outcome of a shortest directing word search.</summary>
    public sealed class NfaDirectingResult
    {
        internal NfaDirectingResult(IndexedNfa nfa, DirectingMode mode, SearchStatus status,
            int[] word, BitSet finalSubset, int exploredNodes)
        {
            Mode = mode;
            Status = status;
            Word = Array.AsReadOnly(word);
            WordNames = Array.AsReadOnly(Array.ConvertAll(word, e => nfa.Events[e].Name));
            FinalSubset = finalSubset;
            ExploredNodes = exploredNodes;
        }

        /// <summary>Gets the directing condition tested.</summary>
        public DirectingMode Mode { get; }

        /// <summary>Gets the outcome within the specified length limit.</summary>
        public SearchStatus Status { get; }

        /// <summary>Gets the shortest word as event indices, or an empty list on failure.</summary>
        public IReadOnlyList<int> Word { get; }

        /// <summary>Gets the corresponding event names in word order.</summary>
        public IReadOnlyList<string> WordNames { get; }

        /// <summary>Gets the union of the final images, or the empty set on failure.</summary>
        public BitSet FinalSubset { get; }

        /// <summary>Gets the number of distinct nodes admitted to the search, including the goal.</summary>
        public int ExploredNodes { get; }

        /// <summary>Gets whether a directing word was found, possibly the empty word.</summary>
        public bool Found => Status == SearchStatus.Found;
    }

    /// <summary>Exact breadth-first searches and word verification for indexed NFAs.</summary>
    public static class NfaDirectingWords
    {
        /// <summary>Finds a shortest directing word, breaking ties by event index.</summary>
        /// <remarks>
        /// Every start must retain a path throughout the word. An empty start set has no witness.
        /// Careful D1 and D1 with total transitions on the reachable states track only the union of images.
        /// Otherwise the search tracks a separate image for each start.
        /// </remarks>
        public static NfaDirectingResult ShortestDirectingWord(this IndexedNfa nfa, DirectingMode mode,
            NfaDirectingSearchOptions? options = null, CancellationToken cancellationToken = default)
        {
            options ??= new NfaDirectingSearchOptions();
            Validate(nfa, mode, options);
            cancellationToken.ThrowIfCancellationRequested();

            var nodes = new List<(BitSet[] Images, int Parent, int Event, int Depth)>();
            NfaDirectingResult Failure(SearchStatus status) => new NfaDirectingResult(nfa, mode, status,
                Array.Empty<int>(), BitSet.FromIndices(nfa.StateCount, Array.Empty<int>()), nodes.Count);

            if (options.NodeBudget == 0) return Failure(SearchStatus.BudgetExceeded);
            var alphabet = options.ControllableEventsOnly ? nfa.ControllableEvents : Enumerable.Range(0, nfa.EventCount).ToArray();
            var root = InitialImages(nfa, mode, options, alphabet, cancellationToken);
            if (root == null) return Failure(SearchStatus.NotFound);
            nodes.Add((root, -1, -1, 0));
            if (IsGoal(root, mode, options)) return Success();

            var seen = new HashSet<BitSet[]>(new ImageComparer()) { root };
            // Appending in discovery order makes the parent table itself a FIFO queue.
            for (var i = 0; i < nodes.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var node = nodes[i];
                if (node.Depth == options.MaxLength) break;
                foreach (var ev in alphabet)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var next = Step(nfa, node.Images, ev, options, cancellationToken);
                    if (next == null || !seen.Add(next)) continue;
                    if (nodes.Count == options.NodeBudget) return Failure(SearchStatus.BudgetExceeded);
                    nodes.Add((next, i, ev, node.Depth + 1));
                    if (IsGoal(next, mode, options)) return Success();
                }
            }
            return Failure(SearchStatus.NotFound);

            NfaDirectingResult Success()
            {
                var goal = nodes[nodes.Count - 1];
                var word = new int[goal.Depth];
                for (var node = goal; node.Parent >= 0; node = nodes[node.Parent])
                    word[node.Depth - 1] = node.Event;
                var union = goal.Images.Length == 1 ? goal.Images[0] :
                    BitSet.FromIndices(nfa.StateCount, goal.Images.SelectMany(image => image.ToList()));
                return new NfaDirectingResult(nfa, mode, SearchStatus.Found, word, union, nodes.Count);
            }
        }

        /// <summary>Finds a shortest word mapping every start to the same singleton or into the specified target set.</summary>
        public static NfaDirectingResult ShortestD1Word(this IndexedNfa nfa, NfaDirectingSearchOptions? options = null,
            CancellationToken cancellationToken = default) => nfa.ShortestDirectingWord(DirectingMode.D1, options, cancellationToken);

        /// <summary>Finds a shortest word giving all starting states identical nonempty images.</summary>
        public static NfaDirectingResult ShortestD2Word(this IndexedNfa nfa, NfaDirectingSearchOptions? options = null,
            CancellationToken cancellationToken = default) => nfa.ShortestDirectingWord(DirectingMode.D2, options, cancellationToken);

        /// <summary>Finds a shortest word giving all starting states at least one common successor.</summary>
        public static NfaDirectingResult ShortestD3Word(this IndexedNfa nfa, NfaDirectingSearchOptions? options = null,
            CancellationToken cancellationToken = default) => nfa.ShortestDirectingWord(DirectingMode.D3, options, cancellationToken);

        /// <summary>Tests whether a reset or target word exists within the length limit.</summary>
        /// <exception cref="SynchronizationBudgetException">The node budget prevented a decision.</exception>
        public static bool IsD1Directable(this IndexedNfa nfa, NfaDirectingSearchOptions? options = null,
            CancellationToken cancellationToken = default) => Decided(nfa.ShortestD1Word(options, cancellationToken));

        /// <summary>Tests whether a uniformly directing word exists within the length limit.</summary>
        /// <exception cref="SynchronizationBudgetException">The node budget prevented a decision.</exception>
        public static bool IsD2Directable(this IndexedNfa nfa, NfaDirectingSearchOptions? options = null,
            CancellationToken cancellationToken = default) => Decided(nfa.ShortestD2Word(options, cancellationToken));

        /// <summary>Tests whether a word gives all starts a common successor within the length limit.</summary>
        /// <exception cref="SynchronizationBudgetException">The node budget prevented a decision.</exception>
        public static bool IsD3Directable(this IndexedNfa nfa, NfaDirectingSearchOptions? options = null,
            CancellationToken cancellationToken = default) => Decided(nfa.ShortestD3Word(options, cancellationToken));

        private static bool Decided(NfaDirectingResult result)
        {
            if (result.Status == SearchStatus.BudgetExceeded)
                throw new SynchronizationBudgetException(result.ExploredNodes + 1, result.ExploredNodes);
            return result.Found;
        }

        /// <summary>Checks a supplied word against the directing condition and restrictions without searching.</summary>
        /// <remarks>Invalid or disallowed letters fail verification. The node budget does not apply.</remarks>
        public static bool VerifyDirectingWord(this IndexedNfa nfa, DirectingMode mode, IReadOnlyList<int> word,
            NfaDirectingSearchOptions? options = null)
        {
            if (word == null) throw new ArgumentNullException(nameof(word));
            options ??= new NfaDirectingSearchOptions();
            Validate(nfa, mode, options);
            if (word.Count > options.MaxLength) return false;
            foreach (var ev in word)
                if ((uint)ev >= (uint)nfa.EventCount || (options.ControllableEventsOnly && !nfa.Events[ev].IsControllable))
                    return false;

            var images = InitialImages(nfa, mode, options, word, default);
            if (images == null) return false;
            foreach (var ev in word)
            {
                images = Step(nfa, images, ev, options, default);
                if (images == null) return false;
            }
            return IsGoal(images, mode, options);
        }

        private static void Validate(IndexedNfa nfa, DirectingMode mode, NfaDirectingSearchOptions options)
        {
            if (nfa == null) throw new ArgumentNullException(nameof(nfa));
            if (mode < DirectingMode.D1 || mode > DirectingMode.D3) throw new ArgumentOutOfRangeException(nameof(mode));
            if (options.NodeBudget < 0) throw new ArgumentOutOfRangeException(nameof(options.NodeBudget));
            if (options.MaxLength < 0) throw new ArgumentOutOfRangeException(nameof(options.MaxLength));
            if (options.StartStates != null && options.StartStates.Capacity != nfa.StateCount)
                throw new ArgumentException("Start set capacity must equal the state count.", nameof(options.StartStates));
            if (options.TargetStates != null && options.TargetStates.Capacity != nfa.StateCount)
                throw new ArgumentException("Target set capacity must equal the state count.", nameof(options.TargetStates));
        }

        private static bool IsTotalOnReachableStates(IndexedNfa nfa, BitSet starts, IReadOnlyList<int> events,
            bool useUncontrollableReach, CancellationToken token)
        {
            if (starts.Count == nfa.StateCount)
            {
                foreach (var ev in events)
                {
                    token.ThrowIfCancellationRequested();
                    if (!nfa.IsDefinedOnAll(starts, ev)) return false;
                }
                return true;
            }

            // Closure moves can introduce active states but need not themselves be enabled everywhere.
            var closureEvents = useUncontrollableReach ? nfa.UncontrollableEvents : Array.Empty<int>();
            var reached = new HashSet<int>(starts.ToList());
            var pending = new Queue<int>(reached);
            while (pending.Count != 0)
            {
                token.ThrowIfCancellationRequested();
                var state = pending.Dequeue();
                foreach (var ev in events)
                {
                    var targets = nfa.GetTargets(state, ev);
                    if (targets.Count == 0) return false;
                    foreach (var target in targets)
                        if (reached.Add(target)) pending.Enqueue(target);
                }
                foreach (var ev in closureEvents)
                    foreach (var target in nfa.GetTargets(state, ev))
                        if (reached.Add(target)) pending.Enqueue(target);
            }
            return true;
        }

        private static BitSet[]? InitialImages(IndexedNfa nfa, DirectingMode mode, NfaDirectingSearchOptions options,
            IReadOnlyList<int> events, CancellationToken token)
        {
            var starts = options.StartStates ?? (nfa.InitialStates.Count != 0 ? nfa.InitialStates :
                BitSet.FromIndices(nfa.StateCount, nfa.States.Where(s => !s.IsUnsafe).Select(s => s.Index)));
            if (starts.Count == 0) return null;
            // Unsafe starts are rejected even when uncontrollable closure is disabled.
            // The empty word is otherwise accepted when those starts already satisfy the goal.
            if (IsUnsafe(nfa, starts, options)) return null;

            // A later partial step can lose a start, even when two prefixes have the same union.
            if (mode == DirectingMode.D1 && (options.Careful || starts.Count == 1 ||
                IsTotalOnReachableStates(nfa, starts, events, options.UseUncontrollableReach, token)))
            {
                var initial = options.UseUncontrollableReach ? nfa.UncontrollableReach(starts) : starts;
                if (options.UseUncontrollableReach && IsUnsafe(nfa, initial, options)) return null;
                return new[] { initial };
            }

            var images = new BitSet[starts.Count];
            var index = 0;
            foreach (var state in starts.ToList())
            {
                token.ThrowIfCancellationRequested();
                var image = BitSet.FromIndices(nfa.StateCount, new[] { state });
                if (options.UseUncontrollableReach)
                {
                    image = nfa.UncontrollableReach(image);
                    if (IsUnsafe(nfa, image, options)) return null;
                }
                images[index++] = image;
            }
            return images;
        }

        private static BitSet[]? Step(IndexedNfa nfa, BitSet[] images, int ev, NfaDirectingSearchOptions options,
            CancellationToken token)
        {
            var next = new BitSet[images.Length];
            for (var i = 0; i < images.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                if (options.Careful && !nfa.IsDefinedOnAll(images[i], ev)) return null;
                var image = nfa.Image(images[i], ev);
                // No continuation can restore a path from a lost start.
                if (image.Count == 0) return null;
                if (options.UseUncontrollableReach) image = nfa.UncontrollableReach(image);
                if (IsUnsafe(nfa, image, options)) return null;
                next[i] = image;
            }
            return next;
        }

        private static bool IsUnsafe(IndexedNfa nfa, BitSet image, NfaDirectingSearchOptions options) =>
            (options.AvoidUnsafe || (options.Careful && options.ControllableEventsOnly && options.UseUncontrollableReach)) &&
            nfa.UnsafeStates.Count != 0 && image.UnionCount(nfa.UnsafeStates) < image.Count + nfa.UnsafeStates.Count;

        private static bool IsGoal(BitSet[] images, DirectingMode mode, NfaDirectingSearchOptions options)
        {
            // All components are nonempty by construction.
            if (mode == DirectingMode.D3)
            {
                var smallest = images[0];
                foreach (var image in images)
                    if (image.Count < smallest.Count) smallest = image;
                foreach (var state in smallest.ToList())
                    if (images.All(image => image.Contains(state))) return true;
                return false;
            }
            if (mode == DirectingMode.D1)
            {
                if (options.TargetStates != null) return images.All(image => image.IsSubsetOf(options.TargetStates));
                if (images[0].Count != 1) return false;
            }
            for (var i = 1; i < images.Length; i++)
                if (!images[0].Equals(images[i])) return false;
            return true;
        }

        private sealed class ImageComparer : IEqualityComparer<BitSet[]>
        {
            /// <inheritdoc/>
            public bool Equals(BitSet[]? x, BitSet[]? y) =>
                ReferenceEquals(x, y) || (x != null && y != null && x.SequenceEqual(y));

            /// <inheritdoc/>
            public int GetHashCode(BitSet[] images)
            {
                var hash = new HashCode();
                foreach (var image in images) hash.Add(image);
                return hash.ToHashCode();
            }
        }
    }
}
