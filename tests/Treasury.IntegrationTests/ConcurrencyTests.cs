using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Treasury.Api.Errors;
using Treasury.Infrastructure.Persistence;

namespace Treasury.IntegrationTests;

/// <summary>
/// Muchas transferencias a la vez sobre las mismas cuentas, contra PostgreSQL real. Todas terminan revisando dónde
/// quedó el dinero: que los asientos sumen cero no alcanza, porque un saldo pisado no se nota en el ledger.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ConcurrencyTests : IAsyncLifetime
{
    private const int Created = 201;
    private const int Replayed = 200;
    private const int Rejected = 422;

    private readonly string _connectionString;
    private readonly BeforeInsert _beforeInsert = new();
    private readonly TreasuryFactory _factory;

    public ConcurrencyTests(PostgresFixture postgres)
    {
        _connectionString = postgres.NewDatabase();
        _factory = NewFactory();
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _factory.DisposeAsync().AsTask();

    [Fact]
    public async Task Hundred_concurrent_transfers_all_apply_and_conserve_money()
    {
        using var client = _factory.CreateClient();

        var statuses = await SendAllAsync(client, Enumerable.Repeat(new Transfer("ACC-USD-1", "ACC-USD-2", "10.00"), 100));

        Assert.Equal([(Created, 100)], Count(statuses));
        Assert.Equal("9000.00 1500.00 1000000.00", await BalancesAsync());
        await AssertMoneyIsConsistentAsync(transactions: 100);
    }

    // Los que se cruzan piden las mismas dos filas en orden opuesto: sin un orden fijo se esperarían en círculo.
    [Theory]
    [InlineData("ACC-USD-2", "1.00", "USD", null, "2.00", "USD", null, "10030.00 470.00 1000000.00")]
    [InlineData("ACC-ARS-1", "1.00", "USD", "1000", "2000.00", "ARS", "0.001", "10030.00 500.00 970000.00")]
    public async Task Crossed_transfers_A_to_B_and_B_to_A_do_not_deadlock_and_conserve_money(
        string other, string amount, string currency, string? fx, string amountBack, string currencyBack, string? fxBack, string balances)
    {
        using var client = _factory.CreateClient();
        var there = new Transfer("ACC-USD-1", other, amount, currency, fx);
        var back = new Transfer(other, "ACC-USD-1", amountBack, currencyBack, fxBack);

        var statuses = await SendAllAsync(client, Enumerable.Range(0, 60).Select(i => i % 2 == 0 ? there : back));

        Assert.Equal([(Created, 60)], Count(statuses));
        Assert.Equal(balances, await BalancesAsync());
        await AssertMoneyIsConsistentAsync(transactions: 60);
        // Un deadlock que se resolvió reintentando también es una falla del orden.
        Assert.DoesNotContain(_factory.LoggedEvents, e => e.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task Hundred_transfers_of_10_from_an_account_with_500_apply_exactly_fifty()
    {
        using var client = _factory.CreateClient();

        var statuses = await SendAllAsync(client, Enumerable.Repeat(new Transfer("ACC-USD-2", "ACC-USD-1", "10.00"), 100));

        Assert.Equal([(Created, 50), (Rejected, 50)], Count(statuses));
        Assert.Equal("10500.00 0.00 1000000.00", await BalancesAsync());
        await AssertMoneyIsConsistentAsync(transactions: 50);
    }

    // No depende de la suerte: el segundo pedido llega cuando el primero ya leyó el saldo y todavía no lo escribió.
    [Fact]
    public async Task Overdraw_race_never_produces_negative_balance()
    {
        using var client = _factory.CreateClient();
        var transfer = new Transfer("ACC-USD-2", "ACC-USD-1", "500.00");
        Task<int>? second = null;
        _beforeInsert.Once(async () =>
        {
            second = SendAsync(client, transfer);
            await WaitUntilAsync(async () => second.IsCompleted || await IsSomeoneWaitingForALockAsync());
        });

        var first = await SendAsync(client, transfer);

        Assert.Equal((Created, Rejected), (first, await second!));
        Assert.Equal("10500.00 0.00 1000000.00", await BalancesAsync());
        await AssertMoneyIsConsistentAsync(transactions: 1);
    }

    [Fact]
    public async Task Fifty_concurrent_requests_with_same_operation_id_execute_once()
    {
        using var client = _factory.CreateClient();
        var transfer = new Transfer("ACC-USD-1", "ACC-ARS-1", "100.00", Fx: "1000", OperationId: Guid.NewGuid());

        var statuses = await SendAllAsync(client, Enumerable.Repeat(transfer, 50));

        Assert.Equal([(Replayed, 49), (Created, 1)], Count(statuses));
        Assert.Equal("9900.00 500.00 1100000.00", await BalancesAsync());
        await AssertMoneyIsConsistentAsync(transactions: 1);
    }

    // PostgreSQL admite 100 conexiones: los pedidos que no entran esperan en la API, no fallan con "too many clients".
    [Fact]
    public async Task Concurrent_distinct_posts_all_apply_with_at_most_twenty_connections()
    {
        using var client = _factory.CreateClient();

        var burst = SendAllAsync(client, Enumerable.Repeat(new Transfer("ACC-USD-1", "ACC-USD-2", "1.00"), 200));
        var peak = 0L;
        while (!burst.IsCompleted)
        {
            peak = Math.Max(peak, (long)(await ScalarAsync(
                "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND pid <> pg_backend_pid()"))!);
        }

        Assert.Equal([(Created, 200)], Count(await burst));
        Assert.InRange(peak, 1, 20);
        Assert.Equal("9800.00 700.00 1000000.00", await BalancesAsync());
        await AssertMoneyIsConsistentAsync(transactions: 200);
        Assert.DoesNotContain(_factory.LoggedEvents, e => e.Level >= LogLevel.Warning);
    }

    // Se puede esperar por una cuenta o por otra copia del mismo id que todavía no confirmó, entre otras dos cuentas.
    [Theory]
    [InlineData("SELECT 1 FROM accounts WHERE id = 'ACC-USD-1' FOR UPDATE")]
    [InlineData("""
        INSERT INTO ledger_transactions (id, operation_id, request_fingerprint, status, source_account_id, target_account_id,
            amount_debited, source_currency, amount_credited, target_currency, created_at)
        VALUES (gen_random_uuid(), 'a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a10', '', 'Completed', 'ACC-ARS-1', 'ACC-CLP-1', 1, 'ARS', 1, 'CLP', now())
        """)]
    public async Task Waiting_too_long_is_409_without_retries_and_the_same_request_can_be_sent_again(string blocker)
    {
        await using var factory = NewFactory("00:00:00.300");
        using var client = factory.CreateClient();
        var transfer = new Transfer("ACC-USD-1", "ACC-USD-2", "100.00", OperationId: Guid.Parse("a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a10"));

        await using (var other = await OpenAsync())
        await using (var transaction = await other.BeginTransactionAsync())
        {
            await ExecuteAsync(other, blocker);

            using var response = await PostAsync(client, transfer);

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var body = (await response.Content.ReadFromJsonAsync<ErrorBody>())!;
            Assert.Equal("CONCURRENCY_CONFLICT", body.Code);
            Assert.Contains("moved no money", body.Message, StringComparison.Ordinal);
            Assert.Contains("same operationId", body.Message, StringComparison.Ordinal);
            // Un solo aviso: ni reintentos (1013) ni un Error por una espera agotada.
            var warning = Assert.Single(factory.LoggedEvents, e => e.Level >= LogLevel.Warning);
            Assert.Equal((LogLevel.Warning, 1014), (warning.Level, warning.EventId));
        }

        Assert.Equal("10000.00 500.00 1000000.00", await BalancesAsync());
        await AssertMoneyIsConsistentAsync(transactions: 0);

        Assert.Equal(Created, await SendAsync(client, transfer));
        Assert.Equal("9900.00 600.00 1000000.00", await BalancesAsync());
    }

    // Otro proceso, por ejemplo un ajuste a mano, bloquea las mismas cuentas en el orden inverso.
    [Fact]
    public async Task Deadlock_with_another_process_is_retried_and_applies_once()
    {
        using var client = _factory.CreateClient();
        await using var other = await OpenAsync();
        // PostgreSQL cancela a quien detecta el deadlock. Con esto lo detecta siempre la API.
        await ExecuteAsync(other, "SET deadlock_timeout = '1min'");
        await using var transaction = await other.BeginTransactionAsync();
        await ExecuteAsync(other, "SELECT 1 FROM accounts WHERE id = 'ACC-USD-2' FOR UPDATE");

        var transfer = SendAsync(client, new Transfer("ACC-USD-1", "ACC-USD-2", "100.00"));
        await WaitUntilAsync(IsSomeoneWaitingForALockAsync);
        await ExecuteAsync(other, "SELECT 1 FROM accounts WHERE id = 'ACC-USD-1' FOR UPDATE");
        await transaction.CommitAsync();

        Assert.Equal(Created, await transfer);
        Assert.Equal("9900.00 600.00 1000000.00", await BalancesAsync());
        await AssertMoneyIsConsistentAsync(transactions: 1);
        var warning = Assert.Single(_factory.LoggedEvents, e => e.Level >= LogLevel.Warning);
        Assert.Equal((LogLevel.Warning, 1013), (warning.Level, warning.EventId));
    }

    // El conflicto puede aparecer recién en el COMMIT, con todo ya enviado a la base.
    [Fact]
    public async Task Conflict_that_persists_at_commit_is_409_after_three_retries_and_moves_nothing()
    {
        using var client = _factory.CreateClient();
        await using var connection = await OpenAsync();
        await ExecuteAsync(connection, """
            CREATE FUNCTION fail_on_commit() RETURNS trigger LANGUAGE plpgsql AS
                $$ BEGIN RAISE EXCEPTION 'could not serialize access' USING ERRCODE = '40001'; END $$;
            CREATE CONSTRAINT TRIGGER fail_on_commit AFTER INSERT ON ledger_transactions
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION fail_on_commit();
            """);

        using var response = await PostAsync(client, new Transfer("ACC-USD-1", "ACC-USD-2", "100.00"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("CONCURRENCY_CONFLICT", (await response.Content.ReadFromJsonAsync<ErrorBody>())!.Code);
        Assert.Equal("10000.00 500.00 1000000.00", await BalancesAsync());
        await AssertMoneyIsConsistentAsync(transactions: 0);
        Assert.Equal([1013, 1013, 1013, 1014], _factory.LoggedEvents.Where(e => e.Level >= LogLevel.Warning).Select(e => e.EventId));
    }

    private TreasuryFactory NewFactory(string? lockTimeout = null) => new(
        _connectionString,
        configureServices: services => services.ConfigureDbContext<TreasuryDbContext>(options => options.AddInterceptors(_beforeInsert)),
        lockTimeout: lockTimeout);

    /// <summary>
    /// Por cuenta de cliente, saldo inicial + asientos = saldo final. Además: asientos en cero por moneda, 2 o 4 por
    /// transacción según haya conversión, puentes sin mover y ningún saldo negativo.
    /// </summary>
    private async Task AssertMoneyIsConsistentAsync(int transactions)
    {
        Assert.Null(await ScalarAsync("""
            SELECT string_agg(a.id || ': ' || s.initial + coalesce(e.moved, 0) || ' <> ' || a.balance, '; ')
            FROM accounts a
            JOIN (VALUES ('ACC-USD-1', 10000), ('ACC-USD-2', 500), ('ACC-ARS-1', 1000000), ('ACC-CLP-1', 0), ('ACC-FROZEN', 9999)) s (id, initial)
                ON s.id = a.id
            LEFT JOIN (SELECT account_id, sum(CASE direction WHEN 'Credit' THEN amount ELSE -amount END) AS moved
                FROM ledger_entries GROUP BY account_id) e ON e.account_id = a.id
            WHERE s.initial + coalesce(e.moved, 0) <> a.balance
            """) as string);
        Assert.Equal((long)transactions, await ScalarAsync("SELECT count(*) FROM ledger_transactions"));
        Assert.Equal(0L, await ScalarAsync("""
            SELECT count(*) FROM (SELECT currency FROM ledger_entries GROUP BY currency
                HAVING sum(CASE direction WHEN 'Credit' THEN amount ELSE -amount END) <> 0) unbalanced
            """));
        Assert.Equal(0L, await ScalarAsync("""
            SELECT count(*) FROM ledger_transactions t
            WHERE (SELECT count(*) FROM ledger_entries e WHERE e.transaction_id = t.id) <> CASE WHEN t.fx_rate IS NULL THEN 2 ELSE 4 END
            """));
        Assert.Equal(0L, await ScalarAsync("SELECT count(*) FROM accounts WHERE balance < 0 OR (kind = 'FxBridge' AND (balance <> 0 OR version <> 0))"));
    }

    /// <summary>Saldos de ACC-USD-1, ACC-USD-2 y ACC-ARS-1.</summary>
    private async Task<string?> BalancesAsync() =>
        (string?)await ScalarAsync("""
            SELECT string_agg(round(balance, 2)::text, ' ' ORDER BY array_position(ARRAY['ACC-USD-1', 'ACC-USD-2', 'ACC-ARS-1'], id::text))
            FROM accounts WHERE id IN ('ACC-USD-1', 'ACC-USD-2', 'ACC-ARS-1')
            """);

    private async Task<bool> IsSomeoneWaitingForALockAsync() =>
        (long)(await ScalarAsync(
            "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'"))! > 0;

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!await condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    private static (int Status, int Count)[] Count(int[] statuses) =>
        [.. statuses.GroupBy(status => status).OrderBy(group => group.Key).Select(group => (group.Key, group.Count()))];

    private static Task<int[]> SendAllAsync(HttpClient client, IEnumerable<Transfer> transfers) =>
        Task.WhenAll(transfers.Select(transfer => SendAsync(client, transfer)));

    private static async Task<int> SendAsync(HttpClient client, Transfer transfer)
    {
        using var response = await PostAsync(client, transfer);
        return (int)response.StatusCode;
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, Transfer transfer)
    {
        var fxField = transfer.Fx is null ? "" : $",\"fx\":{transfer.Fx}";
        using var content = new StringContent(
            $$"""{"operationId":"{{transfer.OperationId ?? Guid.NewGuid()}}","sourceAccountId":"{{transfer.Source}}","targetAccountId":"{{transfer.Target}}","amount":{{transfer.Amount}},"currency":"{{transfer.Currency}}"{{fxField}}}""",
            Encoding.UTF8,
            "application/json");
        return await client.PostAsync("/transfers", content);
    }

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<object?> ScalarAsync(string sql)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }

    /// <summary>Sin <paramref name="OperationId"/>, cada envío usa uno nuevo.</summary>
    private sealed record Transfer(string Source, string Target, string Amount, string Currency = "USD", string? Fx = null, Guid? OperationId = null);

    /// <summary>Ejecuta una acción una sola vez, cuando un pedido ya leyó las cuentas y está por escribir.</summary>
    private sealed class BeforeInsert : DbCommandInterceptor
    {
        private Func<Task>? _action;

        public void Once(Func<Task> action) => _action = action;

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("INSERT INTO ledger_transactions", StringComparison.Ordinal)
                && Interlocked.Exchange(ref _action, null) is { } action)
            {
                await action();
            }

            return result;
        }
    }
}
