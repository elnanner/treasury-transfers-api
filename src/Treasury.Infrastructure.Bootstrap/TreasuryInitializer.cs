using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Treasury.Infrastructure.Persistence;

namespace Treasury.Infrastructure.Bootstrap;

public static partial class TreasuryInitializer
{
    private const int MaxAttempts = 5;

    /// <summary>
    /// Aplica las migraciones pendientes. Reintenta solo fallas transitorias (la base todavía está arrancando); si no
    /// puede, lo registra como Critical y relanza para que la aplicación no arranque sin un libro de saldos confiable.
    /// </summary>
    public static async Task InitializeTreasuryAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);

        await using var scope = services.CreateAsyncScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Treasury.Startup");
        var retryDelay = scope.ServiceProvider.GetRequiredService<IConfiguration>()
            .GetValue("Database:StartupRetryDelay", TimeSpan.FromSeconds(2));

        try
        {
            var database = scope.ServiceProvider.GetRequiredService<TreasuryDbContext>().Database;

            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await database.MigrateAsync(cancellationToken);
                    return;
                }
                catch (Exception exception) when (attempt < MaxAttempts && IsTransient(exception))
                {
                    LogMigrationRetry(logger, attempt, MaxAttempts, exception.GetBaseException().Message);
                    await Task.Delay(retryDelay, cancellationToken);
                }
            }
        }
        catch (Exception exception)
        {
            LogMigrationFailed(logger, exception);
            throw;
        }
    }

    // EF puede envolver la excepción de Npgsql, por eso se recorre la cadena.
    private static bool IsTransient(Exception? exception) =>
        exception is not null && (exception is NpgsqlException { IsTransient: true } || IsTransient(exception.InnerException));

    [LoggerMessage(1008, LogLevel.Critical, "Database migration failed. The application will not start")]
    private static partial void LogMigrationFailed(ILogger logger, Exception exception);

    [LoggerMessage(1009, LogLevel.Warning, "Database not ready (attempt {Attempt} of {MaxAttempts}): {Reason}")]
    private static partial void LogMigrationRetry(ILogger logger, int attempt, int maxAttempts, string reason);
}
