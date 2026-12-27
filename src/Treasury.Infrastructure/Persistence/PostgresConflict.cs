using System.Diagnostics.CodeAnalysis;
using Npgsql;
using Treasury.Application.Abstractions;

namespace Treasury.Infrastructure.Persistence;

/// <summary>Única definición de qué errores de PostgreSQL son un conflicto con otra transacción y cuáles se reintentan.</summary>
internal static class PostgresConflict
{
    public static bool TryTranslate(Exception exception, [NotNullWhen(true)] out ConcurrencyConflictException? conflict)
    {
        bool? canRetry = Find(exception)?.SqlState switch
        {
            PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure => true,
            PostgresErrorCodes.LockNotAvailable => false,
            _ => null,
        };

        conflict = canRetry is { } retry ? new ConcurrencyConflictException(retry, exception) : null;
        return conflict is not null;
    }

    // EF Core envuelve la excepción: en una InvalidOperationException al consultar y en una DbUpdateException al guardar.
    private static PostgresException? Find(Exception? exception) =>
        exception is null ? null : exception as PostgresException ?? Find(exception.InnerException);
}
