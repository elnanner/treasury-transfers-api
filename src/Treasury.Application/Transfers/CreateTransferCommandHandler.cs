using DispatchR.Abstractions.Send;
using Treasury.Application.Abstractions;
using Treasury.Domain;

namespace Treasury.Application.Transfers;

/// <summary>
/// Solo coordina: reconoce una operación ya registrada, busca las cuentas, le pide la transferencia al dominio y la
/// agrega al ledger. Las reglas están en <see cref="FundsTransfer"/>; guardar y confirmar es trabajo de
/// <c>TransactionBehavior</c>.
/// </summary>
public sealed class CreateTransferCommandHandler(IAccountRepository accounts, ILedgerRepository ledger, TimeProvider timeProvider)
    : IRequestHandler<CreateTransferCommand, ValueTask<Result<TransferOutcome>>>
{
    public async ValueTask<Result<TransferOutcome>> Handle(CreateTransferCommand request, CancellationToken cancellationToken)
    {
        var fingerprint = request.Fingerprint();

        // Antes que las reglas: el reintento de algo que ya pasó se responde igual aunque hoy la cuenta esté congelada,
        // y un id usado para otro pedido es un conflicto aunque este además rompa una regla.
        if (await FindRecordedAsync(request.OperationId, fingerprint, cancellationToken) is { } recorded)
        {
            return recorded;
        }

        var transfer = await TransferAsync(request, fingerprint, cancellationToken);
        if (!transfer.IsSuccess)
        {
            // Entre la búsqueda y la lectura de las cuentas pudo confirmar otro pedido con este id. Si era una copia, el
            // saldo que vació haría rechazar una transferencia que sí se hizo; si tenía otros datos, es un conflicto.
            // Vale para cualquier rechazo, no solo el saldo.
            return await FindRecordedAsync(request.OperationId, fingerprint, cancellationToken) ?? transfer.Error;
        }

        ledger.Add(transfer.Value);
        return new TransferOutcome(transfer.Value, IsReplay: false);
    }

    // Qué responder si el id ya está registrado: replay si es el mismo pedido, conflicto si no. Null si está libre.
    private async Task<Result<TransferOutcome>?> FindRecordedAsync(Guid operationId, string fingerprint, CancellationToken cancellationToken)
    {
        var recorded = await ledger.FindByOperationIdAsync(operationId, cancellationToken);
        if (recorded is null)
        {
            return null;
        }

        if (recorded.RequestFingerprint != fingerprint)
        {
            return Result<TransferOutcome>.Failure(new IdempotencyKeyReusedError(recorded.Id));
        }

        Result<TransferOutcome> replay = new TransferOutcome(recorded, IsReplay: true);
        return replay;
    }

    private async Task<Result<LedgerTransaction>> TransferAsync(
        CreateTransferCommand request, string fingerprint, CancellationToken cancellationToken)
    {
        var source = await accounts.FindForUpdateAsync(request.SourceAccountId, cancellationToken);
        if (source is null)
        {
            return Errors.AccountNotFound(request.SourceAccountId);
        }

        var target = await accounts.FindForUpdateAsync(request.TargetAccountId, cancellationToken);
        if (target is null)
        {
            return Errors.AccountNotFound(request.TargetAccountId);
        }

        var amount = Money.Of(request.Amount, Currency.FromCode(request.Currency));
        return FundsTransfer.Execute(source, target, amount, request.Fx, request.OperationId, fingerprint, timeProvider.GetUtcNow());
    }
}
