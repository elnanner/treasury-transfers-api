using Microsoft.EntityFrameworkCore;
using Npgsql;
using Treasury.Application.Abstractions;
using Treasury.Domain;
using Treasury.Infrastructure.Persistence.Configurations;

namespace Treasury.Infrastructure.Persistence;

public sealed class TreasuryDbContext(DbContextOptions<TreasuryDbContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();

    public DbSet<LedgerTransaction> LedgerTransactions => Set<LedgerTransaction>();

    /// <summary>Único lugar que reconoce una operación repetida. Cualquier otro choque, incluso de otro índice único, es un bug y sigue como está.</summary>
    /// <exception cref="DuplicateOperationException">Otro pedido con el mismo <c>operationId</c> se guardó primero.</exception>
    /// <exception cref="ConcurrencyConflictException">La base deshizo la transacción por un conflicto con otra.</exception>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: LedgerTransactionConfiguration.OperationIdIndex,
        })
        {
            var rejected = ChangeTracker.Entries<LedgerTransaction>().First(entry => entry.State == EntityState.Added);
            throw new DuplicateOperationException(rejected.Entity.OperationId, exception);
        }
        catch (Exception exception) when (PostgresConflict.TryTranslate(exception, out var conflict))
        {
            throw conflict;
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TreasuryDbContext).Assembly);
}
