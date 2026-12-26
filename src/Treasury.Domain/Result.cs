namespace Treasury.Domain;

/// <summary>Resultado de una operación: un valor o un error de negocio esperado.</summary>
public readonly record struct Result<T> : IResult
{
    private readonly T? _value;
    private readonly Error? _error;

    private Result(T? value, Error? error, bool isSuccess)
    {
        _value = value;
        _error = error;
        IsSuccess = isSuccess;
    }

    public bool IsSuccess { get; }

    public T Value => IsSuccess ? _value! : throw new InvalidOperationException("The result has no value.");

    public Error Error => _error ?? throw new InvalidOperationException("The result has no error.");

    public static implicit operator Result<T>(T value) => new(value, null, true);

    public static implicit operator Result<T>(Error error) => new(default, error, false);
}
