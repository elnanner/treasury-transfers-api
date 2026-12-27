using DispatchR.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Treasury.Application.Abstractions;
using Treasury.Application.Behaviors;
using Treasury.Infrastructure.Persistence;
using Treasury.Infrastructure.Persistence.Repositories;

namespace Treasury.Infrastructure.Bootstrap;

/// <summary>Composition root: el único lugar que conoce las implementaciones concretas.</summary>
public static class TreasuryServiceCollectionExtensions
{
    public const string ConnectionStringName = "Treasury";

    // El título tiene que ser igual al del README: lo comprueba un test.
    private const string LocalRunHelp = "See README.md, section \"Desde el IDE: F5 o dotnet run\".";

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
        services.AddSingleton(_ => ReadDatabaseSettings(configuration));

        // DbContext y repositorios son Scoped: cada pedido tiene los suyos y no comparte saldos leídos con otro.
        services.AddDbContext<TreasuryDbContext>((provider, options) =>
            options
                .UseNpgsql(BuildConnectionString(configuration, provider.GetRequiredService<DatabaseSettings>()))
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

    // Npgsql abre hasta 100 conexiones y PostgreSQL admite 100 en total: con la API sola ya se rechazaban pedidos. Se aplica
    // acá para que el tope no dependa de quien escriba la connection string.
    private static string BuildConnectionString(IConfiguration configuration, DatabaseSettings settings)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException($"Missing configuration 'ConnectionStrings:{ConnectionStringName}'. {LocalRunHelp}");
        }

        try
        {
            return new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = settings.MaxPoolSize }.ConnectionString;
        }
        catch (Exception)
        {
            // Sin la excepción original, ni como interna: su texto repite partes de la cadena, que puede ser la contraseña.
            throw new InvalidOperationException(
                $"Configuration 'ConnectionStrings:{ConnectionStringName}' is not a valid connection string. "
                + $"A password with ';' must be quoted. {LocalRunHelp}");
        }
    }

    private static DatabaseSettings ReadDatabaseSettings(IConfiguration configuration)
    {
        var maxPoolSize = configuration.GetValue<int>("Database:MaxPoolSize");
        var lockTimeout = configuration.GetValue<TimeSpan>("Database:LockTimeout");

        // Un límite menor a 1 ms se enviaría como 0, que para PostgreSQL es esperar para siempre.
        return maxPoolSize < 1 ? throw new InvalidOperationException("'Database:MaxPoolSize' must be at least 1.")
            : lockTimeout < TimeSpan.FromMilliseconds(1) ? throw new InvalidOperationException("'Database:LockTimeout' must be at least 1 ms.")
            : new DatabaseSettings(maxPoolSize, lockTimeout);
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
                typeof(ConcurrencyRetryBehavior<,>),
                typeof(DuplicateOperationRetryBehavior<,>),
                typeof(TransactionBehavior<,>),
            ];
        });
}
