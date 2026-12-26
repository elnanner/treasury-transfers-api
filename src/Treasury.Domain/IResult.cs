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

/// <summary>
/// Permite construir un resultado fallido conociendo solo el tipo de la respuesta: así un behavior genérico puede
/// rechazar un pedido sin reflexión.
/// </summary>
public interface IResult<TSelf> : IResult
    where TSelf : IResult<TSelf>
{
    static abstract TSelf Failure(Error error);
}
