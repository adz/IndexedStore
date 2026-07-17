namespace IndexedStore.Core;

/// <summary>
/// Describes how to build one secondary index for an <see cref="IndexedStore{T,TId,TIdxName}"/>.
/// </summary>
/// <typeparam name="T">The item type.</typeparam>
/// <typeparam name="TIdxName">An <c>enum</c> whose members name each index.</typeparam>
/// <param name="Name">The enum value that identifies this index.</param>
/// <param name="Selector">Extracts the indexed key from an item.</param>
/// <param name="Strategy">Whether each key maps to one or many items.</param>
public sealed record IndexDefinition<T, TIdxName>(
    TIdxName Name,
    Func<T, object?> Selector,
    IndexStrategy Strategy
) where TIdxName : Enum;
