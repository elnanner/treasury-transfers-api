using System.Globalization;
using DispatchR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Treasury.Application.Abstractions;
using Treasury.Application.Accounts;
using Treasury.Application.Transfers;
using Treasury.Domain;
using Treasury.Infrastructure.Bootstrap;
using Treasury.UnitTests.Fakes;

namespace Treasury.UnitTests.Application;

/// <summary>
/// El pipeline de producción (AddTreasury) con la base reemplazada por fakes. DispatchR puede ignorar en silencio un
/// behavior mal declarado: si alguno dejara de correr o cambiara de lugar, estos tests fallan.
/// </summary>
public sealed class TransferPipelineTests : IDisposable
{
    private static readonly Guid OperationId = Guid.Parse("a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a10");

    private readonly RecordingLoggerProvider _logs = new();
    private readonly List<string> _steps = [];
    private readonly FakeAccountRepository _accounts = new(
        new Account("ACC-USD-1", Money.Of(10000m, Currency.USD)),
        new Account("ACC-USD-2", Money.Of(500m, Currency.USD)));

    private readonly ServiceProvider _provider;
    private readonly List<LedgerTransaction> _committed = [];
    private readonly TransferCounter _counter = new();
    private Action? _onSave;
    private Action? _onCommit;

    public TransferPipelineTests()
    {
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddProvider(_logs));
        services.AddTreasury(new ConfigurationBuilder().Build());
        services.AddScoped<IAccountRepository>(_ => _accounts);
        services.AddScoped<ILedgerRepository>(_ => new FakeLedgerRepository(_steps, _committed));
        services.AddScoped<IUnitOfWork>(_ => new FakeUnitOfWork(_steps, () => _onSave?.Invoke(), () => _onCommit?.Invoke()));
        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    public void Dispose()
    {
        _counter.Dispose();
        _provider.Dispose();
    }

    [Fact]
    public async Task Behaviors_run_in_configured_order_for_commands_and_skip_transaction_for_queries()
    {
        Assert.True((await SendAsync()).IsSuccess);

        // La transacción envuelve al handler: se abre antes de que toque el ledger y se confirma después.
        Assert.Equal(["begin", "ledger", "save", "commit"], _steps);
        Assert.Equal([1001, 1002], LoggedEvents());
        Assert.Equal(["1 outcome=completed"], _counter.Outcomes);

        _steps.Clear();
        using var scope = _provider.CreateScope();
        var query = await scope.ServiceProvider.GetRequiredService<IMediator>().Send(new GetAccountQuery("ACC-USD-1"), CancellationToken.None);

        Assert.True(query.IsSuccess);
        Assert.Empty(_steps);
        Assert.Equal([1001, 1002, 1000], LoggedEvents());
    }

    [Theory]
    [InlineData("", "ACC-USD-2")]
    [InlineData("ACC-USD-1", "  ")]
    public async Task Malformed_command_is_rejected_before_touching_the_database(string source, string target)
    {
        var result = await SendAsync(source, target);

        Assert.Equal("INVALID_ACCOUNT_ID", result.Error.Code);
        Assert.Equal(ErrorKind.Validation, result.Error.Kind);
        Assert.Empty(_steps);
        Assert.Equal(0, _accounts.Queries);
        Assert.Equal([1001, 1003], LoggedEvents());
    }

