namespace Treasury.Domain;

/// <summary>Catálogo de errores de negocio.</summary>
public static class Errors
{
    public static Error InvalidAccountId { get; } =
        new("INVALID_ACCOUNT_ID", "sourceAccountId and targetAccountId are required.", ErrorKind.Validation);

    public static Error AccountNotFound(string id) =>
        new("ACCOUNT_NOT_FOUND", $"Account '{id}' does not exist.", ErrorKind.NotFound);

    public static Error CurrencyMismatch(string accountId, Currency accountCurrency, Currency currency) =>
        new("CURRENCY_MISMATCH", $"Account '{accountId}' operates in {accountCurrency}, not in {currency}.", ErrorKind.Unprocessable);
}
