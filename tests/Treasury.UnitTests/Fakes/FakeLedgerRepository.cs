using Treasury.Application.Abstractions;
using Treasury.Domain;

namespace Treasury.UnitTests.Fakes;

internal sealed class FakeLedgerRepository(List<string>? steps = null) : ILedgerRepository
{
    public List<LedgerTransaction> Transactions { get; } = [];

    public void Add(LedgerTransaction transaction)
    {
        steps?.Add("ledger");
        Transactions.Add(transaction);
    }
}
