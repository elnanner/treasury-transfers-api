using Treasury.Domain;

namespace Treasury.Application.Abstractions;

/// <summary>Solo devuelve cuentas de clientes: para quien usa la API, una cuenta de sistema no existe.</summary>
public interface IAccountRepository
{
    /// <summary>Lee una cuenta solo para consultarla: no queda en seguimiento y no se puede modificar.</summary>
    Task<Account?> FindReadOnlyAsync(string id, CancellationToken cancellationToken);

    /// <summary>
    /// Lee una cuenta para modificarla: queda en seguimiento y sus cambios se guardan con <see cref="IUnitOfWork"/>.
    /// Todavía no bloquea la fila: dos transferencias simultáneas pueden leer el mismo saldo.
    /// </summary>
    Task<Account?> FindForUpdateAsync(string id, CancellationToken cancellationToken);
}
