using AgentLedger.Core.Common;
using AgentLedger.Core.Payments;

namespace AgentLedger.Core.Tests.Payments;

public class PaymentProposalTests
{
    private static PaymentProposal NewProposal() => new(
        invoiceId: Guid.NewGuid(),
        vendorId: Guid.NewGuid(),
        amount: new Money(1200m, "EUR"),
        bankAccount: "de89 3704 0044 0532 0130 00",
        paymentDate: new DateOnly(2026, 12, 20),
        requestedBy: "agent:ap-agent-1",
        justification: "Matched invoice INV-1001, Net 30 terms.",
        createdAt: DateTimeOffset.UtcNow);

    [Fact]
    public void A_new_proposal_starts_pending()
    {
        Assert.Equal(ProposalStatus.Pending, NewProposal().Status);
    }

    [Fact]
    public void Bank_account_is_normalised()
    {
        Assert.Equal("DE89370400440532013000", NewProposal().BankAccount);
    }

    [Fact]
    public void A_rejected_proposal_cannot_be_approved_later()
    {
        var proposal = NewProposal();
        proposal.Reject("Bank account differs from vendor master data");

        Assert.Throws<InvalidOperationException>(() => proposal.ApproveByHuman("looks fine"));
    }

    [Fact]
    public void A_human_can_approve_a_proposal_waiting_for_them()
    {
        var proposal = NewProposal();
        proposal.SendToHuman("Amount above threshold");

        proposal.ApproveByHuman("Checked with the vendor by phone");

        Assert.Equal(ProposalStatus.Approved, proposal.Status);
    }

    [Fact]
    public void Zero_amount_is_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PaymentProposal(
            Guid.NewGuid(), Guid.NewGuid(), new Money(0m, "EUR"), "DE89", new DateOnly(2026, 12, 20),
            "agent:ap-agent-1", "test", DateTimeOffset.UtcNow));
    }
}