using Treasury.Application.Abstractions;
using Treasury.Domain;

namespace Treasury.UnitTests.Fakes;

/// <summary>Como la base, separa lo que este pedido agregó de lo que ya está confirmado y una búsqueda puede encontrar.</summary>
internal sealed class FakeLedgerRepository(List<string>? steps = null, List<LedgerTransaction>? committed = null) : ILedgerRepository
{
    public List<LedgerTransaction> Transactions { get; } = [];

    public List<LedgerTransaction> Committed { get; } = committed ?? [];

    public Task<LedgerTransaction?> FindByOperationIdAsync(Guid operationId, CancellationToken cancellationToken) =>
        Task.FromResult(Committed.SingleOrDefault(t => t.OperationId == operationId));

    public void Add(LedgerTransaction transaction)
    {
        steps?.Add("ledger");
        Transactions.Add(transaction);
    }
}
