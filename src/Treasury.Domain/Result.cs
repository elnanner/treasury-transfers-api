namespace Treasury.Domain;

/// <summary>Resultado de una operación que no devuelve un valor: permitida, o el error de negocio que la impide.</summary>
public readonly record struct Result : IResult<Result>
{
    public static readonly Result Success = new(null, true);

    private readonly Error? _error;

    private Result(Error? error, bool isSuccess)
    {
        _error = error;
        IsSuccess = isSuccess;
    }

    public bool IsSuccess { get; }

    public Error Error => _error ?? throw new InvalidOperationException("The result has no error.");

    public static Result Failure(Error error) => new(error, false);

    public static implicit operator Result(Error error) => Failure(error);
}

/// <summary>Resultado de una operación: un valor o un error de negocio esperado.</summary>
public readonly record struct Result<T> : IResult<Result<T>>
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

    public static Result<T> Failure(Error error) => new(default, error, false);

    public static implicit operator Result<T>(Error error) => Failure(error);
}
