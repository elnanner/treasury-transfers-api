using System.Net;

namespace Treasury.IntegrationTests;

/// <summary>Los health checks no son errores de la API: su respuesta es la de ASP.NET Core, también con la base caída.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class HealthEndpointsTests(PostgresFixture postgres)
{
    [Theory]
    [InlineData("/health", HttpStatusCode.ServiceUnavailable, "Unhealthy")]
    [InlineData("/health/ready", HttpStatusCode.ServiceUnavailable, "Unhealthy")]
    [InlineData("/health/live", HttpStatusCode.OK, "Healthy")]
    public async Task Health_answers_plain_text_with_and_without_the_database(
        string path, HttpStatusCode statusWithoutDatabase, string bodyWithoutDatabase)
    {
        var connectionString = postgres.NewDatabase();
        await using var factory = new TreasuryFactory(connectionString);
        using var client = factory.CreateClient();

        await AssertResponseAsync(client, path, HttpStatusCode.OK, "Healthy");
        await PostgresFixture.DropDatabaseAsync(connectionString);
        await AssertResponseAsync(client, path, statusWithoutDatabase, bodyWithoutDatabase);
    }

    private static async Task AssertResponseAsync(HttpClient client, string path, HttpStatusCode status, string body)
    {
        using var response = await client.GetAsync(path);

        Assert.Equal(status, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(body, await response.Content.ReadAsStringAsync());
    }
}
