namespace Treasury.Domain;

/// <summary>Mueve dinero entre dos cuentas. Es la regla que ninguna cuenta puede cumplir sola: nunca un débito sin su crédito.</summary>
public static class FundsTransfer
{
    /// <summary>Si devuelve un error o lanza una excepción, ninguna de las dos cuentas cambió.</summary>
    public static Result<LedgerTransaction> Execute(
        Account source, Account target, Money amount, Guid operationId, DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);

        // Primero todo lo que puede fallar, incluida la transacción del ledger. Recién después cambian los saldos.
        var canDebit = source.CanDebit(amount);
        if (!canDebit.IsSuccess)
        {
            return canDebit.Error;
        }

        var canCredit = target.CanCredit(amount);
        if (!canCredit.IsSuccess)
        {
            return canCredit.Error;
        }

        var transaction = LedgerTransaction.Create(
            operationId,
            source.Id,
            target.Id,
            amountDebited: amount,
            amountCredited: amount,
            createdAt,
            [
                new LedgerEntry(source.Id, EntryDirection.Debit, amount, createdAt),
                new LedgerEntry(target.Id, EntryDirection.Credit, amount, createdAt),
            ]);

        source.Debit(amount);
        target.Credit(amount);

        return transaction;
    }
}
