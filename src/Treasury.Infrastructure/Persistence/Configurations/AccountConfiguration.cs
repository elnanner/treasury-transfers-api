using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Treasury.Domain;

namespace Treasury.Infrastructure.Persistence.Configurations;

internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    private const string BalanceAmount = "BalanceAmount";

    public void Configure(EntityTypeBuilder<Account> builder)
    {
        // Red de seguridad: la regla del saldo vive en Account. Si la base rechaza un saldo negativo es un bug propio (500).
        builder.ToTable("accounts", table => table.HasCheckConstraint("CK_accounts_balance_non_negative", "balance >= 0"));

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).HasColumnName("id").HasMaxLength(64);

        builder.Property(a => a.Currency).IsCurrencyCode("currency");

        // Se mapea el monto y no Balance, que es calculado: arma el Money con la escala de su moneda.
        builder.Ignore(a => a.Balance);
        builder.Property<decimal>(BalanceAmount).IsMoneyAmount("balance");

        builder.Property(a => a.Kind).HasColumnName("kind").HasMaxLength(16).HasConversion<string>();

        builder.Property(a => a.Status).HasColumnName("status").HasMaxLength(16).HasConversion<string>();
        builder.Ignore(a => a.IsActive);

        builder.Property(a => a.Version).HasColumnName("version");

        // Cuentas del enunciado.
        builder.HasData(
            Seed("ACC-USD-1", Currency.USD, 10000.00m),
            Seed("ACC-USD-2", Currency.USD, 500.00m),
            Seed("ACC-ARS-1", Currency.ARS, 1000000.00m),
            Seed("ACC-CLP-1", Currency.CLP, 0m),
            Seed("ACC-FROZEN", Currency.USD, 9999.00m, status: AccountStatus.Frozen));

        // Cuentas de sistema para las conversiones, una por moneda.
        builder.HasData(Bridge(Currency.USD), Bridge(Currency.ARS), Bridge(Currency.CLP));
    }

    private static object Seed(
        string id, Currency currency, decimal balance, AccountKind kind = AccountKind.Customer, AccountStatus status = AccountStatus.Active) =>
        new { Id = id, Currency = currency, Kind = kind, Status = status, BalanceAmount = balance, Version = 0L };

    private static object Bridge(Currency currency) =>
        Seed(Account.FxBridgeId(currency), currency, 0m, AccountKind.FxBridge);
}
