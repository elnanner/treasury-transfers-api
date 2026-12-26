namespace Treasury.Domain;

/// <summary>
/// Se intentó registrar una transacción que no cierra. Es una excepción y no un <see cref="Error"/> porque el cliente no
/// puede provocarla ni corregirla. El mensaje no lleva montos: termina en el log.
/// </summary>
public sealed class LedgerImbalanceException(Guid operationId, string reason)
    : Exception($"Ledger transaction for operation {operationId} is inconsistent: {reason}.");
