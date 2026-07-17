namespace IndexedStore.Core;

/// <summary>
/// Defines whether an index enforces uniqueness per key.
/// </summary>
public enum IndexStrategy
{
    /// <summary>
    /// Each key maps to exactly one item. Required for <c>FindBy</c> lookups.
    /// </summary>
    Unique,

    /// <summary>
    /// Each key may map to multiple items. Queries return a collection.
    /// </summary>
    NonUnique
}
