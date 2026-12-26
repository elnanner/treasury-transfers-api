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

    [Fact]
    public async Task Insufficient_funds_writes_no_ledger_and_moves_nothing()
    {
        var result = await HandleAsync("ACC-USD-2", "ACC-USD-1", "USD", amount: 500.01m);

        Assert.Equal("INSUFFICIENT_FUNDS", result.Error.Code);
        Assert.Empty(_ledger.Transactions);
        Assert.Equal(Money.Of(10000m, Currency.USD), _source.Balance);
        Assert.Equal(Money.Of(500m, Currency.USD), _target.Balance);
    }

    [Theory]
    [InlineData("ACC-XXX", "ACC-USD-2")]
    [InlineData("ACC-USD-1", "ACC-XXX")]
    public async Task Unknown_accounts_return_not_found(string source, string target)
    {
        var result = await HandleAsync(source, target, "USD");

        Assert.Equal(("ACCOUNT_NOT_FOUND", ErrorKind.NotFound), (result.Error.Code, result.Error.Kind));
        Assert.Contains("ACC-XXX", result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_ledger.Transactions);
    }

    [Theory]
    [InlineData("ACC-FROZEN", "ACC-USD-2")]
    [InlineData("ACC-USD-1", "ACC-FROZEN")]
    public async Task Frozen_source_or_target_is_rejected_without_mutation(string source, string target)
    {
        var frozen = new Account("ACC-FROZEN", Money.Of(9999m, Currency.USD), AccountStatus.Frozen);

        var result = await HandleAsync(source, target, "USD", null, [_source, _target, frozen]);

        Assert.Equal("ACCOUNT_FROZEN", result.Error.Code);
        Assert.Empty(_ledger.Transactions);
        Assert.Equal(Money.Of(10000m, Currency.USD), _source.Balance);
        Assert.Equal(Money.Of(500m, Currency.USD), _target.Balance);
        Assert.Equal((Money.Of(9999m, Currency.USD), 0L), (frozen.Balance, frozen.Version));
    }

    [Fact]
    public async Task Bridge_accounts_balance_is_never_mutated()
    {
        var pesos = new Account("ACC-ARS-1", Money.Of(1000000m, Currency.ARS));
        var dollarBridge = Account.FxBridge(Currency.USD);
        var pesoBridge = Account.FxBridge(Currency.ARS);

        var result = await HandleAsync("ACC-USD-1", "ACC-ARS-1", "USD", 1000m, [_source, pesos, dollarBridge, pesoBridge]);

        Assert.Equal(4, result.Value.Transaction.Entries.Count);
        Assert.Equal((0m, 0L), (dollarBridge.Balance.Amount, dollarBridge.Version));
        Assert.Equal((0m, 0L), (pesoBridge.Balance.Amount, pesoBridge.Version));
    }

    [Theory]
    [InlineData("FX-BRIDGE-USD", "ACC-USD-2")]
    [InlineData("ACC-USD-1", "FX-BRIDGE-USD")]
    public async Task Bridge_account_cannot_be_source_or_target(string source, string target)
    {
        var result = await HandleAsync(source, target, "USD", null, [_source, _target, Account.FxBridge(Currency.USD)]);

        Assert.Equal("ACCOUNT_NOT_FOUND", result.Error.Code);
        Assert.Empty(_ledger.Transactions);
    }

    private ValueTask<Result<TransferOutcome>> HandleAsync(
        string source, string target, string currency, decimal? fx = null, Account[]? accounts = null, decimal amount = 100m) =>
        new CreateTransferCommandHandler(
                new FakeAccountRepository(accounts ?? [_source, _target]), _ledger, new FixedTimeProvider(Now))
            .Handle(new CreateTransferCommand(OperationId, source, target, amount, currency, fx), CancellationToken.None);
}
