using System.Globalization;
using Treasury.Application.Transfers;
using Treasury.Domain;

namespace Treasury.Api.Controllers;

/// <summary>
/// Los textos admiten null para que un campo ausente llegue a la validación del comando y responda con nuestro contrato
/// de error, no con el de ASP.NET Core.
/// </summary>
public sealed record TransferRequest(Guid OperationId, string? SourceAccountId, string? TargetAccountId, decimal Amount, string? Currency, decimal? Fx)
{
    internal CreateTransferCommand ToCommand() =>
        new(OperationId, SourceAccountId ?? string.Empty, TargetAccountId ?? string.Empty, Amount, Currency ?? string.Empty, Fx);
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
