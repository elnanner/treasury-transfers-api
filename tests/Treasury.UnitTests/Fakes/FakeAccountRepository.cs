using Treasury.Application.Abstractions;
using Treasury.Domain;

namespace Treasury.UnitTests.Fakes;

internal sealed class FakeAccountRepository(params Account[] accounts) : IAccountRepository
{
    /// <summary>Permite comprobar que un pedido mal formado no llega a la base.</summary>
    public int Queries { get; private set; }

    public Task<Account?> FindReadOnlyAsync(string id, CancellationToken cancellationToken) => FindAsync(id);

    public Task<Account?> FindForUpdateAsync(string id, CancellationToken cancellationToken) => FindAsync(id);

    private Task<Account?> FindAsync(string id)
    {
        Queries++;
        return Task.FromResult(accounts.SingleOrDefault(a => a.Id == id && a.Kind == AccountKind.Customer));
    }
}
