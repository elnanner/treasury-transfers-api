using Treasury.Application.Transfers;
using Treasury.Domain;
using Treasury.UnitTests.Fakes;

namespace Treasury.UnitTests.Application;

/// <summary>El handler solo, sin mediador ni base: alcanza con fakes porque no abre la transacción ni guarda.</summary>
public class CreateTransferCommandHandlerTests
{
    private static readonly Guid OperationId = Guid.Parse("a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a10");
    private static readonly DateTimeOffset Now = new(2026, 5, 28, 13, 0, 0, TimeSpan.Zero);

    private readonly Account _source = new("ACC-USD-1", Money.Of(10000m, Currency.USD));
    private readonly Account _target = new("ACC-USD-2", Money.Of(500m, Currency.USD));
    private readonly FakeLedgerRepository _ledger = new();

    [Fact]
    public async Task Same_currency_transfer_moves_money_and_records_ledger()
    {
        var result = await HandleAsync("ACC-USD-1", "ACC-USD-2", "USD");

        Assert.False(result.Value.IsReplay);
        Assert.Same(result.Value.Transaction, Assert.Single(_ledger.Transactions));
        Assert.Equal(OperationId, result.Value.Transaction.OperationId);
        Assert.Equal(Now, result.Value.Transaction.CreatedAt);
        Assert.Equal(Money.Of(9900m, Currency.USD), _source.Balance);
        Assert.Equal(Money.Of(600m, Currency.USD), _target.Balance);
    }

    [Theory]
    [InlineData("NOPE", "ACC-USD-2", "USD", "ACCOUNT_NOT_FOUND")]
    [InlineData("ACC-USD-1", "NOPE", "USD", "ACCOUNT_NOT_FOUND")]
    [InlineData("ACC-USD-1", "ACC-USD-2", "ARS", "CURRENCY_MISMATCH")]
    public async Task Rejected_transfer_writes_no_ledger_and_moves_nothing(string source, string target, string currency, string code)
    {
        var result = await HandleAsync(source, target, currency);

        Assert.Equal(code, result.Error.Code);
        Assert.Empty(_ledger.Transactions);
        Assert.Equal(Money.Of(10000m, Currency.USD), _source.Balance);
        Assert.Equal(Money.Of(500m, Currency.USD), _target.Balance);
    }

    private ValueTask<Result<TransferOutcome>> HandleAsync(string source, string target, string currency) =>
        new CreateTransferCommandHandler(new FakeAccountRepository(_source, _target), _ledger, new FixedTimeProvider(Now))
            .Handle(new CreateTransferCommand(OperationId, source, target, 100m, currency), CancellationToken.None);
}
