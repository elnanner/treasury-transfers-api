using Treasury.Domain;

namespace Treasury.Application.Abstractions;

/// <summary>El ledger solo crece: no hay forma de modificar ni borrar una transacción.</summary>
public interface ILedgerRepository
{
    void Add(LedgerTransaction transaction);
}
