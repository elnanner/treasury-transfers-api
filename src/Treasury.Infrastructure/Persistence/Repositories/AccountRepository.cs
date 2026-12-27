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

    // Siempre por id: A→B y B→A piden primero la misma fila, y nunca se esperan en círculo. Las cuentas no se leen antes,
    // porque EF devolvería esa copia vieja en vez del saldo ya bloqueado. El filtro va en el mismo SQL: si se agregara con
    // Where, EF dejaría el FOR UPDATE en una subconsulta y bloquearía también las puentes.
    // Con seguimiento: SaveChanges actualiza solo las columnas que cambiaron, sin llamar a Update().
    public async Task<(Account? Source, Account? Target)> LockForUpdateAsync(
        string sourceId, string targetId, CancellationToken cancellationToken)
    {
        string[] ids = [sourceId, targetId];
        try
        {
            var locked = await dbContext.Accounts
                .FromSql($"SELECT * FROM accounts WHERE id = ANY({ids}) AND kind = {nameof(AccountKind.Customer)} ORDER BY id FOR UPDATE")
                .ToListAsync(cancellationToken);

            return (locked.SingleOrDefault(a => a.Id == sourceId), locked.SingleOrDefault(a => a.Id == targetId));
        }
        catch (Exception exception) when (PostgresConflict.TryTranslate(exception, out var conflict))
        {
            throw conflict;
        }
    }
}
