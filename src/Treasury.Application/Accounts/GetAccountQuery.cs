using DispatchR.Abstractions.Send;
using Treasury.Domain;

namespace Treasury.Application.Accounts;

public sealed record GetAccountQuery(string AccountId) : IRequest<GetAccountQuery, ValueTask<Result<AccountDto>>>;
