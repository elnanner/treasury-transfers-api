using Microsoft.EntityFrameworkCore;
using Treasury.Application.Abstractions;
using Treasury.Domain;

namespace Treasury.Infrastructure.Persistence.Repositories;

public sealed class LedgerRepository(TreasuryDbContext dbContext) : ILedgerRepository
{
    public Task<LedgerTransaction?> FindByOperationIdAsync(Guid operationId, CancellationToken cancellationToken) =>
        dbContext.LedgerTransactions.AsNoTracking().SingleOrDefaultAsync(t => t.OperationId == operationId, cancellationToken);

    public void Add(LedgerTransaction transaction) => dbContext.LedgerTransactions.Add(transaction);
}
