namespace IndexedStore.Core;

/// <summary>
/// Discriminated-union result for unique lookups. Either carries a value (success) or an error reason.
/// </summary>
/// <typeparam name="T">The item type stored in the indexed store.</typeparam>
public readonly struct LookupResult<T>
{
    private readonly T? _value;
    private readonly LookupError _error;

    private LookupResult(T value)
    {
        _value = value;
        _error = default;
        IsOk = true;
    }

    private LookupResult(LookupError error)
    {
        _value = default;
        _error = error;
        IsOk = false;
    }

    /// <summary>Returns <c>true</c> when the lookup succeeded.</summary>
    public bool IsOk { get; }

    /// <summary>
    /// The matched item. Only valid when <see cref="IsOk"/> is <c>true</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when the result is an error.</exception>
    public T Value => IsOk
        ? _value!
        : throw new InvalidOperationException($"LookupResult is an error: {_error}");

    /// <summary>
    /// The error reason. Only valid when <see cref="IsOk"/> is <c>false</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when the result is a success.</exception>
    public LookupError Error => !IsOk
        ? _error
        : throw new InvalidOperationException("LookupResult is Ok — there is no error.");

    /// <summary>Creates a successful result carrying <paramref name="value"/>.</summary>
    public static LookupResult<T> Ok(T value) => new(value);

    /// <summary>Creates a failed result carrying the supplied <paramref name="error"/>.</summary>
    public static LookupResult<T> Err(LookupError error) => new(error);

    /// <summary>
    /// Deconstructs the result into a success flag and optional value/error pair.
    /// </summary>
    public void Deconstruct(out bool isOk, out T? value, out LookupError error)
    {
        isOk = IsOk;
        value = _value;
        error = _error;
    }

    public override string ToString() =>
        IsOk ? $"Ok({_value})" : $"Err({_error})";
}
