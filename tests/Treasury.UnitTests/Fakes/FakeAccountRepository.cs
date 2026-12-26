using Treasury.Application.Abstractions;
using Treasury.Domain;

namespace Treasury.UnitTests.Fakes;

internal sealed class FakeAccountRepository(params Account[] accounts) : IAccountRepository
{
    public Task<Account?> FindReadOnlyAsync(string id, CancellationToken cancellationToken) =>
        Task.FromResult(accounts.SingleOrDefault(a => a.Id == id));
}
