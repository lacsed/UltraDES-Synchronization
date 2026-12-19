using UltraDES;

namespace UltraDES.Synchronization
{
    /// <summary>
    /// Eppstein's interval automaton: a shortest reset of a monotonic automaton by breadth-first search
    /// on cyclic intervals.
    /// </summary>
    internal static class MonotonicReset
    {
        public static bool IsMonotonic(
            IndexedAutomaton indexed,
            IReadOnlyList<int> alphabet,
            IReadOnlyList<int> cycle,
            Func<AbstractState, AbstractEvent, bool> enabled)
        {
            var n = cycle.Count;
            if (n == 0 || n != indexed.StateCount) return false;
            var posOf = new int[n];
            for (var i = 0; i < n; i++)
                posOf[cycle[i]] = i;

            foreach (var ev in alphabet)
            {
                if (ev < 0) return false;
                var image = new int[n];
                for (var p = 0; p < n; p++)
                {
                    var state = cycle[p];
                    if (!indexed.IsDefined(state, ev, enabled)) return false;
                    image[p] = posOf[indexed.Delta(state, ev)];
                }

                if (!OrientationPreserving(image)) return false;
            }

            return true;
        }

        public static IReadOnlyList<int> ShortestWord(
            IndexedAutomaton indexed,
            IReadOnlyList<int> alphabet,
            IReadOnlyList<int> cycle,
            IReadOnlyList<int> startStates,
            Func<AbstractState, AbstractEvent, bool> enabled,
            CancellationToken cancellationToken)
        {
            var n = cycle.Count;
            if (!IsMonotonic(indexed, alphabet, cycle, enabled)) return null;
            if (startStates.Count <= 1) return Array.Empty<int>();

            var posOf = new int[n];
            for (var i = 0; i < n; i++)
                posOf[cycle[i]] = i;
            var preimage = Preimages(indexed, alphabet, cycle, posOf, enabled);

            var parent = new int[n * n];
            var letter = new int[n * n];
            for (var i = 0; i < parent.Length; i++)
                parent[i] = -2;
            var queue = new Queue<int>();
            foreach (var code in MinimalIntervals(posOf, startStates, n))
            {
                if (parent[code] != -2) continue;
                parent[code] = -1;
                letter[code] = -1;
                queue.Enqueue(code);
            }

            while (queue.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var code = queue.Dequeue();
                var start = code / n;
                var end = code % n;
                if (start == end)
                    return Reconstruct(letter, parent, code);

                foreach (var ev in alphabet)
                {
                    if (ev < 0) continue;
                    var next = Image(preimage, ev, alphabet, start, end, n, indexed, cycle, posOf, enabled);
                    if (next < 0 || parent[next] != -2) continue;
                    parent[next] = code;
                    letter[next] = ev;
                    queue.Enqueue(next);
                }
            }

            return null;
        }

        public static List<int> CycleOf(IndexedAutomaton indexed, IReadOnlyList<AbstractState> order)
        {
            if (order == null)
            {
                var natural = new List<int>(indexed.StateCount);
                for (var i = 0; i < indexed.StateCount; i++)
                    natural.Add(i);
                return natural;
            }

            var cycle = new List<int>(order.Count);
            var seen = new HashSet<int>();
            foreach (var state in order)
            {
                var index = indexed.IndexOf(state);
                if (!seen.Add(index))
                    throw new ArgumentException("The cyclic order repeats a state.", nameof(order));
                cycle.Add(index);
            }

            if (cycle.Count != indexed.StateCount)
                throw new ArgumentException("The cyclic order does not list every state.", nameof(order));
            return cycle;
        }

        private static bool OrientationPreserving(int[] image)
        {
            var n = image.Length;
            var seq = new List<int>(n);
            for (var i = 0; i < n; i++)
            {
                if (seq.Count == 0 || seq[seq.Count - 1] != image[i])
                    seq.Add(image[i]);
            }

            if (seq.Count > 1 && seq[0] == seq[seq.Count - 1])
                seq.RemoveAt(seq.Count - 1);
            if (seq.Count <= 1) return true;
            var seen = new HashSet<int>();
            foreach (var value in seq)
            {
                if (!seen.Add(value)) return false;
            }

            var sum = 0;
            for (var i = 0; i < seq.Count - 1; i++)
            {
                var step = (seq[i + 1] - seq[i] + n) % n;
                if (step == 0) return false;
                sum += step;
            }

            return sum < n;
        }

