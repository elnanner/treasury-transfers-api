using System.Globalization;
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

    [Fact]
    public async Task Same_operation_twice_does_not_duplicate_and_returns_same_transaction_as_replay()
    {
        var first = await HandleAsync("ACC-USD-1", "ACC-USD-2", "USD", amount: 100m);
        _ledger.Committed.AddRange(_ledger.Transactions);

        var second = await HandleAsync("ACC-USD-1", "ACC-USD-2", "USD", amount: 100.00m);

        Assert.Equal((false, true), (first.Value.IsReplay, second.Value.IsReplay));
        Assert.Same(first.Value.Transaction, second.Value.Transaction);
        Assert.Single(_ledger.Transactions);
        Assert.Equal(Money.Of(9900m, Currency.USD), _source.Balance);
        Assert.Equal(Money.Of(600m, Currency.USD), _target.Balance);
    }

    [Fact]
    public async Task Replay_is_returned_even_if_source_account_no_longer_has_funds()
    {
        await HandleAsync("ACC-USD-2", "ACC-USD-1", "USD", amount: 500m);
        _ledger.Committed.AddRange(_ledger.Transactions);
        Assert.Equal(0m, _target.Balance.Amount);

        var replay = await HandleAsync("ACC-USD-2", "ACC-USD-1", "USD", amount: 500m);

        Assert.True(replay.Value.IsReplay);
    }

    [Fact]
    public async Task Rejected_operation_does_not_consume_the_key()
    {
        var rejected = await HandleAsync("ACC-USD-2", "ACC-USD-1", "USD", amount: 500.01m);
        _target.Credit(Money.Of(0.01m, Currency.USD));

        var retried = await HandleAsync("ACC-USD-2", "ACC-USD-1", "USD", amount: 500.01m);

        Assert.Equal("INSUFFICIENT_FUNDS", rejected.Error.Code);
        Assert.False(retried.Value.IsReplay);
        Assert.Equal(0m, _target.Balance.Amount);
    }

    // Orden forzado: este pedido busca la operación y no la encuentra, la otra copia confirma, y recién ahí este lee las
    // cuentas. Lo que ve lo haría rechazar una transferencia que sí se hizo.
    [Theory]
    [InlineData("INSUFFICIENT_FUNDS")]
    [InlineData("ACCOUNT_FROZEN")]
    [InlineData("ACCOUNT_NOT_FOUND")]
    public async Task Rejection_becomes_replay_if_the_same_operation_was_committed_meanwhile(string rejection)
    {
        var target = new Account("ACC-USD-1", Money.Of(0m, Currency.USD));
        Account[] seenByWinner = [new Account("ACC-USD-2", Money.Of(500m, Currency.USD)), target];
        Account[] seenByLoser = rejection switch
        {
            "INSUFFICIENT_FUNDS" => [new Account("ACC-USD-2", Money.Of(0m, Currency.USD)), target],
            "ACCOUNT_FROZEN" => [new Account("ACC-USD-2", Money.Of(500m, Currency.USD), AccountStatus.Frozen), target],
            _ => [target],
        };
        // Sin la otra copia, este pedido se rechaza de verdad.
        var alone = await HandleAsync("ACC-USD-2", "ACC-USD-1", "USD", accounts: seenByLoser, amount: 500m);
        Assert.Equal(rejection, alone.Error.Code);

        var winner = (await HandleAsync("ACC-USD-2", "ACC-USD-1", "USD", accounts: seenByWinner, amount: 500m)).Value.Transaction;
        var loser = await HandleAsync(
            "ACC-USD-2", "ACC-USD-1", "USD", accounts: seenByLoser, amount: 500m, beforeFirstQuery: () => _ledger.Committed.Add(winner));

        Assert.True(loser.Value.IsReplay);
        Assert.Same(winner, loser.Value.Transaction);
        Assert.Single(_ledger.Transactions);
    }

    [Theory]
    [InlineData("ACC-USD-2", "101", null)]
    [InlineData("ACC-ARS-1", "100", "1000")]
    [InlineData("NOPE", "100", null)]
    public async Task Same_operation_id_with_different_payload_is_IDEMPOTENCY_KEY_REUSED(string target, string amount, string? fx)
    {
        var first = await HandleAsync("ACC-USD-1", "ACC-USD-2", "USD");
        _ledger.Committed.AddRange(_ledger.Transactions);

        var other = await HandleAsync(
            "ACC-USD-1",
            target,
            "USD",
            fx is null ? null : decimal.Parse(fx, CultureInfo.InvariantCulture),
            [_source, _target, new Account("ACC-ARS-1", Money.Of(0m, Currency.ARS))],
            decimal.Parse(amount, CultureInfo.InvariantCulture));

        var reused = Assert.IsType<IdempotencyKeyReusedError>(other.Error);
        Assert.Equal(("IDEMPOTENCY_KEY_REUSED", ErrorKind.Conflict), (reused.Code, reused.Kind));
        Assert.Equal(first.Value.Transaction.Id, reused.RecordedTransactionId);
        Assert.Single(_ledger.Transactions);
        Assert.Equal(Money.Of(9900m, Currency.USD), _source.Balance);
        Assert.Equal(Money.Of(600m, Currency.USD), _target.Balance);
    }

    // Orden forzado: otro pedido con el mismo id confirma entre la búsqueda y la lectura de las cuentas.
    [Fact]
    public async Task Rejection_becomes_conflict_if_another_payload_was_committed_meanwhile()
    {
        var winner = (await HandleAsync("ACC-USD-1", "ACC-USD-2", "USD")).Value.Transaction;

        var loser = await HandleAsync(
            "ACC-USD-2", "ACC-USD-1", "USD", amount: 9999m, beforeFirstQuery: () => _ledger.Committed.Add(winner));

        Assert.Equal("IDEMPOTENCY_KEY_REUSED", loser.Error.Code);
    }

    private ValueTask<Result<TransferOutcome>> HandleAsync(
        string source,
        string target,
        string currency,
        decimal? fx = null,
        Account[]? accounts = null,
        decimal amount = 100m,
        Action? beforeFirstQuery = null) =>
        new CreateTransferCommandHandler(
                new FakeAccountRepository(accounts ?? [_source, _target]) { BeforeFirstQuery = beforeFirstQuery },
                _ledger,
                new FixedTimeProvider(Now))
            .Handle(new CreateTransferCommand(OperationId, source, target, amount, currency, fx), CancellationToken.None);
}
