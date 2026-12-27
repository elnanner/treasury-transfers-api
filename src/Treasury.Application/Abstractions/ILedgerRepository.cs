using Treasury.Domain;

namespace Treasury.Application.Abstractions;

/// <summary>El ledger solo crece: no hay forma de modificar ni borrar una transacción.</summary>
public interface ILedgerRepository
{
    /// <summary>Busca, solo para consultarla, la transacción que registró esa operación.</summary>
    Task<LedgerTransaction?> FindByOperationIdAsync(Guid operationId, CancellationToken cancellationToken);

    void Add(LedgerTransaction transaction);
}
