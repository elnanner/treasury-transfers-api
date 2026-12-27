using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Treasury.IntegrationTests;

/// <summary>Levanta la API real, con su arranque y sus migraciones, contra la base indicada.</summary>
public sealed class TreasuryFactory(
    string connectionString,
    string environment = "Production",
    Action<IServiceCollection>? configureServices = null,
    string? lockTimeout = null,
    bool recordEverything = false)
    : WebApplicationFactory<Program>
{
    private readonly EventRecorder _events = new(recordEverything);

    public IReadOnlyCollection<LoggedEvent> LoggedEvents => _events.Events;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.UseSetting("ConnectionStrings:Treasury", connectionString);
        builder.UseSetting("Database:StartupRetryDelay", "00:00:00");
        if (lockTimeout is not null)
        {
            builder.UseSetting("Database:LockTimeout", lockTimeout);
        }

        builder.ConfigureServices(services =>
        {
            services.AddSingleton<ILoggerProvider>(_events);
            if (recordEverything)
            {
                // También los niveles que appsettings.json no deja llegar a la consola.
                services.AddLogging(logging => logging.AddFilter<EventRecorder>(null, LogLevel.Trace));
            }
            configureServices?.Invoke(services);
        });
    }

    private sealed class EventRecorder(bool recordScopes) : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<LoggedEvent> Events { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            if (recordScopes)
            {
                Events.Enqueue(new LoggedEvent(LogLevel.Trace, 0, null, "scope", Describe(state)));
            }

            return null;
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Events.Enqueue(new LoggedEvent(
                logLevel,
                eventId.Id,
                Activity.Current?.TraceId.ToString(),
                formatter(state, exception),
                $"{Describe(state)} {exception}"));

        public void Dispose()
        {
        }

        private static string Describe<TState>(TState state) =>
            state is IEnumerable<KeyValuePair<string, object?>> values ? string.Join(' ', values) : $"{state}";
    }
}

/// <param name="Details">Los valores del log y la excepción completa, con sus internas.</param>
public sealed record LoggedEvent(LogLevel Level, int EventId, string? TraceId, string Message, string Details)
{
    public string Everything => $"{Message} {Details}";
}
