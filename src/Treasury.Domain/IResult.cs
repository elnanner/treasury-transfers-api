namespace Treasury.Domain;

/// <summary>
/// Vista no genérica de <see cref="Result{T}"/>: permite que los behaviors del mediador sepan si una operación
/// falló sin conocer el tipo del valor.
/// </summary>
public interface IResult
{
    bool IsSuccess { get; }

    Error Error { get; }
}
