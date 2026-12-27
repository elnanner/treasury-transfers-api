using System.Collections.Concurrent;
using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Treasury.Api.Errors;
using Treasury.Domain;
using Treasury.Infrastructure.Persistence;

namespace Treasury.IntegrationTests;

/// <summary>Además del status HTTP se mira la base: lo que importa es dónde quedó el dinero.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed partial class TransfersApiTests : IAsyncLifetime
{
    private const string OperationId = "a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a10";

    // Cada cuenta como id=saldo/versión.
    private const string SeedBalances = "ACC-ARS-1=1000000.0000/0 ACC-CLP-1=0.0000/0 ACC-FROZEN=9999.0000/0 ACC-USD-1=10000.0000/0 ACC-USD-2=500.0000/0 " + Bridges;

    // Las puentes nunca cambian: su posición son sus asientos.
    private const string Bridges = "FX-BRIDGE-ARS=0.0000/0 FX-BRIDGE-CLP=0.0000/0 FX-BRIDGE-USD=0.0000/0";

    private readonly string _connectionString;
    private readonly SqlRecorder _sql = new();
    private readonly TreasuryFactory _factory;

    public TransfersApiTests(PostgresFixture postgres)
    {
        _connectionString = postgres.NewDatabase();
        _factory = new TreasuryFactory(_connectionString, configureServices: services =>
        {
            services.AddSingleton<TimeProvider>(new FixedTimeProvider());
            services.ConfigureDbContext<TreasuryDbContext>(options => options.AddInterceptors(_sql));
        });
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _factory.DisposeAsync().AsTask();

    [Fact]
    public async Task Post_transfer_returns_201_with_exact_statement_shape()
    {
        using var client = _factory.CreateClient();

        using var response = await PostAsync(client);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        // Se compara el texto: nombres, orden, decimales y formato de fecha son el contrato del enunciado.
        var json = TransactionIdRegex().Replace(await response.Content.ReadAsStringAsync(), "tx-ID");
        Assert.Equal(
            $$"""{"id":"tx-ID","operationId":"{{OperationId}}","status":"COMPLETED","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-USD-2","amountDebited":100.00,"amountCredited":100.00,"createdAt":"2026-05-28T13:00:00.000Z"}""",
            json);
    }

    [Fact]
    public async Task Transfer_persists_balances_and_a_balanced_ledger_together()
    {
        using var client = _factory.CreateClient();

        using var response = await PostAsync(client);

        Assert.Contains("\"balance\":9900.00", await client.GetStringAsync("/accounts/ACC-USD-1"), StringComparison.Ordinal);
        Assert.Contains("\"balance\":600.00", await client.GetStringAsync("/accounts/ACC-USD-2"), StringComparison.Ordinal);
        Assert.Equal(
            "ACC-ARS-1=1000000.0000/0 ACC-CLP-1=0.0000/0 ACC-FROZEN=9999.0000/0 ACC-USD-1=9900.0000/1 ACC-USD-2=600.0000/1 " + Bridges,
            await BalancesAsync());
        Assert.Equal(
            $"{OperationId} Completed ACC-USD-1 100.0000 USD ACC-USD-2 100.0000 USD 2026-05-28T13:00:00",
            await ScalarAsync("""
                SELECT string_agg(concat_ws(' ', operation_id, status, source_account_id, amount_debited, source_currency,
                    target_account_id, amount_credited, target_currency, to_char(created_at AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS')), ';')
                FROM ledger_transactions
                """));
        Assert.Equal(
            "Credit ACC-USD-2 100.0000 USD;Debit ACC-USD-1 100.0000 USD",
            await ScalarAsync("""
                SELECT string_agg(concat_ws(' ', e.direction, e.account_id, e.amount, e.currency), ';' ORDER BY e.direction)
                FROM ledger_entries e JOIN ledger_transactions t ON t.id = e.transaction_id
                """));
        Assert.Equal("USD 0.0000", await LedgerBalanceByCurrencyAsync());
    }

    [Fact]
    public async Task Cross_currency_transfer_persists_fx_rate_and_four_entries_balanced_per_currency()
    {
        using var client = _factory.CreateClient();

        using var response = await PostAsync(client, target: "ACC-ARS-1", fx: 1000m);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"amountDebited\":100.00,\"amountCredited\":100000.00,", json, StringComparison.Ordinal);
        Assert.Equal(
            "ACC-ARS-1=1100000.0000/1 ACC-CLP-1=0.0000/0 ACC-FROZEN=9999.0000/0 ACC-USD-1=9900.0000/1 ACC-USD-2=500.0000/0 " + Bridges,
            await BalancesAsync());
        Assert.Equal("1000.000000", await ScalarAsync("SELECT fx_rate::text FROM ledger_transactions"));
        Assert.Equal(
            "Debit ACC-USD-1 100.0000 USD;Credit FX-BRIDGE-USD 100.0000 USD;"
                + "Debit FX-BRIDGE-ARS 100000.0000 ARS;Credit ACC-ARS-1 100000.0000 ARS",
            await ScalarAsync("""
                SELECT string_agg(concat_ws(' ', direction, account_id, amount, currency), ';' ORDER BY currency DESC, direction DESC)
                FROM ledger_entries
                """));
        Assert.Equal("ARS 0.0000;USD 0.0000", await LedgerBalanceByCurrencyAsync());
        Assert.Equal(2, _sql.Commands.Sum(sql => UpdateAccountsRegex().Count(sql)));
    }

    [Fact]
    public async Task Conversion_to_CLP_credits_the_truncated_amount()
    {
        using var client = _factory.CreateClient();

        using var response = await PostAsync(client, target: "ACC-CLP-1", amount: 1.00m, fx: 950.7m);

        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"amountDebited\":1.00,\"amountCredited\":950,", json, StringComparison.Ordinal);
        Assert.Equal(
            "950.0000 950.700000",
            await ScalarAsync("SELECT amount_credited || ' ' || fx_rate FROM ledger_transactions"));
        Assert.Equal("CLP 0.0000;USD 0.0000", await LedgerBalanceByCurrencyAsync());
    }

    [Fact]
    public async Task Conversion_that_truncates_to_zero_is_422_and_persists_nothing()
    {
        using var client = _factory.CreateClient();

        using var response = await PostAsync(client, target: "ACC-CLP-1", amount: 0.01m, fx: 0.5m);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("AMOUNT_TOO_SMALL", (await response.Content.ReadFromJsonAsync<ErrorBody>())!.Code);
        await AssertNothingPersistedAsync();
        Assert.DoesNotContain(_factory.LoggedEvents, e => e.Level >= LogLevel.Warning);
    }

    [Theory]
    [InlineData("100", "5000000000000000000000000000", "INVALID_FX")]
    [InlineData("0.01", "1000000000000", "INVALID_FX")]
    [InlineData("100", "999999999999.999999", "INVALID_AMOUNT")] // el fx entra, el resultado no
    [InlineData("1000000.00", "1000000.000001", "INVALID_AMOUNT")] // un peso más que el tope
    public async Task Absurd_fx_returns_400_and_does_not_move_money(string amount, string fx, string code)
    {
        using var client = _factory.CreateClient();

        using var response = await PostAsync(
            client,
            target: "ACC-ARS-1",
            amount: decimal.Parse(amount, CultureInfo.InvariantCulture),
            fx: decimal.Parse(fx, CultureInfo.InvariantCulture));

        await AssertBadRequestWithNothingPersistedAsync(response, code);
    }

    // Los bordes tienen que entrar en las columnas y volver iguales: si no, el tope del dominio prometería de más.
    [Theory]
    [InlineData("ACC-ARS-1", "1000.00", "1000000000", "1000.00", "1000000000000.00", "1000001000000.00")]
    [InlineData("ACC-ARS-1", "0.01", "999999999999.999999", "0.01", "9999999999.99", "10000999999.99")]
    [InlineData("ACC-CLP-1", "1000.00", "1000000000", "1000.00", "1000000000000", "1000000000000")]
    public async Task Extreme_amounts_survive_the_round_trip_through_the_database(
        string target, string amount, string fx, string debited, string credited, string targetBalance)
    {
        using var client = _factory.CreateClient();
        var rate = decimal.Parse(fx, CultureInfo.InvariantCulture);

        using var response = await PostAsync(
            client, target: target, amount: decimal.Parse(amount, CultureInfo.InvariantCulture), fx: rate);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Contains(
            $"\"amountDebited\":{debited},\"amountCredited\":{credited},",
            await response.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
        Assert.Contains($"\"balance\":{targetBalance},", await client.GetStringAsync($"/accounts/{target}"), StringComparison.Ordinal);
        using var scope = _factory.Services.CreateScope();
        var stored = await scope.ServiceProvider.GetRequiredService<TreasuryDbContext>()
            .LedgerTransactions.AsNoTracking().SingleAsync();
        Assert.Equal(
            (debited, credited, rate),
            (stored.AmountDebited.Amount.ToString(CultureInfo.InvariantCulture),
                stored.AmountCredited.Amount.ToString(CultureInfo.InvariantCulture),
                stored.FxRate!.Value));
    }

    [Theory]
    [InlineData("FX-BRIDGE-USD", "ACC-USD-2")]
    [InlineData("ACC-USD-1", "FX-BRIDGE-USD")]
    public async Task Transfer_using_a_bridge_account_is_404(string source, string target)
    {
        using var client = _factory.CreateClient();

        using var response = await PostAsync(client, source, target);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("ACCOUNT_NOT_FOUND", (await response.Content.ReadFromJsonAsync<ErrorBody>())!.Code);
        await AssertNothingPersistedAsync();
    }

    [Fact]
    public async Task Ledger_transaction_survives_the_round_trip_with_its_entries()
    {
        using var client = _factory.CreateClient();

        using var response = await PostAsync(client);

        using var scope = _factory.Services.CreateScope();
        var transaction = await scope.ServiceProvider.GetRequiredService<TreasuryDbContext>()
            .LedgerTransactions.AsNoTracking().Include(t => t.Entries).SingleAsync();
        var amount = Money.Of(100m, Currency.USD);
        Assert.Equal((amount, amount), (transaction.AmountDebited, transaction.AmountCredited));
        Assert.Equal(TransactionStatus.Completed, transaction.Status);
        Assert.Equal(new DateTimeOffset(2026, 5, 28, 13, 0, 0, TimeSpan.Zero), transaction.CreatedAt);
        Assert.Equal(
            [("ACC-USD-1", EntryDirection.Debit, amount), ("ACC-USD-2", EntryDirection.Credit, amount)],
            transaction.Entries.OrderBy(e => e.AccountId).Select(e => (e.AccountId, e.Direction, e.Amount)));
    }

    [Theory]
    [InlineData("ACC-USD-1", "ACC-USD-2", "ARS", null, HttpStatusCode.UnprocessableEntity, "CURRENCY_MISMATCH")]
    [InlineData("ACC-USD-1", "ACC-ARS-1", "USD", null, HttpStatusCode.BadRequest, "FX_REQUIRED")]
    [InlineData("ACC-USD-1", "ACC-USD-2", "USD", "1", HttpStatusCode.BadRequest, "FX_NOT_ALLOWED")]
    [InlineData("ACC-USD-1", "ACC-ARS-1", "USD", "0", HttpStatusCode.BadRequest, "INVALID_FX")]
    [InlineData("ACC-USD-1", "ACC-ARS-1", "USD", "-1000", HttpStatusCode.BadRequest, "INVALID_FX")]
    [InlineData("ACC-USD-1", "ACC-ARS-1", "USD", "950.1234567", HttpStatusCode.BadRequest, "INVALID_FX")]
    [InlineData("NOPE", "ACC-USD-2", "USD", null, HttpStatusCode.NotFound, "ACCOUNT_NOT_FOUND")]
    [InlineData("ACC-USD-1", "NOPE", "USD", null, HttpStatusCode.NotFound, "ACCOUNT_NOT_FOUND")]
    [InlineData("", "ACC-USD-2", "USD", null, HttpStatusCode.BadRequest, "INVALID_ACCOUNT_ID")]
    [InlineData("ACC-USD-1", null, "USD", null, HttpStatusCode.BadRequest, "INVALID_ACCOUNT_ID")]
    [InlineData("ACC-USD-1", "ACC-USD-1", "USD", null, HttpStatusCode.BadRequest, "SAME_ACCOUNT")]
    [InlineData("ACC-FROZEN", "ACC-USD-2", "USD", null, HttpStatusCode.UnprocessableEntity, "ACCOUNT_FROZEN")]
    [InlineData("ACC-USD-1", "ACC-FROZEN", "USD", null, HttpStatusCode.UnprocessableEntity, "ACCOUNT_FROZEN")]
    // Sin fx y hacia la congelada: el congelamiento se informa primero, no FX_REQUIRED.
    [InlineData("ACC-ARS-1", "ACC-FROZEN", "ARS", null, HttpStatusCode.UnprocessableEntity, "ACCOUNT_FROZEN")]
    public async Task Rejected_transfer_persists_nothing(
        string source, string? target, string currency, string? fx, HttpStatusCode status, string code)
    {
        using var client = _factory.CreateClient();

        using var response = await PostAsync(
            client, source, target, currency, fx: fx is null ? null : decimal.Parse(fx, CultureInfo.InvariantCulture));

        Assert.Equal(status, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorBody>();
        Assert.Equal(code, error!.Code);
        Assert.Matches("^[0-9a-f]{32}$", error.TraceId);
        await AssertNothingPersistedAsync();
        Assert.DoesNotContain(_factory.LoggedEvents, e => e.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task Transfer_over_the_balance_is_422_and_persists_nothing()
    {
        using var client = _factory.CreateClient();

        using var response = await PostAsync(client, source: "ACC-USD-2", target: "ACC-USD-1", amount: 500.01m);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("INSUFFICIENT_FUNDS", (await response.Content.ReadFromJsonAsync<ErrorBody>())!.Code);
        await AssertNothingPersistedAsync();
        Assert.DoesNotContain(_factory.LoggedEvents, e => e.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task Transfer_of_the_exact_balance_leaves_the_source_at_zero()
    {
        using var client = _factory.CreateClient();

        using var response = await PostAsync(client, source: "ACC-USD-2", target: "ACC-USD-1", amount: 500.00m);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Contains("\"balance\":0.00", await client.GetStringAsync("/accounts/ACC-USD-2"), StringComparison.Ordinal);
        Assert.Contains("\"balance\":10500.00", await client.GetStringAsync("/accounts/ACC-USD-1"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rejected_operation_id_can_be_retried_once_the_account_is_funded()
    {
        using var client = _factory.CreateClient();
        using var rejected = await PostAsync(client, source: "ACC-USD-2", target: "ACC-USD-1", amount: 500.01m);

        using var funding = await client.PostAsJsonAsync(
            "/transfers",
            new { operationId = Guid.NewGuid(), sourceAccountId = "ACC-USD-1", targetAccountId = "ACC-USD-2", amount = 0.01m, currency = "USD" });
        using var retried = await PostAsync(client, source: "ACC-USD-2", target: "ACC-USD-1", amount: 500.01m);

        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, HttpStatusCode.Created, HttpStatusCode.Created),
            (rejected.StatusCode, funding.StatusCode, retried.StatusCode));
        Assert.Contains("\"balance\":0.00", await client.GetStringAsync("/accounts/ACC-USD-2"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Database_rejects_a_negative_balance()
    {
        using var client = _factory.CreateClient();

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => ScalarAsync("UPDATE accounts SET balance = -0.01 WHERE id = 'ACC-USD-2'"));

        Assert.Equal((PostgresErrorCodes.CheckViolation, "CK_accounts_balance_non_negative"), (error.SqlState, error.ConstraintName));
        await AssertNothingPersistedAsync();
    }

    // Con el dominio bien escrito la restricción no salta nunca. Si salta es un bug: 500, no un rechazo de negocio.
    [Fact]
    public async Task Balance_constraint_violation_during_a_transfer_is_500_and_logged_once()
    {
        using var client = _factory.CreateClient();
        await ScalarAsync("""
            CREATE FUNCTION force_negative() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN NEW.balance := -1; RETURN NEW; END $$;
            CREATE TRIGGER force_negative BEFORE UPDATE ON accounts FOR EACH ROW EXECUTE FUNCTION force_negative();
            """);

        using var response = await PostAsync(client);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("INTERNAL_ERROR", (await response.Content.ReadFromJsonAsync<ErrorBody>())!.Code);
        await AssertNothingPersistedAsync();
        var error = Assert.Single(_factory.LoggedEvents, e => e.Level >= LogLevel.Warning);
        Assert.Equal((LogLevel.Error, 1007), (error.Level, error.EventId));
    }

    [Fact]
    public async Task Balance_constraint_migration_fails_on_negative_balances_and_leaves_them_untouched()
    {
        var options = new DbContextOptionsBuilder<TreasuryDbContext>().UseNpgsql(_connectionString).Options;
        await using var context = new TreasuryDbContext(options);
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync("AddAccountStatus");
        await ScalarAsync("UPDATE accounts SET balance = -10 WHERE id = 'ACC-USD-2'");

        var error = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync());

        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        Assert.Equal("-10.0000", await ScalarAsync("SELECT balance::text FROM accounts WHERE id = 'ACC-USD-2'"));
        Assert.DoesNotContain("AddBalanceCheck", string.Join(';', await context.Database.GetAppliedMigrationsAsync()), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0", "USD", "INVALID_AMOUNT")]
    [InlineData("-5", "USD", "INVALID_AMOUNT")]
    [InlineData("10.005", "USD", "INVALID_AMOUNT")]
    [InlineData("100.5", "CLP", "INVALID_AMOUNT")]
    [InlineData("1000000000000.01", "USD", "INVALID_AMOUNT")]
    [InlineData("100", "usd", "INVALID_CURRENCY")]
    [InlineData("100", "EUR", "INVALID_CURRENCY")]
    public async Task Invalid_amount_or_currency_is_400_and_persists_nothing(string amount, string currency, string code)
    {
        using var client = _factory.CreateClient();

        using var response = await PostAsync(
            client, currency: currency, amount: decimal.Parse(amount, CultureInfo.InvariantCulture));

        await AssertBadRequestWithNothingPersistedAsync(response, code);
    }

    [Theory]
    [InlineData("""{"sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-USD-2","amount":100,"currency":"USD"}""")]
    [InlineData("""{"operationId":"00000000-0000-0000-0000-000000000000","sourceAccountId":"ACC-USD-1","targetAccountId":"ACC-USD-2","amount":100,"currency":"USD"}""")]
    public async Task Missing_or_empty_operation_id_is_400_and_persists_nothing(string body)
    {
        using var client = _factory.CreateClient();
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        using var response = await client.PostAsync("/transfers", content);

        await AssertBadRequestWithNothingPersistedAsync(response, "INVALID_OPERATION_ID");
    }

    [Fact]
    public async Task When_the_commit_fails_nothing_is_persisted_and_the_failure_is_logged_once()
    {
        using var client = _factory.CreateClient();
        // Un trigger diferido corre en el COMMIT: para entonces saldos, cabecera y asientos ya se enviaron a la base.
        await ScalarAsync("""
            CREATE FUNCTION fail_on_commit() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'commit failed'; END $$;
            CREATE CONSTRAINT TRIGGER fail_on_commit AFTER INSERT ON ledger_entries
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION fail_on_commit();
            """);

        using var response = await PostAsync(client);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("INTERNAL_ERROR", (await response.Content.ReadFromJsonAsync<ErrorBody>())!.Code);
        Assert.Contains(_sql.Commands, sql => sql.Contains("INSERT INTO ledger_entries", StringComparison.Ordinal));
        await AssertNothingPersistedAsync();
        // 1002 es "completada": sin commit no se registra.
        Assert.DoesNotContain(_factory.LoggedEvents, e => e.EventId == 1002);
        var error = Assert.Single(_factory.LoggedEvents, e => e.Level >= LogLevel.Warning);
        Assert.Equal((LogLevel.Error, 1007), (error.Level, error.EventId));
    }

    [Fact]
    public async Task Update_only_touches_the_columns_that_changed()
    {
        using var client = _factory.CreateClient();

        using var response = await PostAsync(client);

        var updates = _sql.Commands.SelectMany(sql => UpdateAccountsRegex().Matches(sql)).Select(m => m.Groups["set"].Value).ToArray();
        Assert.Equal(2, updates.Length);
        Assert.All(updates, set => Assert.Equal(["balance", "version"], ColumnRegex().Matches(set).Select(m => m.Groups[1].Value)));
    }

    private static Task<HttpResponseMessage> PostAsync(
        HttpClient client,
        string? source = "ACC-USD-1",
        string? target = "ACC-USD-2",
        string currency = "USD",
        decimal amount = 100.00m,
        decimal? fx = null) =>
        client.PostAsJsonAsync(
            "/transfers",
            new { operationId = OperationId, sourceAccountId = source, targetAccountId = target, amount, currency, fx });

    private async Task AssertBadRequestWithNothingPersistedAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ErrorBody>())!.Code);
        await AssertNothingPersistedAsync();
        Assert.DoesNotContain(_factory.LoggedEvents, e => e.Level >= LogLevel.Warning);
    }

    private Task<object?> LedgerBalanceByCurrencyAsync() =>
        ScalarAsync("""
            SELECT string_agg(currency || ' ' || total, ';' ORDER BY currency) FROM (
                SELECT currency, SUM(CASE direction WHEN 'Credit' THEN amount ELSE -amount END) AS total
                FROM ledger_entries GROUP BY currency) balance
            """);

    private async Task AssertNothingPersistedAsync()
    {
        Assert.Equal(SeedBalances, await BalancesAsync());
        Assert.Equal(0L, await ScalarAsync("SELECT (SELECT count(*) FROM ledger_transactions) + (SELECT count(*) FROM ledger_entries)"));
    }

    private Task<object?> BalancesAsync() =>
        ScalarAsync("SELECT string_agg(id || '=' || balance || '/' || version, ' ' ORDER BY id) FROM accounts");

    private async Task<object?> ScalarAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }

    [GeneratedRegex("tx-[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}")]
    private static partial Regex TransactionIdRegex();

    [GeneratedRegex(@"UPDATE accounts SET (?<set>.+?)\s+WHERE", RegexOptions.Singleline)]
    private static partial Regex UpdateAccountsRegex();

    [GeneratedRegex(@"(\w+) = ")]
    private static partial Regex ColumnRegex();

    private sealed class FixedTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 5, 28, 13, 0, 0, TimeSpan.Zero);
    }

    private sealed class SqlRecorder : DbCommandInterceptor
    {
        public ConcurrentQueue<string> Commands { get; } = new();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Commands.Enqueue(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
