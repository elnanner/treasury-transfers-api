using Microsoft.EntityFrameworkCore;
using Treasury.Domain;

namespace Treasury.Infrastructure.Persistence;

public sealed class TreasuryDbContext(DbContextOptions<TreasuryDbContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<LedgerTransaction> LedgerTransactions => Set<LedgerTransaction>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TreasuryDbContext).Assembly);
}
