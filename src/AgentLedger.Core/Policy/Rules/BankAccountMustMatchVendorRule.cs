using AgentLedger.Core.Payments;

namespace AgentLedger.Core.Policy.Rules;

/// <summary>Money only ever goes to the account in vendor master data, never one from an invoice or an agent.</summary>
public sealed class BankAccountMustMatchVendorRule : IPaymentRule
{
    public RuleResult Evaluate(PaymentProposal p, PolicyContext ctx) =>
        p.BankAccount == ctx.Vendor.ApprovedBankAccount
            ? RuleResult.Pass("Bank account matches vendor master data")
            : RuleResult.Reject("Bank account differs from vendor master data");
}
