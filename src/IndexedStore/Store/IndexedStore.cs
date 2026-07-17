using System.Collections.Immutable;
using IndexedStore.Core;

namespace IndexedStore.Store;

/// <summary>
/// An immutable, snapshot-safe in-memory store for items of type <typeparamref name="T"/>.
/// </summary>
/// <remarks>
/// <para>
/// Inspired by the PLC "Input Image" pattern: once a store is built it is completely frozen.
/// All mutation methods (<see cref="Save"/>, <see cref="Delete"/>, <see cref="LoadBulk"/>)
/// return a <em>new</em> store, making it safe to pass the current instance across threads
/// or hold a snapshot for the duration of a cyclic loop iteration without locks.
/// </para>
/// <para>
/// Indexes are pre-computed at construction time. Lookups are O(log N) via
/// <see cref="ImmutableDictionary{TKey,TValue}"/>; full-set iteration is O(N) via
/// <see cref="ImmutableArray{T}"/>.
/// </para>
/// </remarks>
/// <typeparam name="T">The item type.</typeparam>
/// <typeparam name="TId">The primary-key type (must support equality).</typeparam>
/// <typeparam name="TIdxName">An <c>enum</c> whose members name each secondary index.</typeparam>
public sealed class IndexedStore<T, TId, TIdxName>
    where TId : notnull
    where TIdxName : Enum
{
    // ── internal state ──────────────────────────────────────────────────────
    private readonly Func<T, TId> _idSelector;
    private readonly IReadOnlyList<IndexDefinition<T, TIdxName>> _indexDefs;
    private readonly ImmutableDictionary<TIdxName, ImmutableDictionary<object, ImmutableList<T>>> _indexes;
    private readonly IReadOnlyDictionary<TIdxName, IndexStrategy> _strategies;

    // ── public surface ──────────────────────────────────────────────────────

    /// <summary>All items as a cache-friendly contiguous array. O(1) indexed access, O(N) iteration.</summary>
    public ImmutableArray<T> Items { get; }

    /// <summary>Primary-key lookup map. O(log N) access.</summary>
    public ImmutableDictionary<TId, T> ById { get; }

    // ── construction ────────────────────────────────────────────────────────

    /// <summary>
    /// Builds the store from <paramref name="data"/>, indexing by <paramref name="idSelector"/>
    /// and each definition in <paramref name="indexDefs"/>.
    /// </summary>
    public IndexedStore(
        IEnumerable<T> data,
        Func<T, TId> idSelector,
        IEnumerable<IndexDefinition<T, TIdxName>> indexDefs)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(idSelector);
        ArgumentNullException.ThrowIfNull(indexDefs);

        _idSelector = idSelector;
        _indexDefs = indexDefs.ToList();
        _strategies = _indexDefs.ToDictionary(d => d.Name, d => d.Strategy);

        var items = data.ToImmutableArray();
        Items = items;
        ById = BuildById(items, idSelector);
        _indexes = BuildIndexes(items, _indexDefs);
    }

    // Private constructor used by mutation methods — avoids re-building everything from scratch.
    private IndexedStore(
        ImmutableArray<T> items,
        ImmutableDictionary<TId, T> byId,
        ImmutableDictionary<TIdxName, ImmutableDictionary<object, ImmutableList<T>>> indexes,
        Func<T, TId> idSelector,
        IReadOnlyList<IndexDefinition<T, TIdxName>> indexDefs,
        IReadOnlyDictionary<TIdxName, IndexStrategy> strategies)
    {
        Items = items;
        ById = byId;
        _indexes = indexes;
        _idSelector = idSelector;
        _indexDefs = indexDefs;
        _strategies = strategies;
    }

    // ── queries ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Performs an exact-match lookup on a <see cref="IndexStrategy.Unique"/> secondary index.
    /// </summary>
    /// <param name="index">Must refer to a <see cref="IndexStrategy.Unique"/> index.</param>
    /// <param name="key">The index key to match.</param>
    /// <returns>
    /// <see cref="LookupResult{T}.Ok"/> with the matched item, or an
    /// <see cref="LookupResult{T}.Err"/> carrying the failure reason.
    /// </returns>
    public LookupResult<T> FindBy(TIdxName index, object? key)
    {
        if (!_strategies.TryGetValue(index, out var strategy))
            return LookupResult<T>.Err(LookupError.NotFound);

        if (strategy != IndexStrategy.Unique)
            return LookupResult<T>.Err(LookupError.StrategyMismatch);

        if (key is null || !_indexes[index].TryGetValue(key, out var list))
            return LookupResult<T>.Err(LookupError.NotFound);

        return list.Count switch
        {
            1 => LookupResult<T>.Ok(list[0]),
            0 => LookupResult<T>.Err(LookupError.NotFound),
            _ => LookupResult<T>.Err(LookupError.MultipleFound)
        };
    }

    /// <summary>
    /// Begins a deferred, chainable query against a secondary index.
    /// </summary>
    /// <remarks>
    /// The returned <see cref="StoreQuery{T,TId,TIdxName}"/> does not execute until enumerated.
    /// Additional <c>Where</c> and <c>And</c> calls can be chained before execution.
    /// </remarks>
    public StoreQuery<T, TId, TIdxName> Where(TIdxName index, Func<object?, bool> predicate)
    {
        return new StoreQuery<T, TId, TIdxName>(this).Where(index, predicate);
    }

    /// <summary>Returns all items as an enumerable (iterates the underlying <see cref="Items"/> array).</summary>
    public IEnumerable<T> GetAll() => Items;

    // ── mutations (return new store) ─────────────────────────────────────────

    /// <summary>
    /// Returns a new store where <paramref name="item"/> has been added (if new) or replaced
    /// (if the primary key already exists). All indexes are updated incrementally.
    /// </summary>
    public IndexedStore<T, TId, TIdxName> Save(T item)
    {
        ArgumentNullException.ThrowIfNull(item);

        var id = _idSelector(item);
        var existingItem = ById.TryGetValue(id, out var old) ? old : default;

        // Update Items array
        ImmutableArray<T> newItems;
        if (existingItem is not null)
        {
            var idx = Items.IndexOf(existingItem);
            newItems = idx >= 0 ? Items.SetItem(idx, item) : Items.Add(item);
        }
        else
        {
            newItems = Items.Add(item);
        }

        // Update ById
        var newById = ById.SetItem(id, item);

        // Update secondary indexes incrementally
        var newIndexes = _indexes;
        foreach (var def in _indexDefs)
        {
            var indexMap = newIndexes[def.Name];

            // Remove old entry if item existed
            if (existingItem is not null)
            {
                var oldKey = def.Selector(existingItem);
                if (oldKey is not null && indexMap.TryGetValue(oldKey, out var oldList))
                {
                    var pruned = oldList.Remove(existingItem);
                    indexMap = pruned.IsEmpty
                        ? indexMap.Remove(oldKey)
                        : indexMap.SetItem(oldKey, pruned);
                }
            }

            // Add new entry
            var newKey = def.Selector(item);
            if (newKey is not null)
            {
                var existing = indexMap.TryGetValue(newKey, out var cur)
                    ? cur
                    : ImmutableList<T>.Empty;
                indexMap = indexMap.SetItem(newKey, existing.Add(item));
            }

            newIndexes = newIndexes.SetItem(def.Name, indexMap);
        }

        return new IndexedStore<T, TId, TIdxName>(newItems, newById, newIndexes, _idSelector, _indexDefs, _strategies);
    }

    /// <summary>
    /// Returns a new store with the item identified by <paramref name="id"/> removed.
    /// If the id does not exist the same store is returned unchanged.
    /// </summary>
    public IndexedStore<T, TId, TIdxName> Delete(TId id)
    {
        if (!ById.TryGetValue(id, out var item))
            return this;

        var newItems = Items.Remove(item);
        var newById = ById.Remove(id);

        var newIndexes = _indexes;
        foreach (var def in _indexDefs)
        {
            var key = def.Selector(item);
            if (key is null) continue;

            var indexMap = newIndexes[def.Name];
            if (!indexMap.TryGetValue(key, out var list)) continue;

            var pruned = list.Remove(item);
            indexMap = pruned.IsEmpty
                ? indexMap.Remove(key)
                : indexMap.SetItem(key, pruned);

            newIndexes = newIndexes.SetItem(def.Name, indexMap);
        }

        return new IndexedStore<T, TId, TIdxName>(newItems, newById, newIndexes, _idSelector, _indexDefs, _strategies);
    }

    /// <summary>
    /// Returns a new store built from <paramref name="items"/>, discarding all current contents.
    /// Equivalent to constructing a brand-new store with the same schema.
    /// </summary>
    public IndexedStore<T, TId, TIdxName> LoadBulk(IEnumerable<T> items)
    {
        var arr = items.ToImmutableArray();
        return new IndexedStore<T, TId, TIdxName>(arr, BuildById(arr, _idSelector), BuildIndexes(arr, _indexDefs), _idSelector, _indexDefs, _strategies);
    }

    // ── internal helpers ─────────────────────────────────────────────────────

    internal ImmutableDictionary<TIdxName, ImmutableDictionary<object, ImmutableList<T>>> GetIndexes() => _indexes;

    internal IReadOnlyDictionary<TIdxName, IndexStrategy> GetStrategies() => _strategies;

    private static ImmutableDictionary<TId, T> BuildById(ImmutableArray<T> items, Func<T, TId> idSelector)
    {
        var builder = ImmutableDictionary.CreateBuilder<TId, T>();
        foreach (var item in items)
            builder[idSelector(item)] = item;
        return builder.ToImmutable();
    }

    private static ImmutableDictionary<TIdxName, ImmutableDictionary<object, ImmutableList<T>>> BuildIndexes(
        ImmutableArray<T> items,
        IReadOnlyList<IndexDefinition<T, TIdxName>> defs)
    {
        var outer = ImmutableDictionary.CreateBuilder<TIdxName, ImmutableDictionary<object, ImmutableList<T>>>();

        foreach (var def in defs)
        {
            var inner = ImmutableDictionary.CreateBuilder<object, ImmutableList<T>>();
            foreach (var item in items)
            {
                var key = def.Selector(item);
                if (key is null) continue;

                if (!inner.TryGetValue(key, out var list))
                    list = ImmutableList<T>.Empty;

                inner[key] = list.Add(item);
            }
            outer[def.Name] = inner.ToImmutable();
        }

        return outer.ToImmutable();
    }
}
