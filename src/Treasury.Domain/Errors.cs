using System.Globalization;

namespace Treasury.Domain;

/// <summary>Catálogo de errores de negocio.</summary>
public static class Errors
{
    public static Error InvalidOperationId { get; } =
        new("INVALID_OPERATION_ID", "operationId is required and cannot be an empty UUID.", ErrorKind.Validation);

    public static Error InvalidCurrency { get; } =
        new("INVALID_CURRENCY", "currency must be USD, ARS or CLP, in uppercase.", ErrorKind.Validation);

    public static Error InvalidAmount(Currency currency, decimal max) =>
        new(
            "INVALID_AMOUNT",
            string.Create(
                CultureInfo.InvariantCulture,
                $"amount must be greater than zero, at most {max}, with at most {currency.Decimals} decimals for {currency}."),
            ErrorKind.Validation);

    public static Error InvalidAccountId { get; } =
        new("INVALID_ACCOUNT_ID", "sourceAccountId and targetAccountId are required.", ErrorKind.Validation);

    public static Error SameAccount { get; } =
        new("SAME_ACCOUNT", "sourceAccountId and targetAccountId must be different.", ErrorKind.Validation);

    public static Error InvalidFx { get; } =
        new("INVALID_FX", "fx must be greater than zero, with at most 6 decimals.", ErrorKind.Validation);

    public static Error FxRequired(Currency source, Currency target) =>
        new("FX_REQUIRED", $"fx is required to transfer from {source} to {target}.", ErrorKind.Validation);

    public static Error FxNotAllowed(Currency currency) =>
        new("FX_NOT_ALLOWED", $"fx is not allowed when both accounts operate in {currency}.", ErrorKind.Validation);

    public static Error AccountNotFound(string id) =>
        new("ACCOUNT_NOT_FOUND", $"Account '{id}' does not exist.", ErrorKind.NotFound);

    public static Error AccountFrozen(string id) =>
        new("ACCOUNT_FROZEN", $"Account '{id}' is frozen.", ErrorKind.Unprocessable);

    public static Error InsufficientFunds(string id) =>
        new("INSUFFICIENT_FUNDS", $"Account '{id}' does not have enough funds.", ErrorKind.Unprocessable);

    public static Error CurrencyMismatch(string accountId, Currency accountCurrency, Currency currency) =>
        new("CURRENCY_MISMATCH", $"Account '{accountId}' operates in {accountCurrency}, not in {currency}.", ErrorKind.Unprocessable);
}
