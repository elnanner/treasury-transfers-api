using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Treasury.IntegrationTests;

/// <summary>Todo error responde <c>{ code, message, traceId }</c>, y con ese traceId se encuentra el log.</summary>
[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ErrorContractTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Id = "\"operationId\":\"a3f1c9d2-5b1e-4c0a-8f57-2d9e6b7c1a10\"";
    private const string Accounts = "\"sourceAccountId\":\"ACC-USD-1\",\"targetAccountId\":\"ACC-USD-2\"";

    private readonly TreasuryFactory _factory = new(postgres.NewDatabase());

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _factory.DisposeAsync().AsTask();

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("""{"operationId":""}""")]
    [InlineData("""{"operationId":"abc"}""")]
    [InlineData("""{"amount":"abc"}""")]
    [InlineData("""{"amount":"1.000,50"}""")]
    [InlineData("""{"amount":"1,5"}""")]
    [InlineData("""{"amount":1e40}""")]
    [InlineData("""{"fx":true}""")]
    public async Task Unreadable_body_is_400_INVALID_REQUEST(string body)
    {
        using var client = _factory.CreateClient();

        using var response = await PostAsync(client, body);

        var message = await AssertErrorAsync(response, HttpStatusCode.BadRequest, "INVALID_REQUEST", loggedAs: 1012);
        // Ni nombres de tipos de .NET ni posiciones del parser.
        Assert.DoesNotContain("Treasury.", message, StringComparison.Ordinal);
        Assert.DoesNotContain("LineNumber", message, StringComparison.Ordinal);
    }

    // Un campo ausente y uno en null son lo mismo, y cada uno conserva su código.
    [Theory]
    [InlineData("{}", "INVALID_OPERATION_ID")]
    [InlineData($$"""{"operationId":null,{{Accounts}},"amount":100,"currency":"USD"}""", "INVALID_OPERATION_ID")]
    [InlineData($$"""{{{Id}},"targetAccountId":"ACC-USD-2","amount":100,"currency":"USD"}""", "INVALID_ACCOUNT_ID")]
    [InlineData($$"""{{{Id}},"sourceAccountId":null,"targetAccountId":"ACC-USD-2","amount":100,"currency":"USD"}""", "INVALID_ACCOUNT_ID")]
    [InlineData($$"""{{{Id}},{{Accounts}},"amount":100}""", "INVALID_CURRENCY")]
    [InlineData($$"""{{{Id}},{{Accounts}},"amount":100,"currency":null}""", "INVALID_CURRENCY")]
    [InlineData($$"""{{{Id}},{{Accounts}},"currency":"USD"}""", "INVALID_AMOUNT")]
    [InlineData($$"""{{{Id}},{{Accounts}},"amount":null,"currency":"USD"}""", "INVALID_AMOUNT")]
    public async Task Missing_or_null_field_is_400_with_its_own_code(string body, string code)
    {
        using var client = _factory.CreateClient();

        using var response = await PostAsync(client, body);

        await AssertErrorAsync(response, HttpStatusCode.BadRequest, code, loggedAs: 1003);
    }

    [Fact]
    public async Task Amount_sent_as_a_string_is_accepted()
    {
        using var client = _factory.CreateClient();

        using var response = await PostAsync(client, $$"""{{{Id}},{{Accounts}},"amount":"100.00","currency":"USD"}""");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Contains("\"amountDebited\":100.00,", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    // El evento es el que ya registraba cada rechazo: 1003 el de una transferencia y 1000 el de una consulta.
    [Theory]
    [InlineData("GET", "/accounts/NOPE", null, HttpStatusCode.NotFound, "ACCOUNT_NOT_FOUND", 1000)]
    [InlineData("POST", "/transfers", $$"""{{{Id}},{{Accounts}},"amount":100,"currency":"ARS"}""", HttpStatusCode.UnprocessableEntity, "CURRENCY_MISMATCH", 1003)]
    public async Task Business_error_has_the_trace_id_of_its_log(
        string method, string path, string? body, HttpStatusCode status, string code, int eventId)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        request.Content = body is null ? null : new StringContent(body, Encoding.UTF8, "application/json");

        using var response = await client.SendAsync(request);

        await AssertErrorAsync(response, status, code, eventId);
    }

    [Theory]
    [InlineData("GET", "/nada", null, HttpStatusCode.NotFound, "ROUTE_NOT_FOUND", null)]
    [InlineData("GET", "/accounts/", null, HttpStatusCode.NotFound, "ROUTE_NOT_FOUND", null)]
    [InlineData("GET", "/transfers", null, HttpStatusCode.MethodNotAllowed, "METHOD_NOT_ALLOWED", "POST")]
    [InlineData("DELETE", "/accounts/ACC-USD-1", null, HttpStatusCode.MethodNotAllowed, "METHOD_NOT_ALLOWED", "GET")]
    [InlineData("POST", "/transfers", "text/plain", HttpStatusCode.UnsupportedMediaType, "UNSUPPORTED_MEDIA_TYPE", null)]
    [InlineData("POST", "/transfers", "application/x-www-form-urlencoded", HttpStatusCode.UnsupportedMediaType, "UNSUPPORTED_MEDIA_TYPE", null)]
    [InlineData("POST", "/transfers", null, HttpStatusCode.UnsupportedMediaType, "UNSUPPORTED_MEDIA_TYPE", null)]
    public async Task Protocol_error_keeps_its_status_with_our_body(
        string method, string path, string? contentType, HttpStatusCode status, string code, string? allow)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (contentType is not null)
        {
            request.Content = new StringContent("{}", Encoding.UTF8, contentType);
        }

        using var response = await client.SendAsync(request);

        await AssertErrorAsync(response, status, code, loggedAs: 1012);
        Assert.Equal(allow ?? string.Empty, string.Join(", ", response.Content.Headers.Allow));
    }

    // El límite de tamaño es de Kestrel: el servidor en memoria de los tests no lo aplica.
    [Fact]
    public async Task Body_over_the_server_limit_is_413_and_not_an_error_of_ours()
    {
        _factory.UseKestrel(0);
        using var client = _factory.CreateClient();
        using var content = new StringContent(new string(' ', 31_000_000), Encoding.UTF8, "application/json");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/transfers") { Content = content };
        // El cliente espera el visto bueno antes de enviar el cuerpo, y así llega a leer el rechazo.
        request.Headers.ExpectContinue = true;

        using var response = await client.SendAsync(request);

        await AssertErrorAsync(response, HttpStatusCode.RequestEntityTooLarge, "PAYLOAD_TOO_LARGE", loggedAs: 1012);
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        return await client.PostAsync("/transfers", content);
    }

    private async Task<string> AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code, int loggedAs)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(text);
        Assert.Equal(["code", "message", "traceId"], body.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal(code, body.RootElement.GetProperty("code").GetString());

        var traceId = body.RootElement.GetProperty("traceId").GetString();
        Assert.Matches("^[0-9a-f]{32}$", traceId);
        var logged = Assert.Single(_factory.LoggedEvents, e => e.EventId == loggedAs);
        Assert.Equal((LogLevel.Information, traceId), (logged.Level, logged.TraceId));
        Assert.DoesNotContain(_factory.LoggedEvents, e => e.Level >= LogLevel.Warning);

        return body.RootElement.GetProperty("message").GetString()!;
    }
}
