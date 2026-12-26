using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Treasury.Infrastructure.Persistence;

/// <summary>
/// Solo para <c>dotnet ef migrations add</c>. No lleva connection string: generar una migración compara modelos y no
/// se conecta a ninguna base. Las migraciones las aplica la aplicación al arrancar.
/// </summary>
internal sealed class TreasuryDbContextDesignTimeFactory : IDesignTimeDbContextFactory<TreasuryDbContext>
{
    public TreasuryDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<TreasuryDbContext>().UseNpgsql().Options);
}
