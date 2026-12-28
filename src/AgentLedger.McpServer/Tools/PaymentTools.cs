using Microsoft.AspNetCore.Authorization;
using System.ComponentModel;
using System.Security.Cryptography;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace AgentLedger.McpServer.Tools;

public sealed record ProposalAnswer(Guid ProposalId, string Status, string Reason, string Amount);
public sealed record ProposalState(Guid ProposalId, string Status, string InvoiceNumber, string VendorName, string Amount, string? Reason, DateTimeOffset CreatedAt);

/// <summary>There is deliberately no tool that approves or executes a payment.</summary>
[McpServerToolType]
public class PaymentTools(LedgerApi api, TimeProvider clock)
{
    [Authorize(Scopes.Propose)]
    [McpServerTool(Name = "propose_payment", Title = "Propose a payment", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Asks for the payment of one matched invoice. You cannot decide the payment: fixed rules answer at once with " +
                 "AutoApproved, NeedsHuman (a person decides later) or Rejected, and with the reason. The amount and the bank account come from " +
                 "our own records. Use it only when the user asks to pay or to process an invoice. If it is Rejected, report the reason and do not try again.")]
    public async Task<ProposalAnswer> ProposePayment(
        [Description("The invoiceId (a GUID) from search_invoices")] string invoiceId,
        [Description("Why this invoice should be paid now, in one or two sentences, from facts that other tools returned. An auditor reads this.")] string justification,
        CancellationToken ct = default)
    {
        var id = ToolInput.Id(invoiceId, "invoiceId", "Call search_invoices to get it.");
        if (string.IsNullOrWhiteSpace(justification) || justification.Length > 2000)
            throw new McpException("The justification must have between 1 and 2000 characters.");

        var invoice = await api.GetAsync<ApiInvoice>($"invoices/{id}", ct);
        var key = IdempotencyKey(id, invoice.Status, justification, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));

        var p = await api.ProposeAsync<ApiDecision>(new { invoiceId = id, justification }, key, ct);
        return new ProposalAnswer(p.ProposalId, p.Status, p.Reason, p.Amount);
    }

    [Authorize(Scopes.Read)]
    [McpServerTool(Name = "get_proposal_status", Title = "Get the status of a proposal", ReadOnly = true, OpenWorld = false)]
    [Description("Says what happened to a payment proposal: AutoApproved or Approved (paid), NeedsHuman (still waiting for a person) or Rejected, with the reason. " +
                 "Use it when the user asks about an earlier proposal.")]
    public async Task<ProposalState> GetProposalStatus(
        [Description("The proposalId (a GUID) from propose_payment")] string proposalId,
        CancellationToken ct = default)
    {
        var id = ToolInput.Id(proposalId, "proposalId", "propose_payment returns it.");
        var p = await api.GetAsync<ApiProposal>($"payment-proposals/{id}", ct);
        return new ProposalState(p.Id, p.Status, p.InvoiceNumber, p.Vendor, Text.Money(p.Amount, p.Currency), p.DecisionReason, p.CreatedAt);
    }

    /// <summary>
    /// The same request on the same day gives the same key, so a repeated call gets the first answer again (Step 6).
    /// The status is part of it: after a match has made the invoice payable, asking again is a new request.
    /// Matched and Paid count as the same, because our own first request turns one into the other.
    /// </summary>
    public static string IdempotencyKey(Guid invoiceId, string status, string justification, DateOnly today)
    {
        var state = status is "Matched" or "Paid" ? "payable" : status;
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new object[] { invoiceId, state, justification.Trim(), today }));
        return $"mcp-{Convert.ToHexStringLower(hash)}";
    }

    private sealed record ApiInvoice(string Status);
    private sealed record ApiDecision(Guid ProposalId, string Status, string Reason, string Amount);
    private sealed record ApiProposal(Guid Id, string Status, string InvoiceNumber, string Vendor, decimal Amount, string Currency, string? DecisionReason, DateTimeOffset CreatedAt);
}