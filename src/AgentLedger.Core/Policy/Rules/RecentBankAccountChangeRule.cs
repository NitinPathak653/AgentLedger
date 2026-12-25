using AgentLedger.Core.Payments;

namespace AgentLedger.Core.Policy.Rules;

/// <summary>A freshly changed bank account is the classic sign of invoice fraud: a person must check it.</summary>
public sealed class RecentBankAccountChangeRule(TimeSpan window) : IPaymentRule
{
    public RecentBankAccountChangeRule() : this(TimeSpan.FromDays(7)) { }

    public RuleResult Evaluate(PaymentProposal p, PolicyContext ctx)
    {
        var age = ctx.Now - ctx.Vendor.BankAccountChangedAt;

        return age < window
            ? RuleResult.NeedsHuman($"Vendor's bank account changed {age.TotalDays:0.#} days ago (less than {window.TotalDays:0} days)")
            : RuleResult.Pass($"Vendor's bank account unchanged for {age.TotalDays:0} days");
    }
}
