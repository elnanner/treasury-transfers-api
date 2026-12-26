using DispatchR.Abstractions.Send;
using Treasury.Application.Abstractions;
using Treasury.Domain;

namespace Treasury.Application.Transfers;

public sealed record CreateTransferCommand(
    Guid OperationId, string SourceAccountId, string TargetAccountId, decimal Amount, string Currency)
    : IRequest<CreateTransferCommand, ValueTask<Result<TransferOutcome>>>, ICommand
{
    public Result Validate() =>
        string.IsNullOrWhiteSpace(SourceAccountId) || string.IsNullOrWhiteSpace(TargetAccountId)
            ? Errors.InvalidAccountId
            : Result.Success;
}

/// <param name="Transaction">La transacción registrada en el ledger.</param>
/// <param name="IsReplay">La operación ya se había ejecutado y esta vez no movió dinero. Por ahora siempre es <c>false</c>.</param>
public sealed record TransferOutcome(LedgerTransaction Transaction, bool IsReplay);
