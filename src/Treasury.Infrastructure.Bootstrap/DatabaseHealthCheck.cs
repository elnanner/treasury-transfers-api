using Microsoft.Extensions.Diagnostics.HealthChecks;
using Treasury.Infrastructure.Persistence;

namespace Treasury.Infrastructure.Bootstrap;

internal sealed class DatabaseHealthCheck(TreasuryDbContext dbContext) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        await dbContext.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("The database is not reachable.");
}
