using DispatchR.Abstractions.Send;
using Treasury.Application.Abstractions;
using Treasury.Domain;

namespace Treasury.Application.Transfers;

/// <summary>
/// Solo coordina: busca las cuentas, le pide la transferencia al dominio y la agrega al ledger. Las reglas están en
/// <see cref="FundsTransfer"/>; guardar y confirmar es trabajo de <c>TransactionBehavior</c>.
/// </summary>
public sealed class CreateTransferCommandHandler(IAccountRepository accounts, ILedgerRepository ledger, TimeProvider timeProvider)
    : IRequestHandler<CreateTransferCommand, ValueTask<Result<TransferOutcome>>>
{
    public async ValueTask<Result<TransferOutcome>> Handle(CreateTransferCommand request, CancellationToken cancellationToken)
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
        var transfer = FundsTransfer.Execute(
            source, target, amount, request.Fx, request.OperationId, timeProvider.GetUtcNow());
        if (!transfer.IsSuccess)
        {
            return transfer.Error;
        }

        ledger.Add(transfer.Value);
        return new TransferOutcome(transfer.Value, IsReplay: false);
    }
}
