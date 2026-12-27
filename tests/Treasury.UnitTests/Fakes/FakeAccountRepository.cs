using Treasury.Application.Abstractions;
using Treasury.Domain;

namespace Treasury.UnitTests.Fakes;

internal sealed class FakeAccountRepository(params Account[] accounts) : IAccountRepository
{
    /// <summary>Permite comprobar que un pedido mal formado no llega a la base.</summary>
    public int Queries { get; private set; }

    /// <summary>Corre justo antes de la primera lectura: permite que otro pedido confirme en ese momento exacto.</summary>
    public Action? BeforeFirstQuery { get; set; }

    public Task<Account?> FindReadOnlyAsync(string id, CancellationToken cancellationToken) => FindAsync(id);

    public async Task<(Account? Source, Account? Target)> LockForUpdateAsync(
        string sourceId, string targetId, CancellationToken cancellationToken) =>
        (await FindAsync(sourceId), await FindAsync(targetId));

    private Task<Account?> FindAsync(string id)
    {
        if (Queries++ == 0)
        {
            BeforeFirstQuery?.Invoke();
        }

        return Task.FromResult(accounts.SingleOrDefault(a => a.Id == id && a.Kind == AccountKind.Customer));
    }
}
