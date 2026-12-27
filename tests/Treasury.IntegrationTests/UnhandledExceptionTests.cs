using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Treasury.Application.Abstractions;
using Treasury.Domain;

namespace Treasury.IntegrationTests;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class UnhandledExceptionTests(PostgresFixture postgres)
{
    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public async Task Unexpected_exception_is_a_generic_500_logged_once(string environment)
    {
        await using var factory = new TreasuryFactory(
            postgres.NewDatabase(),
            environment,
            services => services.AddScoped<IAccountRepository, BrokenAccountRepository>());
        using var client = factory.CreateClient();

        await AssertGenericErrorLoggedOnceAsync(factory, client);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public async Task Request_without_a_database_is_a_generic_500_logged_once(string environment)
    {
        var connectionString = postgres.NewDatabase();
        await using var factory = new TreasuryFactory(connectionString, environment);
        using var client = factory.CreateClient();
        await PostgresFixture.DropDatabaseAsync(connectionString);

        await AssertGenericErrorLoggedOnceAsync(factory, client);
    }

    private static async Task AssertGenericErrorLoggedOnceAsync(TreasuryFactory factory, HttpClient client)
    {
        using var response = await client.GetAsync("/accounts/ACC-USD-1");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        // Las propiedades exactas: cualquier detalle agregado (stack, tipo de excepción) rompe el test.
        Assert.Equal(["code", "message", "traceId"], body.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal("INTERNAL_ERROR", body.RootElement.GetProperty("code").GetString());
        Assert.Equal("An unexpected error occurred.", body.RootElement.GetProperty("message").GetString());

        // El traceId que recibe el cliente es el que permite encontrar el log.
        var error = Assert.Single(factory.LoggedEvents, e => e.Level >= LogLevel.Error);
        Assert.Equal((LogLevel.Error, 1007), (error.Level, error.EventId));
        Assert.Equal(error.TraceId, body.RootElement.GetProperty("traceId").GetString());
    }

    private sealed class BrokenAccountRepository : IAccountRepository
    {
        public Task<Account?> FindReadOnlyAsync(string id, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Host=db;Password=must-not-leak");

        public Task<(Account? Source, Account? Target)> LockForUpdateAsync(
            string sourceId, string targetId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