        private static int[][] Preimages(
            IndexedAutomaton indexed,
            IReadOnlyList<int> alphabet,
            IReadOnlyList<int> cycle,
            int[] posOf,
            Func<AbstractState, AbstractEvent, bool> enabled)
        {
            var n = cycle.Count;
            var preimage = new int[alphabet.Count][];
            for (var e = 0; e < alphabet.Count; e++)
            {
                var ev = alphabet[e];
                var buckets = new List<int>[n];
                for (var s = 0; s < n; s++)
                    buckets[s] = new List<int>();
                for (var p = 0; p < n; p++)
                {
                    var state = cycle[p];
                    if (!indexed.IsDefined(state, ev, enabled)) continue;
                    buckets[posOf[indexed.Delta(state, ev)]].Add(p);
                }

                preimage[e] = new int[n * 2];
                for (var s = 0; s < n; s++)
                {
                    if (!TryArc(buckets[s], n, out var start, out var end))
                    {
                        preimage[e][(s * 2)] = -1;
                        preimage[e][(s * 2) + 1] = -1;
                    }
                    else
                    {
                        preimage[e][(s * 2)] = start;
                        preimage[e][(s * 2) + 1] = end;
                    }
                }
            }

            return preimage;
        }

        private static bool TryArc(List<int> positions, int n, out int start, out int end)
        {
            start = -1;
            end = -1;
            if (positions.Count == 0) return false;
            if (positions.Count == n)
            {
                start = 0;
                end = n - 1;
                return true;
            }

            positions.Sort();
            var bestGap = -1;
            var bestAt = 0;
            for (var i = 0; i < positions.Count; i++)
            {
                var next = positions[(i + 1) % positions.Count];
                var gap = (next - positions[i] + n) % n;
                if (gap > bestGap)
                {
                    bestGap = gap;
                    bestAt = i;
                }
            }

            for (var i = 0; i < positions.Count; i++)
            {
                if (i == bestAt) continue;
                var next = positions[(i + 1) % positions.Count];
                if ((next - positions[i] + n) % n != 1) return false;
            }

            start = positions[(bestAt + 1) % positions.Count];
            end = positions[bestAt];
            return true;
        }

        private static List<int> MinimalIntervals(int[] posOf, IReadOnlyList<int> states, int n)
        {
            var pos = new List<int>(states.Count);
            foreach (var state in states)
                pos.Add(posOf[state]);
            pos.Sort();
            var codes = new List<int>();
            if (pos.Count == n)
            {
                for (var i = 0; i < n; i++)
                    codes.Add((i * n) + ((i + n - 1) % n));
                return codes;
            }

            var bestGap = -1;
            for (var i = 0; i < pos.Count; i++)
            {
                var next = pos[(i + 1) % pos.Count];
                var gap = (next - pos[i] + n) % n;
                if (gap > bestGap) bestGap = gap;
            }

            for (var i = 0; i < pos.Count; i++)
            {
                var next = pos[(i + 1) % pos.Count];
                var gap = (next - pos[i] + n) % n;
                if (gap != bestGap) continue;
                var start = next;
                var end = pos[i];
                codes.Add((start * n) + end);
            }

            return codes;
        }

        private static int Image(
            int[][] preimage,
            int ev,
            IReadOnlyList<int> alphabet,
            int start,
            int end,
            int n,
            IndexedAutomaton indexed,
            IReadOnlyList<int> cycle,
            int[] posOf,
            Func<AbstractState, AbstractEvent, bool> enabled)
        {
            if (!indexed.IsDefined(cycle[start], ev, enabled) || !indexed.IsDefined(cycle[end], ev, enabled))
                return -1;
            var di = posOf[indexed.Delta(cycle[start], ev)];
            var dj = posOf[indexed.Delta(cycle[end], ev)];
            if (di != dj)
                return (di * n) + dj;

            var slot = -1;
            for (var i = 0; i < alphabet.Count; i++)
            {
                if (alphabet[i] == ev)
                {
                    slot = i;
                    break;
                }
            }

            if (slot < 0) return -1;
            var arcStart = preimage[slot][(di * 2)];
            var arcEnd = preimage[slot][(di * 2) + 1];
            if (arcStart < 0) return -1;
            if (!Contains(arcStart, arcEnd, start, end, n)) return -1;
            return (di * n) + di;
        }

        private static bool Contains(int outerStart, int outerEnd, int innerStart, int innerEnd, int n)
        {
            var outer = Length(outerStart, outerEnd, n);
            if (outer == n) return true;
            var a0 = (innerStart - outerStart + n) % n;
            var a1 = (innerEnd - outerStart + n) % n;
            return a0 < outer && a1 < outer && a0 <= a1;
        }

        private static int Length(int start, int end, int n)
        {
            if (start <= end) return end - start + 1;
            return n - start + end + 1;
        }

        private static int[] Reconstruct(int[] letter, int[] parent, int code)
        {
            var reversed = new List<int>();
            while (parent[code] != -1)
            {
                reversed.Add(letter[code]);
                code = parent[code];
            }

            reversed.Reverse();
            return reversed.ToArray();
        }
    }
}
