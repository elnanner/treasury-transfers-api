using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Treasury.Domain;

namespace Treasury.Infrastructure.Persistence.Configurations;

internal sealed class LedgerTransactionConfiguration : IEntityTypeConfiguration<LedgerTransaction>
{
    /// <summary>TreasuryDbContext lo busca por nombre para reconocer una operación repetida.</summary>
    public const string OperationIdIndex = "IX_ledger_transactions_operation_id";

    public void Configure(EntityTypeBuilder<LedgerTransaction> builder)
    {
        builder.ToTable("ledger_transactions");

        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(t => t.OperationId).HasColumnName("operation_id");
        // Decide quién ganó cuando dos copias del mismo pedido llegan juntas: buscar antes de insertar no alcanza.
        builder.HasIndex(t => t.OperationId).IsUnique().HasDatabaseName(OperationIdIndex);
        builder.Property(t => t.RequestFingerprint).HasColumnName("request_fingerprint").HasMaxLength(64);
        builder.Property(t => t.Status).HasColumnName("status").HasMaxLength(16).HasConversion<string>();
        builder.Property(t => t.SourceAccountId).HasColumnName("source_account_id").HasMaxLength(64);
        builder.Property(t => t.TargetAccountId).HasColumnName("target_account_id").HasMaxLength(64);

        builder.Ignore(t => t.AmountDebited);
        builder.Property<decimal>("DebitedAmount").IsMoneyAmount("amount_debited");
        builder.Property<Currency>("SourceCurrency").IsCurrencyCode("source_currency");

        builder.Ignore(t => t.AmountCredited);
        builder.Property<decimal>("CreditedAmount").IsMoneyAmount("amount_credited");
        builder.Property<Currency>("TargetCurrency").IsCurrencyCode("target_currency");

        // Los mismos 6 decimales que acepta el comando: lo guardado es lo aplicado.
        builder.Property(t => t.FxRate).HasColumnName("fx_rate").HasPrecision(18, 6);

        builder.Property(t => t.CreatedAt).HasColumnName("created_at");

        builder.HasMany(t => t.Entries).WithOne().HasForeignKey("TransactionId").OnDelete(DeleteBehavior.Restrict);

        // Una cuenta con movimientos no se puede borrar.
        builder.HasOne<Account>().WithMany().HasForeignKey(t => t.SourceAccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Account>().WithMany().HasForeignKey(t => t.TargetAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
