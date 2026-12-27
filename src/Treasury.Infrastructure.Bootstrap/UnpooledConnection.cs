using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;

namespace Treasury.Infrastructure.Bootstrap;

internal static class UnpooledConnection
{
    /// <summary>
    /// Una conexión propia a la misma base, todavía cerrada. No ocupa ni espera lugar en el pool, y cerrarla termina la
    /// sesión en PostgreSQL.
    /// </summary>
    public static NpgsqlConnection CreateUnpooledConnection(this DatabaseFacade database) =>
        new(new NpgsqlConnectionStringBuilder(database.GetConnectionString()) { Pooling = false }.ConnectionString);
}
