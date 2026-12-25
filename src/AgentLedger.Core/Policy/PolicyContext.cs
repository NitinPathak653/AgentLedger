using AgentLedger.Core.Common;
using AgentLedger.Core.Invoices;
using AgentLedger.Core.Payments;
using AgentLedger.Core.Vendors;

namespace AgentLedger.Core.Policy;

/// <summary>An earlier proposal for the same vendor, with the number of the invoice it paid.</summary>
public sealed record PriorProposal(Guid ProposalId, Guid InvoiceId, string InvoiceNumber, ProposalStatus Status);

/// <summary>
/// Everything the rules may look at, loaded before any rule runs.
/// Rules never touch the database or the clock: they only read this snapshot.
/// </summary>
public sealed record PolicyContext(
    Invoice Invoice,
    Vendor Vendor,
    AgentPolicy? AgentPolicy,
    Money AutoApprovedToday,
    IReadOnlyList<PriorProposal> PriorProposals,
    DateTimeOffset Now)
{
    /// <summary>
    /// The requester's policy, but only if it is switched on and really belongs to
    /// this requester and this currency. Anything else counts as "no policy".
    /// </summary>
    public AgentPolicy? ActivePolicyFor(PaymentProposal proposal) =>
        AgentPolicy is { IsEnabled: true } policy
        && policy.RequestedBy == proposal.RequestedBy
        && policy.Currency == proposal.Amount.Currency
            ? policy
            : null;

    public static string NoPolicyReason(PaymentProposal proposal) =>
        $"{proposal.RequestedBy} has no active policy for {proposal.Amount.Currency}";
}
