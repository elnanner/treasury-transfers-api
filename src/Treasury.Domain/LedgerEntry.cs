namespace Treasury.Domain;

/// <summary>Vista de la cuenta, como en un extracto bancario: Debit resta de su saldo y Credit suma.</summary>
public enum EntryDirection
{
    Debit,
    Credit,
}

/// <summary>Asiento: lo que una transacción movió en una cuenta. El monto es siempre positivo; el signo lo da la dirección.</summary>
public sealed class LedgerEntry
{
    private decimal EntryAmount { get; set; }

    private Currency Currency { get; set; }

    public LedgerEntry(string accountId, EntryDirection direction, Money amount, DateTimeOffset createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        if (amount.Amount <= 0)
        {
            // Sin el monto en el mensaje: la excepción termina en el log.
            throw new ArgumentException("The amount of a ledger entry must be positive.", nameof(amount));
        }

        Id = Guid.CreateVersion7(createdAt);
        AccountId = accountId;
        Direction = direction;
        EntryAmount = amount.Amount;
        Currency = amount.Currency;
        CreatedAt = createdAt;
    }

    /// <summary>Lo usa EF Core.</summary>
    private LedgerEntry()
    {
        AccountId = null!;
        Currency = null!;
    }

    public Guid Id { get; private set; }

    public string AccountId { get; private set; }

    public EntryDirection Direction { get; private set; }

    public Money Amount => Money.Of(EntryAmount, Currency);

    public DateTimeOffset CreatedAt { get; private set; }
}
