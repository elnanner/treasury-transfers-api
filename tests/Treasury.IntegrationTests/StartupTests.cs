using System.Net;
using Microsoft.Extensions.Logging;
using Npgsql;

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
    public async Task When_the_database_goes_away_ready_is_503_but_live_is_still_200()
    {
        var connectionString = postgres.NewDatabase();
        await using var factory = new TreasuryFactory(connectionString);
        using var client = factory.CreateClient();
        await ExecuteOnServerAsync(connectionString, database => $"DROP DATABASE {database} WITH (FORCE)");

        using var ready = await client.GetAsync("/health/ready");
        using var live = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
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
        Assert.Equal(4L, await count.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Without_a_database_the_application_does_not_start_and_logs_critical()
    {
        // Puerto 1: nadie escucha, la conexión se rechaza en el acto.
        await using var factory = new TreasuryFactory("Host=127.0.0.1;Port=1;Database=treasury;Username=nobody;Timeout=2");

        Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Equal(4, factory.LoggedEvents.Count(e => e == (LogLevel.Warning, 1009)));
        Assert.Single(factory.LoggedEvents, e => e == (LogLevel.Critical, 1008));
    }

    private static async Task ExecuteOnServerAsync(string connectionString, Func<string, string> sql)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        var database = builder.Database!;
        builder.Database = "postgres";
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql(database), connection);
        await command.ExecuteNonQueryAsync();
    }
}
