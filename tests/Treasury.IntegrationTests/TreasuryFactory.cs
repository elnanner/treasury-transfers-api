using System.Collections.Concurrent;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Treasury.IntegrationTests;

/// <summary>Levanta la API real, con su arranque y sus migraciones, contra la base indicada.</summary>
public sealed class TreasuryFactory(string connectionString) : WebApplicationFactory<Program>
{
    private readonly EventRecorder _events = new();

    public IEnumerable<(LogLevel Level, int EventId)> LoggedEvents => _events.Events;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Treasury", connectionString);
        builder.UseSetting("Database:StartupRetryDelay", "00:00:00");
        builder.ConfigureServices(services => services.AddSingleton<ILoggerProvider>(_events));
    }

    private sealed class EventRecorder : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<(LogLevel Level, int EventId)> Events { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Events.Enqueue((logLevel, eventId.Id));

        public void Dispose()
        {
        }
    }
}
