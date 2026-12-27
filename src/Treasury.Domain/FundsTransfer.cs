namespace Treasury.Domain;

/// <summary>Mueve dinero entre dos cuentas. Es la regla que ninguna cuenta puede cumplir sola: nunca un débito sin su crédito.</summary>
public static class FundsTransfer
{
    /// <summary>Si devuelve un error o lanza una excepción, ninguna de las dos cuentas cambió.</summary>
    /// <param name="source">Cuenta que se debita.</param>
    /// <param name="target">Cuenta que se acredita.</param>
    /// <param name="amount">Monto a debitar, en la moneda de la cuenta origen.</param>
    /// <param name="fxRate">Unidades de destino por 1 de origen. Obligatorio entre monedas distintas y prohibido si son iguales.</param>
    /// <param name="operationId">Identificador de la operación que pidió el cliente.</param>
    /// <param name="requestFingerprint">Resumen del pedido, para reconocer un reintento.</param>
    /// <param name="createdAt">Fecha de la transacción y de sus asientos.</param>
    public static Result<LedgerTransaction> Execute(
        Account source, Account target, Money amount, decimal? fxRate, Guid operationId, string requestFingerprint, DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);

        // Primero todo lo que puede fallar, incluida la transacción del ledger. Recién después cambian los saldos.
        // Que las dos cuentas puedan operar se pregunta antes que la moneda y el fx: un congelamiento se informa primero.
        var sourceAllowed = source.CanDebit();
        if (!sourceAllowed.IsSuccess)
        {
            return sourceAllowed.Error;
        }

        var targetAllowed = target.CanCredit();
        if (!targetAllowed.IsSuccess)
        {
            return targetAllowed.Error;
        }

        var canDebit = source.CanDebit(amount);
        if (!canDebit.IsSuccess)
        {
            return canDebit.Error;
        }

        var isConversion = source.Currency != target.Currency;
        if (isConversion && fxRate is null)
        {
            return Errors.FxRequired(source.Currency, target.Currency);
        }

        if (!isConversion && fxRate is not null)
        {
            return Errors.FxNotAllowed(source.Currency);
        }

        var credited = amount;
        if (fxRate is { } rate)
        {
            var converted = amount.ConvertTo(target.Currency, rate);
            if (!converted.IsSuccess)
            {
                return converted.Error;
            }

            credited = converted.Value;
        }

        var canCredit = target.CanCredit(credited);
        if (!canCredit.IsSuccess)
        {
            return canCredit.Error;
        }

        // El saldo va último: a un pedido mal armado, fondear la cuenta no lo arregla.
        var canAfford = source.CanAfford(amount);
        if (!canAfford.IsSuccess)
        {
            return canAfford.Error;
        }

        var transaction = LedgerTransaction.Create(
            operationId,
            requestFingerprint,
            source.Id,
            target.Id,
            amountDebited: amount,
            amountCredited: credited,
            fxRate,
            createdAt,
            Entries(source.Id, target.Id, amount, credited, isConversion, createdAt));

        source.Debit(amount);
        target.Credit(credited);

        return transaction;
    }

    // Entre monedas, 100 USD contra 100000 ARS no suman cero: cada moneda cierra contra su cuenta puente. Las puentes no
    // se cargan de la base ni cambian de saldo; alcanza con su id. El débito en la puente usa el monto ya truncado.
    private static LedgerEntry[] Entries(
        string sourceId, string targetId, Money debited, Money credited, bool isConversion, DateTimeOffset createdAt)
    {
        var debit = new LedgerEntry(sourceId, EntryDirection.Debit, debited, createdAt);
        var credit = new LedgerEntry(targetId, EntryDirection.Credit, credited, createdAt);

        return isConversion
            ?
            [
                debit,
                new LedgerEntry(Account.FxBridgeId(debited.Currency), EntryDirection.Credit, debited, createdAt),
                new LedgerEntry(Account.FxBridgeId(credited.Currency), EntryDirection.Debit, credited, createdAt),
                credit,
            ]
            : [debit, credit];
    }
}
