using DispatchR.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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
            options
                .UseNpgsql(configuration.GetConnectionString(ConnectionStringName) is { Length: > 0 } connectionString
                    ? connectionString
                    : throw new InvalidOperationException($"Missing configuration 'ConnectionStrings:{ConnectionStringName}'."))
                // EF registra estas fallas y además lanza la excepción, que se registra una sola vez donde se atiende:
                // GlobalExceptionHandler en un pedido, TreasuryInitializer al arrancar. En Debug siguen disponibles.
                // Sin esto, crear una base vacía muestra un Error por __EFMigrationsHistory, que todavía no existe.
                .ConfigureWarnings(warnings => warnings.Log(
                    (RelationalEventId.ConnectionError, LogLevel.Debug),
                    (RelationalEventId.CommandError, LogLevel.Debug),
                    (RelationalEventId.TransactionError, LogLevel.Debug),
                    (CoreEventId.QueryIterationFailed, LogLevel.Debug),
                    (CoreEventId.SaveChangesFailed, LogLevel.Debug))));
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<ILedgerRepository, LedgerRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        services.AddSingleton<DatabaseAvailability>();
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
            options.PipelineOrder =
            [
                typeof(LoggingBehavior<,>),
                typeof(ValidationBehavior<,>),
                typeof(DuplicateOperationRetryBehavior<,>),
                typeof(TransactionBehavior<,>),
            ];
        });
}
