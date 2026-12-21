using AgentLedger.Core.Ledger;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AgentLedger.Api.Data.Configurations;

public class JournalEntryConfiguration : IEntityTypeConfiguration<JournalEntry>
{
    public void Configure(EntityTypeBuilder<JournalEntry> builder)
    {
        builder.HasKey(j => j.Id);
        builder.Property(j => j.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(j => j.Description).HasMaxLength(500);

        // Safety net: an invoice can be recorded once and paid once, and an entry reversed once.
        // Even a bug that calls "pay" twice cannot write a second payment.
        builder.HasIndex(j => new { j.Kind, j.SourceId }).IsUnique();

        builder.HasMany(j => j.Lines).WithOne().HasForeignKey("JournalEntryId").IsRequired().OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(j => j.Lines).AutoInclude();
    }
}

public class LedgerEntryConfiguration : IEntityTypeConfiguration<LedgerEntry>
{
    public void Configure(EntityTypeBuilder<LedgerEntry> builder)
    {
        builder.ToTable("LedgerEntries", t =>
            t.HasCheckConstraint("CK_LedgerEntries_Amount_NotZero", "\"Amount\" <> 0"));
        builder.HasKey(l => l.Id);
        builder.Property(l => l.AccountCode).HasMaxLength(10);
        builder.ComplexProperty(l => l.Amount, money =>
        {
            money.Property(m => m.Amount).HasColumnName("Amount");
            money.Property(m => m.Currency).HasColumnName("Currency").HasMaxLength(3).IsFixedLength();
        });
        builder.HasIndex(l => l.AccountCode);
    }
}