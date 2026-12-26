using System.Net;
using System.Net.Http.Json;
using Treasury.Api.Errors;

namespace Treasury.IntegrationTests;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class AccountsApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly TreasuryFactory _factory = new(postgres.NewDatabase());

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _factory.DisposeAsync().AsTask();

    // Se compara el texto del JSON: al convertirlo a número se perdería la diferencia entre 10000.00 y 10000.0000.
    [Theory]
    [InlineData("ACC-USD-1", """{"id":"ACC-USD-1","currency":"USD","balance":10000.00,"status":"ACTIVE"}""")]
    [InlineData("ACC-USD-2", """{"id":"ACC-USD-2","currency":"USD","balance":500.00,"status":"ACTIVE"}""")]
    [InlineData("ACC-ARS-1", """{"id":"ACC-ARS-1","currency":"ARS","balance":1000000.00,"status":"ACTIVE"}""")]
    [InlineData("ACC-CLP-1", """{"id":"ACC-CLP-1","currency":"CLP","balance":0,"status":"ACTIVE"}""")]
    [InlineData("ACC-FROZEN", """{"id":"ACC-FROZEN","currency":"USD","balance":9999.00,"status":"FROZEN"}""")]
    public async Task Get_account_reflects_balances_and_status(string id, string expectedJson)
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync($"/accounts/{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expectedJson, await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("FX-BRIDGE-USD")]
    [InlineData("FX-BRIDGE-ARS")]
    [InlineData("FX-BRIDGE-CLP")]
    public async Task Get_bridge_account_is_404(string id)
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync($"/accounts/{id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("ACCOUNT_NOT_FOUND", (await response.Content.ReadFromJsonAsync<ErrorBody>())!.Code);
    }

    [Fact]
    public async Task Get_unknown_account_is_404_with_error_body()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync("/accounts/NOPE");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorBody>();
        Assert.Equal("ACCOUNT_NOT_FOUND", error!.Code);
        Assert.Equal("Account 'NOPE' does not exist.", error.Message);
        Assert.Matches("^[0-9a-f]{32}$", error.TraceId);
    }
}
