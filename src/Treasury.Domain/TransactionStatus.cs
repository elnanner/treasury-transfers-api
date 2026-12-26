namespace Treasury.Domain;

/// <summary>Una transacción solo existe si se completó: un rechazo no deja registro en el ledger.</summary>
public enum TransactionStatus
{
    Completed,
}
