namespace Treasury.Domain;

/// <summary>
/// Registro inmutable de una transferencia: la cabecera, que es lo que ve el cliente, y sus asientos de partida doble.
/// No se edita ni se borra: un error se corrige con otra transacción.
/// </summary>
public sealed class LedgerTransaction
{
    private readonly List<LedgerEntry> _entries = [];

    private decimal DebitedAmount { get; set; }

    private Currency SourceCurrency { get; set; }

    private decimal CreditedAmount { get; set; }

    private Currency TargetCurrency { get; set; }

    private LedgerTransaction(
        Guid operationId,
        string requestFingerprint,
        string sourceAccountId,
        string targetAccountId,
        Money amountDebited,
        Money amountCredited,
        decimal? fxRate,
        DateTimeOffset createdAt)
    {
        // Versión 7: empieza con la fecha, así las filas nuevas van al final del índice.
        Id = Guid.CreateVersion7(createdAt);
        OperationId = operationId;
        RequestFingerprint = requestFingerprint;
        Status = TransactionStatus.Completed;
        SourceAccountId = sourceAccountId;
        TargetAccountId = targetAccountId;
        DebitedAmount = amountDebited.Amount;
        SourceCurrency = amountDebited.Currency;
        CreditedAmount = amountCredited.Amount;
        TargetCurrency = amountCredited.Currency;
        FxRate = fxRate;
        CreatedAt = createdAt;
    }

    /// <summary>Lo usa EF Core.</summary>
    private LedgerTransaction()
    {
        RequestFingerprint = null!;
        SourceAccountId = null!;
        TargetAccountId = null!;
        SourceCurrency = null!;
        TargetCurrency = null!;
    }

    public Guid Id { get; private set; }

    public Guid OperationId { get; private set; }

    /// <summary>Resumen del pedido original. Distingue un reintento de otro pedido que reutiliza el <see cref="OperationId"/>.</summary>
    public string RequestFingerprint { get; private set; }

    public TransactionStatus Status { get; private set; }

    public string SourceAccountId { get; private set; }

    public string TargetAccountId { get; private set; }

    public Money AmountDebited => Money.Of(DebitedAmount, SourceCurrency);

    public Money AmountCredited => Money.Of(CreditedAmount, TargetCurrency);

    /// <summary>Tipo de cambio aplicado (unidades de destino por 1 de origen). Null si las dos cuentas son de la misma moneda.</summary>
    public decimal? FxRate { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public IReadOnlyCollection<LedgerEntry> Entries => _entries;

    /// <summary>Única forma de crear una transacción: exige asientos que sumen cero por moneda y que respalden la cabecera.</summary>
    /// <exception cref="LedgerImbalanceException">Los asientos no cierran. Es un bug propio, no un error del cliente.</exception>
    public static LedgerTransaction Create(
        Guid operationId,
        string requestFingerprint,
        string sourceAccountId,
        string targetAccountId,
        Money amountDebited,
        Money amountCredited,
        decimal? fxRate,
        DateTimeOffset createdAt,
        IReadOnlyCollection<LedgerEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        // Por moneda: 100 USD contra 100 ARS da cero como número, pero no es un asiento balanceado.
        foreach (var currency in entries.GroupBy(entry => entry.Amount.Currency))
        {
            if (Total(currency, EntryDirection.Debit) != Total(currency, EntryDirection.Credit))
            {
                throw new LedgerImbalanceException(operationId, $"debits and credits in {currency.Key} do not match");
            }
        }

        RequireEntry(sourceAccountId, EntryDirection.Debit, amountDebited);
        RequireEntry(targetAccountId, EntryDirection.Credit, amountCredited);

        var transaction = new LedgerTransaction(
            operationId, requestFingerprint, sourceAccountId, targetAccountId, amountDebited, amountCredited, fxRate, createdAt);
        transaction._entries.AddRange(entries);
        return transaction;

        static decimal Total(IEnumerable<LedgerEntry> entries, EntryDirection direction) =>
            entries.Where(entry => entry.Direction == direction).Sum(entry => entry.Amount.Amount);

        void RequireEntry(string accountId, EntryDirection direction, Money amount)
        {
            if (entries.Count(entry => entry.AccountId == accountId && entry.Direction == direction && entry.Amount == amount) != 1)
            {
                throw new LedgerImbalanceException(operationId, $"the {direction} of the header has no matching entry");
            }
        }
    }
}
