using AgentLedger.Core.Policy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AgentLedger.Api.Data.Configurations;

public class AgentPolicyConfiguration : IEntityTypeConfiguration<AgentPolicy>
{
    public void Configure(EntityTypeBuilder<AgentPolicy> builder)
    {
        builder.ToTable("AgentPolicies", t =>
        {
            t.HasCheckConstraint("CK_AgentPolicies_Limits_Positive",
                "\"HumanReviewThreshold\" > 0 AND \"MaxSinglePayment\" > 0 AND \"DailyBudget\" > 0");
            t.HasCheckConstraint("CK_AgentPolicies_Threshold_NotAboveCap",
                "\"HumanReviewThreshold\" <= \"MaxSinglePayment\"");
        });
        builder.HasKey(a => a.Id);
        builder.Property(a => a.RequestedBy).HasMaxLength(100);
        builder.Property(a => a.Currency).HasMaxLength(3).IsFixedLength();

        // One policy per requester per currency, so "which limits apply?" always has one answer.
        builder.HasIndex(a => new { a.RequestedBy, a.Currency }).IsUnique();
    }
}
