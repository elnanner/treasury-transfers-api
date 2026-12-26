using System.Globalization;
using Treasury.Application.Transfers;
using Treasury.Domain;

namespace Treasury.Api.Controllers;

/// <summary>
/// Todos los campos admiten null: así uno ausente y uno en <c>null</c> llegan a la validación del comando y responden
/// con su propio código, no con <c>INVALID_REQUEST</c>.
/// </summary>
public sealed record TransferRequest(Guid? OperationId, string? SourceAccountId, string? TargetAccountId, decimal? Amount, string? Currency, decimal? Fx)
{
    internal CreateTransferCommand ToCommand() =>
        new(OperationId ?? Guid.Empty, SourceAccountId ?? string.Empty, TargetAccountId ?? string.Empty, Amount ?? 0, Currency ?? string.Empty, Fx);
}

public sealed record TransferResponse(
    string Id,
    Guid OperationId,
    string Status,
    string SourceAccountId,
    string TargetAccountId,
    decimal AmountDebited,
    decimal AmountCredited,
    string CreatedAt)
{
    internal static TransferResponse From(LedgerTransaction transaction) => new(
        $"tx-{transaction.Id}",
        transaction.OperationId,
        transaction.Status.ToString().ToUpperInvariant(),
        transaction.SourceAccountId,
        transaction.TargetAccountId,
        transaction.AmountDebited.Amount,
        transaction.AmountCredited.Amount,
        // Texto y no DateTimeOffset: el serializador escribe +00:00 y omite los milisegundos cuando son cero.
        transaction.CreatedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
}
