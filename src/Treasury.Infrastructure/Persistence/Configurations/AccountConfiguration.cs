using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Treasury.Domain;

namespace Treasury.Infrastructure.Persistence.Configurations;

internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    private const string BalanceAmount = "BalanceAmount";

    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable("accounts");

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasColumnName("id").HasMaxLength(64);

        builder.Property(a => a.Currency)
            .HasColumnName("currency")
            .HasMaxLength(3)
            .HasConversion(currency => currency.Code, code => Currency.FromCode(code));

        // Se mapea el monto y no Balance, que es calculado: arma el Money con la escala de su moneda.
        builder.Ignore(a => a.Balance);
        builder.Property<decimal>(BalanceAmount).HasColumnName("balance").HasColumnType("numeric(19,4)");

        builder.Property(a => a.Version).HasColumnName("version");

        // Cuentas del enunciado.
        builder.HasData(
            Seed("ACC-USD-1", Currency.USD, 10000.00m),
            Seed("ACC-USD-2", Currency.USD, 500.00m),
            Seed("ACC-ARS-1", Currency.ARS, 1000000.00m),
            Seed("ACC-CLP-1", Currency.CLP, 0m));
    }

    private static object Seed(string id, Currency currency, decimal balance) =>
        new { Id = id, Currency = currency, BalanceAmount = balance, Version = 0L };
}
