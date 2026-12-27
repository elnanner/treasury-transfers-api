using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DispatchR.Abstractions.Send;
using Treasury.Application.Abstractions;
using Treasury.Domain;

namespace Treasury.Application.Transfers;

public sealed record CreateTransferCommand(
    Guid OperationId, string SourceAccountId, string TargetAccountId, decimal Amount, string Currency, decimal? Fx = null)
    : IRequest<CreateTransferCommand, ValueTask<Result<TransferOutcome>>>, ICommand
{
    // Se guardan 6 decimales: aceptar más haría que la base redondee y el ledger muestre un cambio que no se aplicó.
    private const int FxDecimals = 6;

    // La columna fx_rate es numeric(18,6): quedan 12 dígitos enteros. No es el tope de un monto, aunque hoy coincidan.
    private const decimal FxLimit = 1_000_000_000_000m;

    /// <summary>Forma del pedido: todo lo que se sabe sin consultar la base. Informa el primer problema que encuentra.</summary>
    public Result Validate()
    {
        if (OperationId == Guid.Empty)
        {
            return Errors.InvalidOperationId;
        }

        if (string.IsNullOrWhiteSpace(SourceAccountId) || string.IsNullOrWhiteSpace(TargetAccountId))
        {
            return Errors.InvalidAccountId;
        }

        // Comparación exacta, como la base: los ids distinguen mayúsculas.
        if (string.Equals(SourceAccountId, TargetAccountId, StringComparison.Ordinal))
        {
            return Errors.SameAccount;
        }

        if (!Domain.Currency.TryParse(Currency, out var currency))
        {
            return Errors.InvalidCurrency;
        }

        var amount = Money.CreatePositive(Amount, currency);
        if (!amount.IsSuccess)
        {
            return amount.Error;
        }

        return Fx is { } fx && (fx <= 0 || fx >= FxLimit || decimal.Round(fx, FxDecimals) != fx)
            ? Errors.InvalidFx(FxLimit)
            : Result.Success;
    }

    /// <summary>
    /// SHA-256 de lo que se pidió. Dos pedidos con el mismo <see cref="OperationId"/> son el mismo solo si coincide. Los
    /// números van sin ceros finales, así <c>100</c> y <c>100.00</c> dan igual. No cambiar la fórmula sin migrar las
    /// huellas guardadas: la migración <c>AddIdempotency</c> la repite en SQL.
    /// </summary>
    public string Fingerprint()
    {
        var request = string.Join('|', SourceAccountId, TargetAccountId, Normalize(Amount), Currency, Fx is { } fx ? Normalize(fx) : "");

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(request)));

        // Hasta 6 decimales: ni un monto ni un fx válidos tienen más.
        static string Normalize(decimal value) => value.ToString("0.######", CultureInfo.InvariantCulture);
    }
}

/// <param name="Transaction">La transacción registrada en el ledger.</param>
/// <param name="IsReplay">La operación ya se había ejecutado y esta vez no movió dinero.</param>
public sealed record TransferOutcome(LedgerTransaction Transaction, bool IsReplay);
