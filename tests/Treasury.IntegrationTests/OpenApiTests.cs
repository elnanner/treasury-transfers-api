using System.Net;
using System.Text.Json;

namespace Treasury.IntegrationTests;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class OpenApiTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Document_lists_post_transfers_with_its_errors_and_an_example()
    {
        await using var factory = new TreasuryFactory(postgres.NewDatabase());
        using var client = factory.CreateClient();

        using var document = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json"));

        var post = document.RootElement.GetProperty("paths").GetProperty("/transfers").GetProperty("post");
        var responses = post.GetProperty("responses");
        Assert.Equal(
            ["200", "201", "400", "404", "409", "413", "415", "422", "500"],
            responses.EnumerateObject().Select(r => r.Name));
        // Los dos 409 piden lo contrario: el documento tiene que decir cuál se reintenta.
        var conflict = responses.GetProperty("409").GetProperty("description").GetString();
        Assert.Matches("IDEMPOTENCY_KEY_REUSED: .*Do not retry.* CONCURRENCY_CONFLICT: .*Retry with the same operationId", conflict);
        Assert.Contains("INSUFFICIENT_FUNDS", responses.GetProperty("422").GetProperty("description").GetString(), StringComparison.Ordinal);

        Assert.True(responses.GetProperty("200").GetProperty("headers").TryGetProperty("Idempotent-Replayed", out _));
        Assert.False(responses.GetProperty("201").TryGetProperty("headers", out _));

        var request = document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("TransferRequest");
        Assert.Equal(
            ["operationId", "sourceAccountId", "targetAccountId", "amount", "currency"],
            request.GetProperty("required").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal("USD", request.GetProperty("examples")[0].GetProperty("currency").GetString());
        // Las respuestas son siempre JSON, con los montos como números; el pedido admite además el monto como texto.
        Assert.All(
            responses.EnumerateObject(),
            r => Assert.Equal(["application/json"], r.Value.GetProperty("content").EnumerateObject().Select(c => c.Name)));
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        Assert.Equal("number", schemas.GetProperty("TransferResponse").GetProperty("properties").GetProperty("amountDebited").GetProperty("type").GetString());
        Assert.Equal("number", schemas.GetProperty("AccountDto").GetProperty("properties").GetProperty("balance").GetProperty("type").GetString());
        Assert.Contains("string", request.GetProperty("properties").GetProperty("amount").GetProperty("type").ToString(), StringComparison.Ordinal);
    }

    // Con "double", un cliente generado desde el documento guardaría la plata en punto flotante binario.
    [Fact]
    public async Task Money_is_documented_as_decimal_and_the_trace_id_as_always_present()
    {
        await using var factory = new TreasuryFactory(postgres.NewDatabase());
        using var client = factory.CreateClient();

        var text = await client.GetStringAsync("/openapi/v1.json");

        Assert.DoesNotContain("\"double\"", text, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(text);
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        JsonElement Property(string schema, string property) => schemas.GetProperty(schema).GetProperty("properties").GetProperty(property);
        Assert.All(
            [("TransferRequest", "amount"), ("TransferRequest", "fx"), ("AccountDto", "balance"), ("TransferResponse", "amountDebited"), ("TransferResponse", "amountCredited")],
            ((string Schema, string Name) field) => Assert.Equal("decimal", Property(field.Schema, field.Name).GetProperty("format").GetString()));
        Assert.Equal("string", Property("ErrorBody", "traceId").GetProperty("type").ToString());
    }

    [Theory]
    [InlineData("Development", HttpStatusCode.OK)]
    [InlineData("Production", HttpStatusCode.NotFound)]
    public async Task Scalar_is_only_served_in_development(string environment, HttpStatusCode status)
    {
        await using var factory = new TreasuryFactory(postgres.NewDatabase(), environment);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/scalar/v1");

        Assert.Equal(status, response.StatusCode);
    }
}
