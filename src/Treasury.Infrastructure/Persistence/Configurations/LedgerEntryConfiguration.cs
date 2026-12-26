using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Treasury.Domain;

namespace Treasury.Infrastructure.Persistence.Configurations;

internal sealed class LedgerEntryConfiguration : IEntityTypeConfiguration<LedgerEntry>
{
    public void Configure(EntityTypeBuilder<LedgerEntry> builder)
    {
        builder.ToTable("ledger_entries");

        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property<Guid>("TransactionId").HasColumnName("transaction_id");
        builder.Property(e => e.AccountId).HasColumnName("account_id").HasMaxLength(64);
        builder.Property(e => e.Direction).HasColumnName("direction").HasMaxLength(6).HasConversion<string>();

        builder.Ignore(e => e.Amount);
        builder.Property<decimal>("EntryAmount").IsMoneyAmount("amount");
        builder.Property<Currency>("Currency").IsCurrencyCode("currency");

        builder.Property(e => e.CreatedAt).HasColumnName("created_at");

        builder.HasOne<Account>().WithMany().HasForeignKey(e => e.AccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
