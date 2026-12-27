using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Treasury.UnitTests.Fakes;

/// <summary>Guarda cada log con los scopes que estaban abiertos al escribirlo.</summary>
internal sealed class RecordingLoggerProvider : ILoggerProvider, ISupportExternalScope
{
    private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

    public ConcurrentQueue<LogEntry> Entries { get; } = new();

    public ILogger CreateLogger(string categoryName) => new RecordingLogger(this);

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

    public void Dispose()
    {
    }

    internal sealed record LogEntry(LogLevel Level, EventId EventId, string Message, IReadOnlyDictionary<string, object?> Scope, IReadOnlyList<string?> ScopeMessages);

    private sealed class RecordingLogger(RecordingLoggerProvider owner) : ILogger
    {
        public IDisposable BeginScope<TState>(TState state) where TState : notnull => owner._scopes.Push(state);

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var scope = new Dictionary<string, object?>();
            // El texto de cada scope: es lo que el formato JSON escribe como Message.
            var scopeMessages = new List<string?>();
            owner._scopes.ForEachScope(
                (value, target) =>
                {
                    scopeMessages.Add(value?.ToString());
                    foreach (var pair in value as IEnumerable<KeyValuePair<string, object?>> ?? [])
                    {
                        target[pair.Key] = pair.Value;
                    }
                },
                scope);
            owner.Entries.Enqueue(new LogEntry(logLevel, eventId, formatter(state, exception), scope, scopeMessages));
        }
    }
}
