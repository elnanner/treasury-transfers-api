namespace Treasury.Application.Abstractions;

/// <summary>Otro pedido con el mismo <c>operationId</c> se guardó primero.</summary>
public sealed class DuplicateOperationException(Guid operationId, Exception? innerException = null)
    : Exception($"Operation {operationId} was already recorded.", innerException);
