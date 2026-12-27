using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Treasury.Application.Abstractions;

namespace Treasury.Infrastructure.Persistence;

public sealed class UnitOfWork(TreasuryDbContext dbContext, DatabaseSettings settings) : IUnitOfWork
{
    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken)
    {
        var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        // El límite dura lo que la transacción (true). En la conexión regiría también para las migraciones, y una réplica
        // que espera a que otra migre no arrancaría.
        var milliseconds = settings.LockTimeout.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture);
        await dbContext.Database.ExecuteSqlAsync($"SELECT set_config('lock_timeout', {milliseconds}, true)", cancellationToken);

        return new Transaction(transaction);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);

    public void ClearTracking() => dbContext.ChangeTracker.Clear();

    private sealed class Transaction(IDbContextTransaction transaction) : IUnitOfWorkTransaction
    {
        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            try
            {
                await transaction.CommitAsync(cancellationToken);
            }
            catch (Exception exception) when (PostgresConflict.TryTranslate(exception, out var conflict))
            {
                throw conflict;
            }
        }

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
