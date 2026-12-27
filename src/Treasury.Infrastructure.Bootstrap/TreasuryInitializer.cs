using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Treasury.Infrastructure.Persistence;

namespace Treasury.Infrastructure.Bootstrap;

public static partial class TreasuryInitializer
{
    private const int MaxAttempts = 5;

    // Un número cualquiera, igual en todas las instancias y en todas las versiones.
    private const long MigrationLockKey = 7_265_317_709;

    /// <summary>
    /// Aplica las migraciones pendientes, de a una instancia por vez. Reintenta solo fallas transitorias (la base todavía
    /// está arrancando); si no puede, lo registra como Critical y relanza para que la aplicación no arranque sin un libro
    /// de saldos confiable.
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
                    await MigrateAsync(database, cancellationToken);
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

    // EF bloquea cada migración por separado, pero lee una sola vez cuáles faltan: con varias pendientes, dos instancias
    // que arrancan juntas aplicarían la misma y una se caería. Este bloqueo cubre todas, y la que espera encuentra la base
    // al día. Va en una conexión sin pool: cerrarla lo suelta, también si la migración falla o el proceso se corta.
    private static async Task MigrateAsync(DatabaseFacade database, CancellationToken cancellationToken)
    {
        var creator = database.GetService<IRelationalDatabaseCreator>();
        if (!await creator.ExistsAsync(cancellationToken))
        {
            await creator.CreateAsync(cancellationToken);
        }

        var connectionString = new NpgsqlConnectionStringBuilder(database.GetConnectionString()) { Pooling = false }.ConnectionString;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var migrationLock = new NpgsqlCommand("SELECT pg_advisory_lock($1)", connection)
        {
            // Sin límite: lo que tarde la otra instancia en migrar.
            CommandTimeout = 0,
            Parameters = { new NpgsqlParameter { Value = MigrationLockKey } },
        };
        await migrationLock.ExecuteNonQueryAsync(cancellationToken);

        await database.MigrateAsync(cancellationToken);
    }

    // EF puede envolver la excepción de Npgsql, por eso se recorre la cadena.
    private static bool IsTransient(Exception? exception) =>
        exception is not null && (exception is NpgsqlException { IsTransient: true } || IsTransient(exception.InnerException));

    [LoggerMessage(1008, LogLevel.Critical, "Database migration failed. The application will not start")]
    private static partial void LogMigrationFailed(ILogger logger, Exception exception);

    [LoggerMessage(1009, LogLevel.Warning, "Database not ready (attempt {Attempt} of {MaxAttempts}): {Reason}")]
    private static partial void LogMigrationRetry(ILogger logger, int attempt, int maxAttempts, string reason);
}
