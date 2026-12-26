using DispatchR.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Treasury.Application.Abstractions;
using Treasury.Application.Behaviors;
using Treasury.Infrastructure.Persistence;
using Treasury.Infrastructure.Persistence.Repositories;

namespace Treasury.Infrastructure.Bootstrap;

/// <summary>Composition root: el único lugar que conoce las implementaciones concretas.</summary>
public static class TreasuryServiceCollectionExtensions
{
    public const string ConnectionStringName = "Treasury";

    public static IServiceCollection AddTreasury(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSingleton(TimeProvider.System);

        return services
            .AddPersistence(configuration)
            .AddMediator()
            .AddObservability(configuration);
    }

    private static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        // DbContext y repositorios son Scoped: cada pedido tiene los suyos y no comparte saldos leídos con otro.
        services.AddDbContext<TreasuryDbContext>(options =>
            options.UseNpgsql(configuration.GetConnectionString(ConnectionStringName) is { Length: > 0 } connectionString
                ? connectionString
                : throw new InvalidOperationException($"Missing configuration 'ConnectionStrings:{ConnectionStringName}'.")));
        services.AddScoped<IAccountRepository, AccountRepository>();

        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("database", timeout: TimeSpan.FromSeconds(3));

        return services;
    }

    private static IServiceCollection AddMediator(this IServiceCollection services) =>
        services.AddDispatchR(options =>
        {
            options.Assemblies.Add(typeof(LoggingBehavior<,>).Assembly);
            options.RegisterNotifications = false;
            options.RegisterPipelines = true;
            // El primero es el más externo. Un behavior que no esté en esta lista no tiene orden garantizado.
            options.PipelineOrder = [typeof(LoggingBehavior<,>)];
        });
}
