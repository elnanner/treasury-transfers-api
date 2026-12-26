namespace Treasury.Domain;

/// <summary>Cuenta interna de la tesorería.</summary>
public sealed class Account
{
    // Se guarda solo el número: la moneda está una única vez en la cuenta y no puede contradecir a la del saldo.
    private decimal BalanceAmount { get; set; }

    public Account(string id, Money balance)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        Id = id;
        Currency = balance.Currency;
        BalanceAmount = balance.Amount;
    }

    /// <summary>Lo usa EF Core para reconstruir la cuenta desde la base.</summary>
    private Account()
    {
        Id = null!;
        Currency = null!;
    }

    public string Id { get; private set; }

    public Currency Currency { get; private set; }

    public Money Balance => Money.Of(BalanceAmount, Currency);

    /// <summary>Cantidad de cambios que tuvo la cuenta.</summary>
    public long Version { get; private set; }
}
