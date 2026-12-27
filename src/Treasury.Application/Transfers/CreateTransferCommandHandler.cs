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

        // Antes que las reglas: el reintento de algo que ya pasó se responde igual aunque hoy la cuenta esté congelada.
        if (await FindReplayAsync(request.OperationId, fingerprint, cancellationToken) is { } replay)
        {
            return replay;
        }

        var transfer = await TransferAsync(request, fingerprint, cancellationToken);
        if (!transfer.IsSuccess)
        {
            // Entre la búsqueda y la lectura de las cuentas pudo confirmar otra copia de este pedido. El saldo que vació
            // esa copia haría rechazar una transferencia que sí se hizo. Vale para cualquier rechazo, no solo el saldo.
            return await FindReplayAsync(request.OperationId, fingerprint, cancellationToken) is { } winner
                ? winner
                : transfer.Error;
        }

        ledger.Add(transfer.Value);
        return new TransferOutcome(transfer.Value, IsReplay: false);
    }

    // Con otra huella no es un reintento: sigue como un pedido nuevo y el índice único impide que se guarde.
    private async Task<TransferOutcome?> FindReplayAsync(Guid operationId, string fingerprint, CancellationToken cancellationToken)
    {
        var recorded = await ledger.FindByOperationIdAsync(operationId, cancellationToken);

        return recorded?.RequestFingerprint == fingerprint ? new TransferOutcome(recorded, IsReplay: true) : null;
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
