using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Treasury.Api.Errors;
using Treasury.Application.Transfers;
using Treasury.Infrastructure.Persistence;

namespace Treasury.IntegrationTests;

/// <summary>
/// La misma operación enviada más de una vez, contra PostgreSQL real. Las carreras no dependen de la suerte: un
/// interceptor frena a un pedido en un comando elegido y deja que el otro termine en ese momento.
/// </summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class IdempotencyTests : IAsyncLifetime
{
    private const string OperationIdIndex = "IX_ledger_transactions_operation_id";

    private static readonly Guid OperationId = Guid.Parse("a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a10");

    private readonly string _connectionString;
    private readonly CommandGate _gate = new();
    private readonly TreasuryFactory _factory;

    public IdempotencyTests(PostgresFixture postgres)
    {
        _connectionString = postgres.NewDatabase();
        _factory = new TreasuryFactory(
            _connectionString,
            configureServices: services => services.ConfigureDbContext<TreasuryDbContext>(options => options.AddInterceptors(_gate)));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _factory.DisposeAsync().AsTask();

    [Fact]
    public async Task Replay_returns_200_with_header_and_same_body()
    {
        using var client = _factory.CreateClient();

        using var first = await PostAsync(client, amount: "100");
        using var replay = await PostAsync(client, amount: "100.00");

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.OK), (first.StatusCode, replay.StatusCode));
        Assert.False(first.Headers.Contains("Idempotent-Replayed"));
        Assert.Equal(["true"], replay.Headers.GetValues("Idempotent-Replayed"));
        // El texto completo: mismo id, montos con los mismos decimales y misma fecha.
        Assert.Equal(await first.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        Assert.Equal("9900.0000 600.0000 1", await MoneyAsync());
        Assert.Equal([1001, 1002, 1001, 1004], TransferEvents());
    }

    [Fact]
    public async Task Cross_currency_replay_returns_the_same_body()
    {
        using var client = _factory.CreateClient();

        using var first = await PostAsync(client, target: "ACC-CLP-1", amount: "1.00", fx: "950.7");
        using var replay = await PostAsync(client, target: "ACC-CLP-1", amount: "1", fx: "950.700");

        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(await first.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Replay_works_after_the_source_is_emptied_and_frozen()
    {
        using var client = _factory.CreateClient();
        using var first = await PostAsync(client, "ACC-USD-2", "ACC-USD-1", "500");
        await ExecuteAsync("UPDATE accounts SET status = 'Frozen' WHERE id = 'ACC-USD-2'");

        using var replay = await PostAsync(client, "ACC-USD-2", "ACC-USD-1", "500");

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.OK), (first.StatusCode, replay.StatusCode));
        Assert.Equal("10500.0000 0.0000 1", await MoneyAsync());
    }

    // Caso 1: las dos copias llegan a guardar. B ya buscó la operación y está por bloquear las cuentas cuando A confirma.
    // El saldo alcanza para las dos, así que ninguna regla frena a B: solo la frena el índice único.
    [Fact]
    public async Task Loser_of_the_unique_index_race_answers_200_with_the_winner()
    {
        using var client = _factory.CreateClient();
        HttpResponseMessage? winner = null;
        _gate.BeforeFirst("FROM accounts", async () => winner = await PostAsync(client));

        using var loser = await PostAsync(client);

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.OK), (winner!.StatusCode, loser.StatusCode));
        Assert.Equal(await winner.Content.ReadAsStringAsync(), await loser.Content.ReadAsStringAsync());
        Assert.Equal("9900.0000 600.0000 1", await MoneyAsync());
        // Un inicio por pedido y un solo resultado por pedido: el intento que chocó no figura como completado.
        Assert.Equal([1001, 1001, 1002, 1006, 1004], TransferEvents());
        Assert.DoesNotContain(_factory.LoggedEvents, e => e.Level >= LogLevel.Warning);
        winner.Dispose();
    }

    // Caso 2: B busca la operación y no la encuentra, A confirma, y recién entonces B lee las cuentas. Es lo habitual con
    // el bloqueo: B espera la fila que tiene A. El rechazo que sacaría de esa lectura es falso: la transferencia se hizo.
    [Theory]
    [InlineData("INSUFFICIENT_FUNDS", null)]
    [InlineData("ACCOUNT_FROZEN", "UPDATE accounts SET status = 'Frozen' WHERE id = 'ACC-USD-2'")]
    [InlineData("ACCOUNT_NOT_FOUND", "UPDATE accounts SET kind = 'FxBridge' WHERE id = 'ACC-USD-2'")]
    public async Task Rejection_caused_by_reading_after_the_winner_commits_is_a_replay(string rejection, string? afterWinner)
    {
        using var client = _factory.CreateClient();
        HttpResponseMessage? winner = null;
        string[] sentByLoserBefore = [];
        _gate.BeforeFirst("FROM accounts", async () =>
        {
            sentByLoserBefore = [.. _gate.Commands];
            Assert.Equal("10000.0000 500.0000 0", await MoneyAsync());
            winner = await PostAsync(client, "ACC-USD-2", "ACC-USD-1", "500");
            if (afterWinner is not null)
            {
                await ExecuteAsync(afterWinner);
            }
        });

        using var loser = await PostAsync(client, "ACC-USD-2", "ACC-USD-1", "500");

        // Antes de que A empezara, B ya había buscado la operación y todavía no había leído ninguna cuenta.
        Assert.Contains("FROM ledger_transactions", Assert.Single(sentByLoserBefore), StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.OK), (winner!.StatusCode, loser.StatusCode));
        Assert.Equal(await winner.Content.ReadAsStringAsync(), await loser.Content.ReadAsStringAsync());
        Assert.Equal("10500.0000 0.0000 1", await MoneyAsync());
        Assert.Equal([1001, 1001, 1002, 1004], TransferEvents());
        winner.Dispose();

        // Con otro id, la misma situación es un rechazo de verdad.
        using var other = await PostAsync(client, "ACC-USD-2", "ACC-USD-1", "500", operationId: Guid.NewGuid());
        Assert.Equal(rejection, (await other.Content.ReadFromJsonAsync<ErrorBody>())!.Code);
    }

    [Fact]
    public async Task Concurrent_posts_with_same_key_yield_one_201_rest_200_and_single_debit()
    {
        using var client = _factory.CreateClient();

        // Vaciar la cuenta es lo más exigente: quien lea tarde ve saldo cero.
        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => PostAsync(client, "ACC-USD-2", "ACC-USD-1", "500")));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(19, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        var bodies = await Task.WhenAll(responses.Select(r => r.Content.ReadAsStringAsync()));
        Assert.Single(bodies.Distinct());
        Assert.Equal("10500.0000 0.0000 1", await MoneyAsync());
        Assert.Equal(2L, await ScalarAsync("SELECT count(*) FROM ledger_entries"));
        Assert.DoesNotContain(_factory.LoggedEvents, e => e.Level >= LogLevel.Warning);
        Array.ForEach(responses, r => r.Dispose());
    }

    // La base: USD 100 de ACC-USD-1 a ACC-ARS-1 con fx 1000. Cada caso cambia una sola cosa.
    [Theory]
    [InlineData("ACC-ARS-1", "5000", "1000")] // monto
    [InlineData("ACC-CLP-1", "100", "1000")] // solo el destino: por sí solo sería una transferencia válida
    [InlineData("ACC-ARS-1", "100", "1001")] // solo el fx
    [InlineData("ACC-ARS-1", "100", null)] // sin fx: es conflicto antes que FX_REQUIRED
    [InlineData("ACC-USD-2", "100", "1000")] // antes que FX_NOT_ALLOWED
    [InlineData("NOPE", "100", "1000")] // antes que ACCOUNT_NOT_FOUND
    [InlineData("ACC-FROZEN", "100", "1000")] // antes que ACCOUNT_FROZEN
    [InlineData("ACC-ARS-1", "999999", "1000")] // antes que INSUFFICIENT_FUNDS
    public async Task Same_operation_id_with_different_payload_is_409(string target, string amount, string? fx)
    {
        using var client = _factory.CreateClient();
        using var first = await PostAsync(client, target: "ACC-ARS-1", amount: "100", fx: "1000");
        var recorded = (await first.Content.ReadFromJsonAsync<TransferBody>())!.Id;

        using var other = await PostAsync(client, target: target, amount: amount, fx: fx);

        await AssertKeyReusedAsync(other);
        Assert.Equal("9900.0000 500.0000 1", await MoneyAsync());
        Assert.Equal(4L, await ScalarAsync("SELECT count(*) FROM ledger_entries"));
        Assert.Equal([1001, 1002, 1001, 1005], TransferEvents());
        AssertOnlyWarningIsTheConflict(recorded);
    }

    // Las dos llegan a guardar: B ya buscó y está por bloquear las cuentas cuando A confirma. Choca el índice único.
    [Fact]
    public async Task Loser_of_the_unique_index_race_with_another_payload_answers_409()
    {
        using var client = _factory.CreateClient();
        HttpResponseMessage? winner = null;
        _gate.BeforeFirst("FROM accounts", async () => winner = await PostAsync(client, amount: "100"));

        using var loser = await PostAsync(client, amount: "5000");

        Assert.Equal(HttpStatusCode.Created, winner!.StatusCode);
        await AssertKeyReusedAsync(loser);
        Assert.Equal("9900.0000 600.0000 1", await MoneyAsync());
        Assert.Equal([1001, 1001, 1002, 1006, 1005], TransferEvents());
        AssertOnlyWarningIsTheConflict((await winner.Content.ReadFromJsonAsync<TransferBody>())!.Id);
        winner.Dispose();
    }

    // Entre otras dos cuentas no hay ninguna fila en común: el bloqueo no pone en fila a los dos pedidos, y A puede
    // confirmar cuando B ya bloqueó las suyas y está por escribir.
    [Fact]
    public async Task Loser_of_the_unique_index_race_between_other_accounts_answers_409()
    {
        using var client = _factory.CreateClient();
        HttpResponseMessage? winner = null;
        _gate.BeforeFirst("INSERT INTO ledger_transactions", async () => winner = await PostAsync(client, target: "ACC-ARS-1", fx: "1000"));

        using var loser = await PostAsync(client, "ACC-USD-2", "ACC-CLP-1", fx: "950");

        Assert.Equal(HttpStatusCode.Created, winner!.StatusCode);
        await AssertKeyReusedAsync(loser);
        Assert.Equal("9900.0000 500.0000 1", await MoneyAsync());
        Assert.Equal([1001, 1001, 1002, 1006, 1005], TransferEvents());
        winner.Dispose();
    }

    // B busca y no encuentra, A confirma y vacía la cuenta, B la lee. La regla diría INSUFFICIENT_FUNDS y escondería
    // que el id ya se usó.
    [Fact]
    public async Task Rejection_after_another_payload_committed_is_409()
    {
        using var client = _factory.CreateClient();
        HttpResponseMessage? winner = null;
        _gate.BeforeFirst("FROM accounts", async () => winner = await PostAsync(client, "ACC-USD-2", "ACC-USD-1", "500"));

        using var loser = await PostAsync(client, "ACC-USD-2", "ACC-USD-1", "400");

        Assert.Equal(HttpStatusCode.Created, winner!.StatusCode);
        await AssertKeyReusedAsync(loser);
        Assert.Equal("10500.0000 0.0000 1", await MoneyAsync());
        Assert.Equal([1001, 1001, 1002, 1005], TransferEvents());
        winner.Dispose();
    }

    [Fact]
    public async Task Concurrent_posts_with_same_key_and_two_amounts_yield_one_201_and_no_500()
    {
        using var client = _factory.CreateClient();

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 20).Select(async i =>
            {
                var amount = i % 2 == 0 ? "100" : "200";
                return (Amount: amount, Response: await PostAsync(client, amount: amount));
            }));

        var winner = Assert.Single(responses, r => r.Response.StatusCode == HttpStatusCode.Created).Amount;
        Assert.All(
            responses.Where(r => r.Response.StatusCode != HttpStatusCode.Created),
            r => Assert.Equal(r.Amount == winner ? HttpStatusCode.OK : HttpStatusCode.Conflict, r.Response.StatusCode));
        Assert.Equal(winner == "100" ? "9900.0000 600.0000 1" : "9800.0000 700.0000 1", await MoneyAsync());
        Assert.DoesNotContain(_factory.LoggedEvents, e => e.Level >= LogLevel.Error);
        Array.ForEach(responses, r => r.Response.Dispose());
    }

    // Otro índice único que choca no es un reintento del cliente: es un bug propio.
    [Fact]
    public async Task Violation_of_another_unique_index_is_500_without_a_retry()
    {
        using var client = _factory.CreateClient();
        await ExecuteAsync("CREATE UNIQUE INDEX ux_other ON ledger_transactions (source_account_id)");
        using var first = await PostAsync(client);

        using var second = await PostAsync(client, operationId: Guid.NewGuid());

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.InternalServerError), (first.StatusCode, second.StatusCode));
        Assert.Equal("9900.0000 600.0000 1", await MoneyAsync());
        Assert.Equal([1001, 1002, 1001], TransferEvents());
        var error = Assert.Single(_factory.LoggedEvents, e => e.Level >= LogLevel.Warning);
        Assert.Equal((LogLevel.Error, 1007), (error.Level, error.EventId));
    }

    // La migración repite en SQL la fórmula de C#: si difieren, un reintento de una operación vieja no se reconoce.
    [Fact]
    public async Task Migration_gives_old_rows_the_fingerprint_of_their_request()
    {
        CreateTransferCommand[] old =
        [
            new(OperationId, "ACC-USD-1", "ACC-USD-2", 100.00m, "USD"),
            new(Guid.NewGuid(), "ACC-USD-1", "ACC-USD-2", 0.01m, "USD"),
            new(Guid.NewGuid(), "ACC-USD-1", "ACC-USD-2", 1234.50m, "USD"),
            new(Guid.NewGuid(), "ACC-USD-1", "ACC-USD-2", 1_000_000_000_000m, "USD"),
            new(Guid.NewGuid(), "ACC-USD-1", "ACC-ARS-1", 100m, "USD", 1000m),
            new(Guid.NewGuid(), "ACC-USD-1", "ACC-CLP-1", 1m, "USD", 950.7m),
            new(Guid.NewGuid(), "ACC-CLP-1", "ACC-USD-1", 1_000_000m, "CLP", 0.000001m),
        ];
        await using var context = NewContext();
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync("AddBalanceCheck");
        foreach (var command in old)
        {
            await InsertOldTransactionAsync(command);
        }

        await migrator.MigrateAsync();

        foreach (var command in old)
        {
            Assert.Equal(
                command.Fingerprint(),
                await ScalarAsync($"SELECT request_fingerprint FROM ledger_transactions WHERE operation_id = '{command.OperationId}'"));
        }

        // De punta a punta: el reintento de una operación anterior a la migración es un replay.
        using var client = _factory.CreateClient();
        using var replay = await PostAsync(client, amount: "100");
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal("10000.0000 500.0000 7", await MoneyAsync());
    }

    [Fact]
    public async Task Migration_with_repeated_operation_ids_stops_the_start_and_deletes_nothing()
    {
        await using var context = NewContext();
        await context.GetService<IMigrator>().MigrateAsync("AddBalanceCheck");
        var command = new CreateTransferCommand(OperationId, "ACC-USD-1", "ACC-USD-2", 100m, "USD");
        await InsertOldTransactionAsync(command);
        await InsertOldTransactionAsync(command);

        var error = Assert.Throws<PostgresException>(() => _factory.CreateClient());

        Assert.Equal((PostgresErrorCodes.UniqueViolation, OperationIdIndex), (error.SqlState, error.ConstraintName));
        // El README le pide al usuario que busque este nombre en el log.
        Assert.Contains(OperationIdIndex, error.Message, StringComparison.Ordinal);
        var critical = Assert.Single(_factory.LoggedEvents, e => e.Level >= LogLevel.Warning);
        Assert.Equal((LogLevel.Critical, 1008), (critical.Level, critical.EventId));
        Assert.Equal(2L, await ScalarAsync("SELECT count(*) FROM ledger_transactions"));
        Assert.Equal(0L, await ScalarAsync("SELECT count(*) FROM information_schema.columns WHERE column_name = 'request_fingerprint'"));
        Assert.Contains("AddBalanceCheck", (await context.Database.GetAppliedMigrationsAsync()).Last(), StringComparison.Ordinal);
    }

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client,
        string source = "ACC-USD-1",
        string target = "ACC-USD-2",
        string amount = "100.00",
        string? fx = null,
        Guid? operationId = null)
    {
        // JSON a mano para controlar los decimales que se envían.
        var fxField = fx is null ? "" : $",\"fx\":{fx}";
        using var content = new StringContent(
            $$"""{"operationId":"{{operationId ?? OperationId}}","sourceAccountId":"{{source}}","targetAccountId":"{{target}}","amount":{{amount}},"currency":"USD"{{fxField}}}""",
            System.Text.Encoding.UTF8,
            "application/json");
        return await client.PostAsync("/transfers", content);
    }

    private static async Task AssertKeyReusedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.False(response.Headers.Contains("Idempotent-Replayed"));
        Assert.Equal("IDEMPOTENCY_KEY_REUSED", (await response.Content.ReadFromJsonAsync<ErrorBody>())!.Code);
    }

    /// <summary>De Warning para arriba sale solo el 1005, y nombra la transacción que usó el id primero.</summary>
    private void AssertOnlyWarningIsTheConflict(string recordedTransactionId)
    {
        var warning = Assert.Single(_factory.LoggedEvents, e => e.Level >= LogLevel.Warning);
        Assert.Equal((LogLevel.Warning, 1005), (warning.Level, warning.EventId));
        Assert.Contains(recordedTransactionId, warning.Message, StringComparison.Ordinal);
    }

    private sealed record TransferBody(string Id);

    /// <summary>Saldo de ACC-USD-1, saldo de ACC-USD-2 y cantidad de transacciones del ledger.</summary>
    private async Task<string?> MoneyAsync() =>
        (string?)await ScalarAsync("""
            SELECT concat_ws(' ', (SELECT balance FROM accounts WHERE id = 'ACC-USD-1'), (SELECT balance FROM accounts WHERE id = 'ACC-USD-2'),
                (SELECT count(*) FROM ledger_transactions))
            """);

    private int[] TransferEvents() => [.. _factory.LoggedEvents.Select(e => e.EventId).Where(id => id is >= 1001 and <= 1006)];

    private TreasuryDbContext NewContext() =>
        new(new DbContextOptionsBuilder<TreasuryDbContext>().UseNpgsql(_connectionString).Options);

    // Con el esquema anterior: sin huella y sin índice único.
    private async Task InsertOldTransactionAsync(CreateTransferCommand request)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO ledger_transactions (id, operation_id, status, source_account_id, target_account_id,
                amount_debited, source_currency, amount_credited, target_currency, fx_rate, created_at)
            SELECT gen_random_uuid(), $1, 'Completed', $2, $3, $4, $5, 1, currency, $6, now() FROM accounts WHERE id = $3
            """,
            connection);
        command.Parameters.Add(new NpgsqlParameter { Value = request.OperationId });
        command.Parameters.Add(new NpgsqlParameter { Value = request.SourceAccountId });
        command.Parameters.Add(new NpgsqlParameter { Value = request.TargetAccountId });
        command.Parameters.Add(new NpgsqlParameter { Value = request.Amount });
        command.Parameters.Add(new NpgsqlParameter { Value = request.Currency });
        command.Parameters.Add(new NpgsqlParameter { Value = (object?)request.Fx ?? DBNull.Value, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Numeric });
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }

    private Task ExecuteAsync(string sql) => ScalarAsync(sql);

    private async Task<object?> ScalarAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }

    /// <summary>Anota los comandos de la API y ejecuta una acción justo antes del primero que contenga un texto.</summary>
    private sealed class CommandGate : DbCommandInterceptor
    {
        private string? _text;
        private Func<Task>? _action;

        public ConcurrentQueue<string> Commands { get; } = new();

        public void BeforeFirst(string text, Func<Task> action)
        {
            Commands.Clear();
            (_text, _action) = (text, action);
        }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            // Se desarma antes de correr la acción: los comandos del otro pedido pasan de largo.
            if (_action is { } action && command.CommandText.Contains(_text!, StringComparison.Ordinal))
            {
                _action = null;
                await action();
            }

            Commands.Enqueue(command.CommandText);
            return result;
        }
    }
}
