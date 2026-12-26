namespace Treasury.Api;

/// <summary>Consulta el /health de la instancia que corre en el mismo contenedor.</summary>
internal static class HealthProbe
{
    public const string Argument = "--healthcheck";

    /// <summary>ASP.NET Core admite varios puertos separados por ";". Alcanza con uno: todos llegan al mismo proceso.</summary>
    internal static Uri GetHealthUri(string? httpPorts)
    {
        var port = (httpPorts ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault("8080");

        return new Uri($"http://localhost:{port}/health");
    }

    public static async Task<int> RunAsync()
    {
        var healthUri = GetHealthUri(Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS"));
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
            using var response = await client.GetAsync(healthUri);
            return response.IsSuccessStatusCode ? 0 : 1;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return 1;
        }
    }
}
