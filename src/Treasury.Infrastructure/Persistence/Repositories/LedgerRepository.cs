using Treasury.Application.Abstractions;
using Treasury.Domain;

namespace Treasury.Infrastructure.Persistence.Repositories;

public sealed class LedgerRepository(TreasuryDbContext dbContext) : ILedgerRepository
{
    public void Add(LedgerTransaction transaction) => dbContext.LedgerTransactions.Add(transaction);
}
