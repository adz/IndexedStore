namespace IndexedStore.Core;

/// <summary>
/// Describes why a <c>FindBy</c> lookup failed.
/// </summary>
public enum LookupError
{
    /// <summary>No item matched the supplied key.</summary>
    NotFound,

    /// <summary>More than one item matched a supposedly unique key (data integrity violation).</summary>
    MultipleFound,

    /// <summary>
    /// The caller invoked <c>FindBy</c> against a <see cref="IndexStrategy.NonUnique"/> index,
    /// which is a programming error.
    /// </summary>
    StrategyMismatch
}
