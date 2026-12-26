namespace Treasury.Domain;

/// <summary>Cuenta interna de la tesorería.</summary>
public sealed class Account
{
    // Se guarda solo el número: la moneda está una única vez en la cuenta y no puede contradecir a la del saldo.
    private decimal BalanceAmount { get; set; }

    public Account(string id, Money balance, AccountStatus status = AccountStatus.Active)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        Id = id;
        Currency = balance.Currency;
        Status = status;
        BalanceAmount = balance.Amount;
    }

    /// <summary>La cuenta puente de una moneda. Nace en cero.</summary>
    public static Account FxBridge(Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);

        return new Account(FxBridgeId(currency), Money.Of(0m, currency)) { Kind = AccountKind.FxBridge };
    }

    public static string FxBridgeId(Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);

        return $"FX-BRIDGE-{currency.Code}";
    }

    /// <summary>Lo usa EF Core para reconstruir la cuenta desde la base.</summary>
    private Account()
    {
        Id = null!;
        Currency = null!;
    }

    public string Id { get; private set; }

    public Currency Currency { get; private set; }

    public AccountKind Kind { get; private set; }

    public AccountStatus Status { get; private set; }

    public bool IsActive => Status == AccountStatus.Active;

    public Money Balance => Money.Of(BalanceAmount, Currency);

    /// <summary>Cantidad de cambios que tuvo la cuenta.</summary>
    public long Version { get; private set; }

    /// <summary>Si la cuenta puede ser origen de una transferencia, sea cual sea el monto.</summary>
    public Result CanDebit() => EnsureActive();

    /// <summary>
    /// Si la cuenta admite un débito en esa moneda: estado y moneda. No mira el saldo, que se pregunta con
    /// <see cref="CanAfford"/>: en una transferencia va al final, después del <c>fx</c>.
    /// </summary>
    public Result CanDebit(Money amount)
    {
        var allowed = CanDebit();
        return allowed.IsSuccess ? OperatesIn(amount.Currency) : allowed;
    }

    /// <summary>
    /// Única definición de saldo suficiente, con el borde incluido. El monto va en la moneda de la cuenta: primero se
    /// pregunta <see cref="CanDebit(Money)"/>.
    /// </summary>
    public Result CanAfford(Money amount) =>
        Balance.IsGreaterThanOrEqualTo(amount) ? Result.Success : Errors.InsufficientFunds(Id);

    /// <summary>Si la cuenta puede ser destino de una transferencia, sea cual sea el monto.</summary>
    public Result CanCredit() => EnsureActive();

    /// <summary>Única definición de cuándo se puede acreditar. La usan <see cref="Credit"/> y <see cref="FundsTransfer"/>.</summary>
    public Result CanCredit(Money amount)
    {
        var allowed = CanCredit();
        return allowed.IsSuccess ? OperatesIn(amount.Currency) : allowed;
    }

    public Result Debit(Money amount)
    {
        var allowed = CanDebit(amount);
        if (allowed.IsSuccess)
        {
            allowed = CanAfford(amount);
        }

        if (allowed.IsSuccess)
        {
            ChangeBalance(Balance.Subtract(amount));
        }

        return allowed;
    }

    public Result Credit(Money amount)
    {
        var allowed = CanCredit(amount);
        if (allowed.IsSuccess)
        {
            ChangeBalance(Balance.Add(amount));
        }

        return allowed;
    }

    private Result EnsureActive() => IsActive ? Result.Success : Errors.AccountFrozen(Id);

    private Result OperatesIn(Currency currency) =>
        currency == Currency ? Result.Success : Errors.CurrencyMismatch(Id, Currency, currency);

    private void ChangeBalance(Money balance)
    {
        BalanceAmount = balance.Amount;
        Version++;
    }
}
