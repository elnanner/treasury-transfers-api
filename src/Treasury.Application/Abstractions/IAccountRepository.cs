using Treasury.Domain;

namespace Treasury.Application.Abstractions;

/// <summary>Solo devuelve cuentas de clientes: para quien usa la API, una cuenta de sistema no existe.</summary>
public interface IAccountRepository
{
    /// <summary>Lee una cuenta solo para consultarla: no queda en seguimiento y no se puede modificar.</summary>
    Task<Account?> FindReadOnlyAsync(string id, CancellationToken cancellationToken);

    /// <summary>
    /// Bloquea las dos cuentas hasta que termine la transacción y las lee para modificarlas: nadie más puede cambiarlas
    /// ni leerlas para lo mismo. Quedan en seguimiento y sus cambios se guardan con <see cref="IUnitOfWork"/>. La que no
    /// existe vuelve en <c>null</c>.
    /// </summary>
    /// <exception cref="ConcurrencyConflictException">Otra transacción retuvo las cuentas demasiado tiempo, o hubo un deadlock.</exception>
    Task<(Account? Source, Account? Target)> LockForUpdateAsync(string sourceId, string targetId, CancellationToken cancellationToken);
}
