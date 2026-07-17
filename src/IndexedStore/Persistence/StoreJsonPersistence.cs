using System.Text.Json;
using IndexedStore.Core;
using IndexedStore.Store;

namespace IndexedStore.Persistence;

/// <summary>
/// JSON-based persistence helpers for <see cref="IndexedStore{T,TId,TIdxName}"/>.
/// </summary>
/// <remarks>
/// Persistence works by serialising only the raw <c>Items</c> array to disk.
/// On load, indexes are rebuilt from the items — no stale index data is ever stored.
/// </remarks>
public static class StoreJsonPersistence
{
    /// <summary>
    /// Writes the store's items to a JSON file at <paramref name="path"/>.
    /// </summary>
    /// <param name="store">The store to persist.</param>
    /// <param name="path">File path to write. Parent directories must exist.</param>
    /// <param name="options">Optional serialiser settings.</param>
    public static void SaveToJson<T, TId, TIdxName>(
        this IndexedStore<T, TId, TIdxName> store,
        string path,
        JsonSerializerOptions? options = null)
        where TId : notnull
        where TIdxName : Enum
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var items = store.Items.ToArray();
        var json = JsonSerializer.Serialize(items, options);
        File.WriteAllText(path, json);
    }

    /// <summary>
    /// Asynchronously writes the store's items to a JSON file at <paramref name="path"/>.
    /// </summary>
    public static async Task SaveToJsonAsync<T, TId, TIdxName>(
        this IndexedStore<T, TId, TIdxName> store,
        string path,
        JsonSerializerOptions? options = null,
        CancellationToken ct = default)
        where TId : notnull
        where TIdxName : Enum
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        await using var fs = File.Create(path);
        await JsonSerializer.SerializeAsync(fs, store.Items.ToArray(), options, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Loads items from a JSON file and constructs a new <see cref="IndexedStore{T,TId,TIdxName}"/>
    /// with indexes built from the loaded items.
    /// </summary>
    /// <typeparam name="T">Item type (must be JSON-deserialisable).</typeparam>
    /// <typeparam name="TId">Primary-key type.</typeparam>
    /// <typeparam name="TIdxName">Index-name enum.</typeparam>
    /// <param name="path">File path to read.</param>
    /// <param name="idSelector">Extracts the primary key from an item.</param>
    /// <param name="indexDefs">Index definitions (same as used when saving).</param>
    /// <param name="options">Optional deserialiser settings.</param>
    /// <returns>A fully indexed store populated from the file.</returns>
    /// <exception cref="FileNotFoundException">Thrown when <paramref name="path"/> does not exist.</exception>
    /// <exception cref="JsonException">Thrown when the file content is not valid JSON.</exception>
    public static IndexedStore<T, TId, TIdxName> LoadFromJson<T, TId, TIdxName>(
        string path,
        Func<T, TId> idSelector,
        IEnumerable<IndexDefinition<T, TIdxName>> indexDefs,
        JsonSerializerOptions? options = null)
        where TId : notnull
        where TIdxName : Enum
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
            throw new FileNotFoundException($"Store file not found: {path}", path);

        var json = File.ReadAllText(path);
        var items = JsonSerializer.Deserialize<T[]>(json, options)
            ?? throw new JsonException("Deserialised store data was null.");

        return new IndexedStore<T, TId, TIdxName>(items, idSelector, indexDefs);
    }

    /// <summary>
    /// Asynchronously loads items from a JSON file.
    /// </summary>
    public static async Task<IndexedStore<T, TId, TIdxName>> LoadFromJsonAsync<T, TId, TIdxName>(
        string path,
        Func<T, TId> idSelector,
        IEnumerable<IndexDefinition<T, TIdxName>> indexDefs,
        JsonSerializerOptions? options = null,
        CancellationToken ct = default)
        where TId : notnull
        where TIdxName : Enum
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
            throw new FileNotFoundException($"Store file not found: {path}", path);

        await using var fs = File.OpenRead(path);
        var items = await JsonSerializer.DeserializeAsync<T[]>(fs, options, ct).ConfigureAwait(false)
            ?? throw new JsonException("Deserialised store data was null.");

        return new IndexedStore<T, TId, TIdxName>(items, idSelector, indexDefs);
    }
}
