using System.Collections;
using System.Collections.Immutable;
using IndexedStore.Core;

namespace IndexedStore.Store;

/// <summary>
/// A deferred, chainable query against an <see cref="IndexedStore{T,TId,TIdxName}"/>.
/// </summary>
/// <remarks>
/// <para>
/// Execution is deferred: no data is scanned until the instance is enumerated
/// (e.g. via <c>foreach</c>, <c>.ToList()</c>, or any LINQ terminal operator).
/// </para>
/// <para>
/// Index-based filters (<see cref="Where(TIdxName, Func{object?,bool})"/>) are applied first and use
/// the pre-built O(log N) tree to narrow the candidate set. Post-filters
/// (<see cref="And(Func{T,bool})"/>) then run in O(K) where K is the size of the candidate set.
/// </para>
/// </remarks>
public sealed class StoreQuery<T, TId, TIdxName> : IEnumerable<T>
    where TId : notnull
    where TIdxName : Enum
{
    private readonly IndexedStore<T, TId, TIdxName> _store;
    private readonly ImmutableList<(TIdxName Index, Func<object?, bool> Predicate)> _indexFilters;
    private readonly ImmutableList<Func<T, bool>> _postFilters;

    internal StoreQuery(IndexedStore<T, TId, TIdxName> store)
        : this(store,
               ImmutableList<(TIdxName, Func<object?, bool>)>.Empty,
               ImmutableList<Func<T, bool>>.Empty)
    { }

    private StoreQuery(
        IndexedStore<T, TId, TIdxName> store,
        ImmutableList<(TIdxName, Func<object?, bool>)> indexFilters,
        ImmutableList<Func<T, bool>> postFilters)
    {
        _store = store;
        _indexFilters = indexFilters;
        _postFilters = postFilters;
    }

    /// <summary>
    /// Adds an index-based filter. The predicate receives the index key (not the item).
    /// Returns a new query — the original is unchanged (immutable builder pattern).
    /// </summary>
    public StoreQuery<T, TId, TIdxName> Where(TIdxName index, Func<object?, bool> predicate)
        => new(_store, _indexFilters.Add((index, predicate)), _postFilters);

    /// <summary>
    /// Adds a post-filter predicate that receives the full item.
    /// Runs after all index filters on the already-narrowed candidate set.
    /// Returns a new query.
    /// </summary>
    public StoreQuery<T, TId, TIdxName> And(Func<T, bool> predicate)
        => new(_store, _indexFilters, _postFilters.Add(predicate));

    /// <inheritdoc/>
    public IEnumerator<T> GetEnumerator()
    {
        var indexes = _store.GetIndexes();
        IEnumerable<T> results;

        if (_indexFilters.IsEmpty)
        {
            results = _store.Items;
        }
        else
        {
            // First index filter: use the tree to produce the initial candidate set
            var (firstIdx, firstPred) = _indexFilters[0];
            results = indexes.TryGetValue(firstIdx, out var firstMap)
                ? firstMap
                    .Where(kv => firstPred(kv.Key))
                    .SelectMany(kv => kv.Value)
                : Enumerable.Empty<T>();

            // Subsequent index filters: each item in the running set must also satisfy
            // the additional index constraints. We check membership via the index tree.
            for (var i = 1; i < _indexFilters.Count; i++)
            {
                var (nextIdx, nextPred) = _indexFilters[i];
                if (!indexes.TryGetValue(nextIdx, out var nextMap))
                {
                    results = Enumerable.Empty<T>();
                    break;
                }

                // Build a HashSet of items that match the next index filter for O(1) membership.
                var matchSet = nextMap
                    .Where(kv => nextPred(kv.Key))
                    .SelectMany(kv => kv.Value)
                    .ToHashSet();

                results = results.Where(matchSet.Contains);
            }
        }

        // Post-filters (item-level predicates)
        foreach (var filter in _postFilters)
            results = results.Where(filter);

        return results.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
