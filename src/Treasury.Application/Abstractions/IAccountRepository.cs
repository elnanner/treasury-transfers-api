using Treasury.Domain;

namespace Treasury.Application.Abstractions;

public interface IAccountRepository
{
    /// <summary>Lee una cuenta solo para consultarla: no queda en seguimiento y no se puede modificar.</summary>
    Task<Account?> FindReadOnlyAsync(string id, CancellationToken cancellationToken);
}
