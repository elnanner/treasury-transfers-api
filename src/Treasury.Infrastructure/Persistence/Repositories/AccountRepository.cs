using Microsoft.EntityFrameworkCore;
using Treasury.Application.Abstractions;
using Treasury.Domain;

namespace Treasury.Infrastructure.Persistence.Repositories;

public sealed class AccountRepository(TreasuryDbContext dbContext) : IAccountRepository
{
    public Task<Account?> FindReadOnlyAsync(string id, CancellationToken cancellationToken) =>
        dbContext.Accounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    // Con seguimiento: SaveChanges actualiza solo las columnas que cambiaron, sin llamar a Update().
    public Task<Account?> FindForUpdateAsync(string id, CancellationToken cancellationToken) =>
        dbContext.Accounts.SingleOrDefaultAsync(a => a.Id == id, cancellationToken);
}