    [Theory]
    [InlineData("ACC-USD-1")]
    [InlineData("NOPE")] // se rechaza por la forma del pedido: ni siquiera se pregunta si existe
    public async Task Same_source_and_target_is_rejected(string account)
    {
        var result = await SendAsync(account, account);

        Assert.Equal(("SAME_ACCOUNT", ErrorKind.Validation), (result.Error.Code, result.Error.Kind));
        Assert.Empty(_steps);
        Assert.Equal(0, _accounts.Queries);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1000")]
    [InlineData("950.1234567")] // 7 decimales: se guardan 6, así que se rechaza en vez de redondear
    public async Task Non_positive_or_too_precise_fx_is_invalid(string fx)
    {
        var result = await SendAsync(fx: decimal.Parse(fx, CultureInfo.InvariantCulture));

        Assert.Equal("INVALID_FX", result.Error.Code);
        Assert.Equal(ErrorKind.Validation, result.Error.Kind);
        Assert.Empty(_steps);
        Assert.Equal(0, _accounts.Queries);
    }

    [Theory]
    [InlineData("999999999999.999999", true)] // el máximo que entra en numeric(18,6)
    [InlineData("1000000000000", false)]
    [InlineData("5000000000000000000000000000", false)]
    public void Fx_accepts_the_maximum_and_rejects_the_next_value(string fx, bool accepted)
    {
        var command = new CreateTransferCommand(Guid.NewGuid(), "ACC-USD-1", "ACC-ARS-1", 0.01m, "USD", Parse(fx));

        var result = command.Validate();

        Assert.Equal(accepted, result.IsSuccess);
        if (!accepted)
        {
            Assert.Equal("INVALID_FX", result.Error.Code);
        }
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("1000000000000.01")]
    public Task Non_positive_amount_is_invalid(string amount) =>
        AssertRejectedWithoutQueriesAsync("INVALID_AMOUNT", amount: Parse(amount));

    [Theory]
    [InlineData("10.005", "USD")]
    [InlineData("100.5", "CLP")]
    public Task Too_many_decimals_for_currency_is_invalid_amount(string amount, string currency) =>
        AssertRejectedWithoutQueriesAsync("INVALID_AMOUNT", amount: Parse(amount), currency: currency);

    [Fact]
    public async Task Unknown_currency_and_empty_operation_id_are_validation_errors()
    {
        await AssertRejectedWithoutQueriesAsync("INVALID_CURRENCY", currency: "usd");
        await AssertRejectedWithoutQueriesAsync("INVALID_CURRENCY", currency: "EUR");
        await AssertRejectedWithoutQueriesAsync("INVALID_CURRENCY", currency: "");
        await AssertRejectedWithoutQueriesAsync("INVALID_OPERATION_ID", operationId: Guid.Empty);
        // Con varios campos mal se informa uno solo, siempre en el mismo orden.
        await AssertRejectedWithoutQueriesAsync("INVALID_OPERATION_ID", currency: "EUR", amount: -1m, operationId: Guid.Empty);
        await AssertRejectedWithoutQueriesAsync("INVALID_CURRENCY", currency: "EUR", amount: -1m);
    }

    [Fact]
    public async Task Failed_result_is_not_committed()
    {
        var result = await SendAsync(currency: "ARS");

        Assert.Equal("CURRENCY_MISMATCH", result.Error.Code);
        Assert.Equal(["begin", "rollback"], _steps);
        var rejected = Assert.Single(_logs.Entries, e => e.EventId.Id == 1003);
        Assert.Equal(LogLevel.Information, rejected.Level);
        Assert.Contains("CURRENCY_MISMATCH", rejected.Message, StringComparison.Ordinal);
        Assert.Equal(["1 outcome=rejected code=CURRENCY_MISMATCH"], _counter.Outcomes);
    }

    [Fact]
    public async Task Exception_rolls_back_and_propagates()
    {
        _onSave = () => throw new TimeoutException("database is gone");

        await Assert.ThrowsAsync<TimeoutException>(() => SendAsync());

        Assert.Equal(["begin", "ledger", "save", "rollback"], _steps);
        // El pipeline no la registra: lo hace GlobalExceptionHandler, una sola vez.
        Assert.Equal([1001], LoggedEvents());
        Assert.Empty(_counter.Outcomes);
    }

    [Fact]
    public async Task When_the_commit_fails_the_transfer_is_not_counted_nor_logged_as_completed()
    {
        _onCommit = () => throw new TimeoutException("commit failed");

        await Assert.ThrowsAsync<TimeoutException>(() => SendAsync());

        Assert.Equal(["begin", "ledger", "save", "rollback"], _steps);
        Assert.Equal([1001], LoggedEvents());
        Assert.Empty(_counter.Outcomes);
    }

    [Fact]
    public async Task Replay_adds_nothing_to_the_ledger_and_is_counted_as_replayed()
    {
        _committed.Add((await SendAsync()).Value.Transaction);
        _steps.Clear();

        Assert.True((await SendAsync()).Value.IsReplay);

        Assert.DoesNotContain("ledger", _steps);
        Assert.Equal([1001, 1002, 1001, 1004], LoggedEvents());
        Assert.Equal(["1 outcome=completed", "1 outcome=replayed"], _counter.Outcomes);
    }

    [Fact]
    public async Task Reused_operation_id_is_a_warning_1005_instead_of_1003_and_counts_as_rejected()
    {
        var recorded = (await SendAsync()).Value.Transaction;
        _committed.Add(recorded);
        Clear();

        var result = await SendAsync(amount: 5000m);

        Assert.Equal("IDEMPOTENCY_KEY_REUSED", result.Error.Code);
        Assert.Equal(["begin", "rollback"], _steps);
        Assert.Equal([1001, 1005], LoggedEvents());
        var conflict = Assert.Single(_logs.Entries, e => e.EventId.Id == 1005);
        Assert.Equal((LogLevel.Warning, "IdempotencyConflict"), (conflict.Level, conflict.EventId.Name));
        Assert.Contains($"tx-{recorded.Id}", conflict.Message, StringComparison.Ordinal);
        Assert.Equal(OperationId, conflict.Scope["OperationId"]);
        Assert.DoesNotContain("5000", conflict.Message, StringComparison.Ordinal);
        Assert.Equal(["1 outcome=rejected code=IDEMPOTENCY_KEY_REUSED"], _counter.Outcomes);
    }

    [Fact]
    public async Task Duplicate_operation_is_retried_once_in_a_new_transaction_and_counts_only_as_replayed()
    {
        var winner = (await SendAsync()).Value.Transaction;
        Clear();
        // La otra copia confirma justo antes de que esta guarde: el índice único rechaza a esta.
        _onSave = () =>
        {
            if (_committed.Count == 0)
            {
                _committed.Add(winner);
                throw new DuplicateOperationException(OperationId);
            }
        };

        var result = await SendAsync();

        Assert.True(result.Value.IsReplay);
        Assert.Same(winner, result.Value.Transaction);
        Assert.Equal(["begin", "ledger", "save", "rollback", "clear", "begin", "save", "commit"], _steps);
        Assert.Equal([1001, 1006, 1004], LoggedEvents());
        Assert.Equal(["1 outcome=replayed"], _counter.Outcomes);
    }

    [Fact]
    public async Task Second_duplicate_in_a_row_is_not_retried_again()
    {
        _onSave = () => throw new DuplicateOperationException(OperationId);

        await Assert.ThrowsAsync<DuplicateOperationException>(() => SendAsync());

        Assert.Equal(2, _steps.Count(step => step == "begin"));
        Assert.DoesNotContain("commit", _steps);
        Assert.Empty(_counter.Outcomes);
    }

    // Monto chico: las cuentas falsas no deshacen el débito entre un intento y otro.
    [Fact]
    public async Task Concurrency_conflict_is_retried_in_a_new_transaction_and_counts_once()
    {
        var failures = 1;
        _onSave = () => ThrowConflictWhile(() => failures-- > 0);

        var result = await SendAsync(amount: 100m);

        Assert.False(result.Value.IsReplay);
        Assert.Equal(["begin", "ledger", "save", "rollback", "clear", "begin", "ledger", "save", "commit"], _steps);
        Assert.Equal([1001, 1013, 1002], LoggedEvents());
        Assert.Equal(["1 outcome=completed"], _counter.Outcomes);
    }

    [Fact]
    public async Task Concurrency_conflict_that_persists_is_409_after_three_retries()
    {
        _onSave = () => ThrowConflictWhile(() => true);

        var result = await SendAsync(amount: 100m);

        Assert.Equal(("CONCURRENCY_CONFLICT", ErrorKind.Conflict), (result.Error.Code, result.Error.Kind));
        Assert.Equal(4, _steps.Count(step => step == "begin"));
        Assert.DoesNotContain("commit", _steps);
        Assert.Equal([1001, 1013, 1013, 1013, 1014], LoggedEvents());
        Assert.All(_logs.Entries.Where(e => e.EventId.Id is 1013 or 1014), e => Assert.Equal(LogLevel.Warning, e.Level));
        Assert.Equal(["1 outcome=rejected code=CONCURRENCY_CONFLICT"], _counter.Outcomes);
    }

    [Fact]
    public async Task Exhausted_lock_wait_is_409_without_retries()
    {
        _onSave = () => throw new ConcurrencyConflictException(canRetry: false);

        var result = await SendAsync(amount: 100m);

        Assert.Equal("CONCURRENCY_CONFLICT", result.Error.Code);
        Assert.Equal(["begin", "ledger", "save", "rollback"], _steps);
        Assert.Equal([1001, 1014], LoggedEvents());
    }

    // Los dos reintentos se combinan: un conflicto en el intento que siguió al choque no le quita el suyo al siguiente.
    [Fact]
    public async Task Duplicate_operation_after_a_concurrency_conflict_is_still_a_replay()
    {
        var winner = (await SendAsync(amount: 100m)).Value.Transaction;
        Clear();
        var saves = 0;
        _onSave = () =>
        {
            switch (++saves)
            {
                case 1:
                    throw new DuplicateOperationException(OperationId);
                case 2:
                    throw new ConcurrencyConflictException(canRetry: true);
                case 3:
                    _committed.Add(winner);
                    throw new DuplicateOperationException(OperationId);
                default:
                    break;
            }
        };

        var result = await SendAsync(amount: 100m);

        Assert.True(result.Value.IsReplay);
        Assert.Equal([1001, 1006, 1013, 1006, 1004], LoggedEvents());
    }

    [Fact]
    public async Task Transfer_logs_carry_the_operation_id_and_never_the_amount()
    {
        await SendAsync();

        var started = Assert.Single(_logs.Entries, e => e.EventId.Id == 1001);
        Assert.Contains("ACC-USD-1", started.Message, StringComparison.Ordinal);
        Assert.Contains("ACC-USD-2", started.Message, StringComparison.Ordinal);
        Assert.All(
            _logs.Entries.Where(e => e.EventId.Id is 1001 or 1002),
            e => Assert.Equal(OperationId, e.Scope["OperationId"]));
        Assert.Equal([$"OperationId: {OperationId}"], started.ScopeMessages);
        Assert.DoesNotContain(_logs.Entries, e => e.Message.Contains("4321", StringComparison.Ordinal));
    }

    private static void ThrowConflictWhile(Func<bool> condition)
    {
        if (condition())
        {
            throw new ConcurrencyConflictException(canRetry: true);
        }
    }

    private static decimal Parse(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);

    private async Task AssertRejectedWithoutQueriesAsync(
        string code, string currency = "USD", decimal amount = 4321m, Guid? operationId = null)
    {
        var result = await SendAsync(currency: currency, amount: amount, operationId: operationId);

        Assert.Equal(code, result.Error.Code);
        Assert.Equal(ErrorKind.Validation, result.Error.Kind);
        Assert.Empty(_steps);
        Assert.Equal(0, _accounts.Queries);
    }

    private void Clear()
    {
        _steps.Clear();
        _logs.Entries.Clear();
        _counter.Clear();
    }

    private int[] LoggedEvents() => [.. _logs.Entries.Select(e => e.EventId.Id).Where(id => id is >= 1000 and < 1100)];

    private async Task<Result<TransferOutcome>> SendAsync(string source = "ACC-USD-1", string target = "ACC-USD-2", string currency = "USD", decimal? fx = null, decimal amount = 4321m, Guid? operationId = null)
    {
        using var scope = _provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMediator>()
            .Send(new CreateTransferCommand(operationId ?? OperationId, source, target, amount, currency, fx), CancellationToken.None);
    }
}
