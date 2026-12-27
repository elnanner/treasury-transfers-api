using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Npgsql;
using Treasury.Infrastructure.Persistence;

namespace Treasury.Infrastructure.Bootstrap;

/// <summary>
/// Pregunta si PostgreSQL responde, con una conexión fuera del pool. Con una del pool, una cuenta trabada que ocupe todas
/// haría figurar caída a una base que está bien.
/// </summary>
internal sealed class DatabaseHealthCheck(TreasuryDbContext dbContext, DatabaseAvailability availability) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var isReachable = false;
        try
        {
            await using var connection = dbContext.Database.CreateUnpooledConnection();
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand("SELECT 1", connection);
            await command.ExecuteScalarAsync(cancellationToken);
            isReachable = true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Sin base, el nombre no se resuelve, la conexión se rechaza o PostgreSQL la corta: la respuesta es la misma.
        }
        finally
        {
            // También si se agota el tiempo de espera, que llega como cancelación.
            availability.Report(isReachable);
        }

        return isReachable ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy();
    }
}

/// <summary>
/// Recuerda si la base respondía, para registrar solo los cambios. El healthcheck pregunta cada pocos segundos: un log
/// por consulta mostraría una única caída como cientos de fallas.
/// </summary>
internal sealed partial class DatabaseAvailability(ILogger<DatabaseAvailability> logger)
{
    private bool _wasReachable = true;

    public void Report(bool isReachable)
    {
        if (Interlocked.Exchange(ref _wasReachable, isReachable) == isReachable)
        {
            return;
        }

        if (isReachable)
        {
            LogReachableAgain();
        }
        else
        {
            LogUnreachable();
        }
    }

    [LoggerMessage(1010, LogLevel.Warning, "The database stopped responding. The API is not ready")]
    private partial void LogUnreachable();

    [LoggerMessage(1011, LogLevel.Information, "The database is responding again. The API is ready")]
    private partial void LogReachableAgain();
}
