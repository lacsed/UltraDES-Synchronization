using UltraDES;

namespace UltraDES.Synchronization
{
    // Shared by exact and width-limited searches. Only the caller updates the parent maps.
    internal sealed class ResetFrontier
    {
        private readonly IndexedAutomaton _indexed;
        private readonly List<int> _alphabet;
        private readonly Func<AbstractState, AbstractEvent, bool> _enabled;
        private readonly CancellationToken _token;
        private readonly bool _parallel;
        private readonly BitSet _into;
        private readonly bool _singleton;

        internal ResetFrontier(IndexedAutomaton indexed, ResetQuery query, CancellationToken token)
        {
            if (!query.Singleton && query.Into == null)
                throw new ArgumentException("A word into a subset needs ResetQuery.Into.", nameof(query));

            _indexed = indexed;
            _token = token;
            _enabled = query.Enabled;
            _parallel = query.ParallelExpansion && _enabled == null;
            _alphabet = Alphabet(indexed, query);
            Source = query.From == null ? indexed.AllStates() : indexed.SetOf(query.From);
            _into = query.Into == null ? null : indexed.SetOf(query.Into);
            _singleton = query.Singleton;
            token.ThrowIfCancellationRequested();
        }

        internal BitSet Source { get; }

        internal static List<int> Alphabet(IndexedAutomaton indexed, ResetQuery query) =>
            (query.Alphabet ?? indexed.Events).Select(indexed.EventIndex).Where(ev => ev >= 0).ToList();

        internal bool Goal(BitSet set) => set.Count > 0 && (!_singleton || set.Count == 1) &&
            (_into == null || set.IsSubsetOf(_into));

        internal IEnumerable<BitSet> Targets()
        {
            if (!_singleton)
            {
                if (_into.Count > 0) yield return _into;
                yield break;
            }

            for (var i = 0; i < _indexed.StateCount; i++)
                if (_into == null || _into.Contains(i))
                    yield return BitSet.FromIndices(_indexed.StateCount, new[] { i });
        }

        internal IEnumerable<(BitSet Parent, int Event, BitSet Set)> Expand(List<BitSet> level, bool backward = false)
        {
            _token.ThrowIfCancellationRequested();
            if (!_parallel || level.Count < 64)
            {
                var builder = new BitSet.Builder(_indexed.StateCount);
                foreach (var parent in level)
                {
                    foreach (var ev in _alphabet)
                    {
                        var set = Step(parent, ev, backward, builder);
                        _token.ThrowIfCancellationRequested();
                        if (set != null) yield return (parent, ev, set);
                    }
                }
                yield break;
            }

            // Bound speculative work and replay each batch in serial parent/letter order.
            var options = new ParallelOptions { CancellationToken = _token };
            const int batch = 256;
            for (var offset = 0; offset < level.Count; offset += batch)
            {
                var count = Math.Min(batch, level.Count - offset);
                var images = new BitSet[count * _alphabet.Count];
                Parallel.For(0, count, options, i =>
                {
                    var builder = new BitSet.Builder(_indexed.StateCount);
                    for (var e = 0; e < _alphabet.Count; e++)
                        images[i * _alphabet.Count + e] = Step(level[offset + i], _alphabet[e], backward, builder);
                });
                for (var i = 0; i < images.Length; i++)
                {
                    _token.ThrowIfCancellationRequested();
                    if (images[i] != null)
                        yield return (level[offset + i / _alphabet.Count], _alphabet[i % _alphabet.Count], images[i]);
                }
            }
        }

        private BitSet Step(BitSet parent, int ev, bool backward, BitSet.Builder builder)
        {
            _token.ThrowIfCancellationRequested();
            if (!backward)
                return _indexed.TryImage(parent, ev, _enabled, builder) ? builder.ToSet() : null;

            builder.Clear();
            for (var i = 0; i < _indexed.StateCount; i++)
            {
                if (_indexed.IsDefined(i, ev, _enabled) && parent.Contains(_indexed.Delta(i, ev))) builder.Add(i);
            }
            var result = builder.ToSet();
            return result.Count == 0 ? null : result;
        }

        internal static CancellationTokenSource Link(ResetQuery query, ref CancellationToken token)
        {
            if (!token.CanBeCanceled) token = query.CancellationToken;
            token.ThrowIfCancellationRequested();
            if (!query.CancellationToken.CanBeCanceled || token == query.CancellationToken) return null;
            query.CancellationToken.ThrowIfCancellationRequested();
            var source = CancellationTokenSource.CreateLinkedTokenSource(token, query.CancellationToken);
            token = source.Token;
            return source;
        }
    }
}
