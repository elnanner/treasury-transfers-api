namespace Treasury.Domain;

public enum ErrorKind
{
    Validation,
    NotFound,
    Conflict,
    Unprocessable,
}

/// <summary>Error de negocio esperado (no es una excepción). <c>Code</c> es el contrato estable; <c>Message</c> es para personas.</summary>
public record Error(string Code, string Message, ErrorKind Kind);

/// <summary>El <c>operationId</c> ya se usó para otro pedido.</summary>
/// <param name="RecordedTransactionId">La transacción que lo usó primero. Es para los logs: no viaja en la respuesta.</param>
public sealed record IdempotencyKeyReusedError(Guid RecordedTransactionId)
    : Error("IDEMPOTENCY_KEY_REUSED", "operationId was already used for a different transfer.", ErrorKind.Conflict);
