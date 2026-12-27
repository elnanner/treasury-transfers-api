using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Treasury.Infrastructure.Persistence;

namespace Treasury.IntegrationTests;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class StartupTests(PostgresFixture postgres)
{
    [Theory]
    [InlineData("/health")]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Health_is_200_when_the_database_is_reachable(string path)
    {
        await using var factory = new TreasuryFactory(postgres.NewDatabase());
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task First_start_on_an_empty_database_logs_no_errors()
    {
        await using var factory = new TreasuryFactory(postgres.NewDatabase());
        using var client = factory.CreateClient();

        Assert.DoesNotContain(factory.LoggedEvents, e => e.Level >= LogLevel.Warning);
    }

    // Una cuenta trabada puede dejar todas las conexiones esperando. La base está bien: la API no tiene que figurar caída.
    [Fact]
    public async Task Ready_is_200_while_every_pooled_connection_is_busy()
    {
        await using var factory = new TreasuryFactory(postgres.NewDatabase());
        using var client = factory.CreateClient();
        var scopes = Enumerable.Range(0, 20).Select(_ => factory.Services.CreateAsyncScope()).ToArray();
        foreach (var scope in scopes)
        {
            await scope.ServiceProvider.GetRequiredService<TreasuryDbContext>().Database.OpenConnectionAsync();
        }

        using var ready = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.DoesNotContain(factory.LoggedEvents, e => e.Level >= LogLevel.Warning);
        foreach (var scope in scopes)
        {
            await scope.DisposeAsync();
        }
    }

    [Fact]
    public async Task When_the_database_goes_away_ready_is_503_but_live_is_still_200()
    {
        var connectionString = postgres.NewDatabase();
        await using var factory = new TreasuryFactory(connectionString);
        using var client = factory.CreateClient();
        await PostgresFixture.DropDatabaseAsync(connectionString);

        using var ready = await client.GetAsync("/health/ready");
        using var readyAgain = await client.GetAsync("/health/ready");
        using var live = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        // El healthcheck pregunta cada pocos segundos: se registra el cambio de estado, no cada consulta.
        var warning = Assert.Single(factory.LoggedEvents, e => e.Level >= LogLevel.Warning);
        Assert.Equal((LogLevel.Warning, 1010), (warning.Level, warning.EventId));
    }

    [Fact]
    public async Task Restarting_keeps_the_data_and_does_not_duplicate_the_seed()
    {
        var connectionString = postgres.NewDatabase();
        await using (var first = new TreasuryFactory(connectionString))
        {
            using var _ = first.CreateClient();
        }

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using (var update = new NpgsqlCommand("UPDATE accounts SET balance = 123.45 WHERE id = 'ACC-USD-1'", connection))
        {
            await update.ExecuteNonQueryAsync();
        }

        await using var second = new TreasuryFactory(connectionString);
        using var client = second.CreateClient();

        Assert.Contains("123.45", await client.GetStringAsync("/accounts/ACC-USD-1"), StringComparison.Ordinal);
        await using var count = new NpgsqlCommand("SELECT count(*) FROM accounts", connection);
        // Las 5 de clientes y las 3 cuentas puente.
        Assert.Equal(8L, await count.ExecuteScalarAsync());
    }

    // EF suelta su bloqueo entre una migración y otra: sin uno propio, dos réplicas aplican la misma y una se cae.
    [Fact]
    public async Task Replicas_that_start_together_on_an_empty_database_all_start()
    {
        var connectionString = postgres.NewDatabase();
        await PostgresFixture.CreateDatabaseAsync(connectionString);
        TreasuryFactory[] replicas = [new(connectionString), new(connectionString), new(connectionString)];

        var clients = await Task.WhenAll(replicas.Select(replica => Task.Run(replica.CreateClient)));

        foreach (var (replica, client) in replicas.Zip(clients))
        {
            Assert.Contains("10000.00", await client.GetStringAsync("/accounts/ACC-USD-1"), StringComparison.Ordinal);
            Assert.DoesNotContain(replica.LoggedEvents, e => e.Level >= LogLevel.Warning);
            await replica.DisposeAsync();
        }
    }

    // La réplica que espera a que otra migre espera lo que haga falta: el límite es de las transferencias.
    [Fact]
    public async Task Starting_waits_for_another_replica_that_is_migrating_beyond_the_lock_timeout()
    {
        var connectionString = postgres.NewDatabase();
        await using (var first = new TreasuryFactory(connectionString))
        {
            using var _ = first.CreateClient();
        }

        await using var migrating = new NpgsqlConnection(connectionString);
        await migrating.OpenAsync();
        await using var transaction = await migrating.BeginTransactionAsync();
        // El bloqueo que toma EF para migrar.
        await using (var hold = new NpgsqlCommand("LOCK TABLE \"__EFMigrationsHistory\" IN ACCESS EXCLUSIVE MODE", migrating))
        {
            await hold.ExecuteNonQueryAsync();
        }

        await using var replica = new TreasuryFactory(connectionString, lockTimeout: "00:00:00.100");
        var start = Task.Run(replica.CreateClient);
        await Task.Delay(TimeSpan.FromSeconds(1.5));
        var waited = !start.IsCompleted;
        await transaction.CommitAsync();
        using var client = await start;

        Assert.True(waited);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        // Tampoco un reintento de la migración (1009).
        Assert.DoesNotContain(replica.LoggedEvents, e => e.Level >= LogLevel.Warning);
    }

    [Theory]
    [InlineData("Database:MaxPoolSize", "0")]
    [InlineData("Database:LockTimeout", "00:00:00")] // para PostgreSQL, 0 es esperar sin límite
    public async Task Invalid_database_settings_stop_the_start(string setting, string value)
    {
        await using var factory = new TreasuryFactory(postgres.NewDatabase()).WithWebHostBuilder(builder => builder.UseSetting(setting, value));

        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Contains(setting, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Without_a_connection_string_the_error_names_it_and_a_readme_section(string connectionString)
    {
        await using var factory = new TreasuryFactory(connectionString);

        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.StartsWith("Missing configuration 'ConnectionStrings:Treasury'.", error.Message, StringComparison.Ordinal);
        Assert.Contains($"## {CitedReadmeSection(error.Message)}", ReadReadmeLines());
        var failure = Assert.Single(factory.LoggedEvents, e => e.Level >= LogLevel.Error);
        Assert.Equal((LogLevel.Critical, 1008), (failure.Level, failure.EventId));
    }

    // El texto de una cadena mal escrita puede ser parte de la contraseña: una con ";" y sin comillas se corta ahí, y
    // Npgsql repite lo que sigue como si fuera una clave o un valor.
    [Theory]
    [InlineData("Host=localhost;Password=abc;Zx9Secreto=1")] // clave desconocida
    [InlineData("Host=localhost;Password=abc;Zx9Secreto")] // sin "="
    [InlineData("Host=localhost;Password=abc;Port=Zx9Secreto")] // valor inválido: lo repite una excepción interna
    [InlineData("Zx9Secreto")]
    public async Task A_malformed_connection_string_never_reaches_the_logs(string connectionString)
    {
        await using var factory = new TreasuryFactory(connectionString, recordEverything: true);

        var error = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        // Lo que se registra y lo que el runtime imprime al terminar el proceso.
        Assert.DoesNotContain("Zx9Secreto", error.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.All(factory.LoggedEvents, e => Assert.DoesNotContain("Zx9Secreto", e.Everything, StringComparison.OrdinalIgnoreCase));
        Assert.Null(error.InnerException);
        Assert.Contains($"## {CitedReadmeSection(error.Message)}", ReadReadmeLines());
        Assert.Single(factory.LoggedEvents, e => e is { Level: LogLevel.Critical, EventId: 1008 });
    }

    private static string CitedReadmeSection(string message) => Regex.Match(message, "section \"(.+)\"").Groups[1].Value;

    private static string[] ReadReadmeLines()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "Treasury.slnx")))
        {
            folder = folder.Parent ?? throw new InvalidOperationException("Treasury.slnx not found above the test binaries.");
        }

        return File.ReadAllLines(Path.Combine(folder.FullName, "README.md"));
    }

    [Fact]
    public async Task Without_a_database_the_application_does_not_start_and_logs_critical()
    {
        // Puerto 1: nadie escucha, la conexión se rechaza en el acto.
        await using var factory = new TreasuryFactory("Host=127.0.0.1;Port=1;Database=treasury;Username=nobody;Timeout=2");

        Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Equal(4, factory.LoggedEvents.Count(e => e is { Level: LogLevel.Warning, EventId: 1009 }));
        var failure = Assert.Single(factory.LoggedEvents, e => e.Level >= LogLevel.Error);
        Assert.Equal((LogLevel.Critical, 1008), (failure.Level, failure.EventId));
    }
}
