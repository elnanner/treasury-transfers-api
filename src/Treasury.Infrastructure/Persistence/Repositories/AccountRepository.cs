using Microsoft.EntityFrameworkCore;
using Treasury.Application.Abstractions;
using Treasury.Domain;

namespace Treasury.Infrastructure.Persistence.Repositories;

public sealed class AccountRepository(TreasuryDbContext dbContext) : IAccountRepository
{
    // Las cuentas puente quedan afuera de las dos consultas: usarlas responde igual que una cuenta inexistente.
    private IQueryable<Account> CustomerAccounts => dbContext.Accounts.Where(a => a.Kind == AccountKind.Customer);

    public Task<Account?> FindReadOnlyAsync(string id, CancellationToken cancellationToken) =>
        CustomerAccounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    // Con seguimiento: SaveChanges actualiza solo las columnas que cambiaron, sin llamar a Update().
    public Task<Account?> FindForUpdateAsync(string id, CancellationToken cancellationToken) =>
        CustomerAccounts.SingleOrDefaultAsync(a => a.Id == id, cancellationToken);
}
