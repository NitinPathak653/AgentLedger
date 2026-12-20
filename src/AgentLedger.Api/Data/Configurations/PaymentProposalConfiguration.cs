using AgentLedger.Core.Invoices;
using AgentLedger.Core.Payments;
using AgentLedger.Core.Vendors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AgentLedger.Api.Data.Configurations;

public class PaymentProposalConfiguration : IEntityTypeConfiguration<PaymentProposal>
{
    public void Configure(EntityTypeBuilder<PaymentProposal> builder)
    {
        builder.HasKey(p => p.Id);
        builder.Property(p => p.BankAccount).HasMaxLength(34);
        builder.Property(p => p.RequestedBy).HasMaxLength(100);
        builder.Property(p => p.Justification).HasMaxLength(4000);
        builder.Property(p => p.DecisionReason).HasMaxLength(1000);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);

        builder.ComplexProperty(p => p.Amount, money =>
        {
            money.Property(m => m.Amount).HasColumnName("Amount");
            money.Property(m => m.Currency).HasColumnName("Currency").HasMaxLength(3).IsFixedLength();
        });

        builder.HasOne<Invoice>().WithMany().HasForeignKey(p => p.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Vendor>().WithMany().HasForeignKey(p => p.VendorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(p => p.Status);
    }
}