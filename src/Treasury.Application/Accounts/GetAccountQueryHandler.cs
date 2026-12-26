using DispatchR.Abstractions.Send;
using Treasury.Application.Abstractions;
using Treasury.Domain;

namespace Treasury.Application.Accounts;

public sealed class GetAccountQueryHandler(IAccountRepository accounts)
    : IRequestHandler<GetAccountQuery, ValueTask<Result<AccountDto>>>
{
    public async ValueTask<Result<AccountDto>> Handle(GetAccountQuery request, CancellationToken cancellationToken)
    {
        var account = await accounts.FindReadOnlyAsync(request.AccountId, cancellationToken);

        return account is null
            ? Errors.AccountNotFound(request.AccountId)
            : new AccountDto(account.Id, account.Currency.Code, account.Balance.Amount, account.Status.ToString().ToUpperInvariant());
    }
}
