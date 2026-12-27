using Npgsql;
using Testcontainers.PostgreSql;

namespace Treasury.IntegrationTests;

/// <summary>Un contenedor de PostgreSQL para toda la colección; cada test pide su propia base y no ve datos de otro.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public Task InitializeAsync() => _container.StartAsync();

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    /// <summary>Connection string a una base que todavía no existe: la crea la migración al arrancar la API.</summary>
    public string NewDatabase() =>
        new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Database = $"treasury_{Guid.NewGuid():N}",
            // Cada base tiene su pool: las conexiones que un test deja abiertas se suman a las de los demás y, con los
            // 5 minutos por defecto, superan las 100 que admite PostgreSQL.
            ConnectionIdleLifetime = 1,
            ConnectionPruningInterval = 1,
        }.ConnectionString;

    /// <summary>Crea la base vacía, como la deja Docker Compose antes del primer arranque de la API.</summary>
    public static Task CreateDatabaseAsync(string connectionString) =>
        ExecuteOnServerAsync(connectionString, database => $"CREATE DATABASE {database}");

    /// <summary>Simula una base que deja de estar mientras la API corre.</summary>
    public static Task DropDatabaseAsync(string connectionString) =>
        ExecuteOnServerAsync(connectionString, database => $"DROP DATABASE {database} WITH (FORCE)");

    private static async Task ExecuteOnServerAsync(string connectionString, Func<string?, string> sql)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        var database = builder.Database;
        builder.Database = "postgres";
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql(database), connection);
        await command.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "PostgreSQL";
}
