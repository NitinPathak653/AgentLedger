using AgentLedger.Core.Payments;
using AgentLedger.Core.Policy.Rules;

namespace AgentLedger.Core.Policy;

/// <summary>One rule's answer, labelled with the rule's name.</summary>
public sealed record RuleVerdict(string Rule, Decision Decision, string Reason);

/// <summary>The engine's answer: the overall decision plus every rule's verdict.</summary>
public sealed record PolicyDecision(Decision Outcome, IReadOnlyList<RuleVerdict> Verdicts)
{
    private const int MaxReasonLength = 1000; // the DecisionReason column's size (Step 3)

    /// <summary>The verdicts that caused the outcome: every reject, or every needs-human, or all passes.</summary>
    public IEnumerable<RuleVerdict> Deciding => Verdicts.Where(v => v.Decision == Outcome);

    /// <summary>A one-line reason to store on the proposal and show to a person.</summary>
    public string Summary
    {
        get
        {
            var text = Outcome == Decision.AutoApprove
                ? $"All {Verdicts.Count} policy rules passed"
                : string.Join("; ", Deciding.Select(v => v.Reason).Distinct());
            return text.Length <= MaxReasonLength ? text : text[..(MaxReasonLength - 3)] + "...";
        }
    }

    /// <summary>Moves the proposal along its state machine (Step 2) to match this decision.</summary>
    public void ApplyTo(PaymentProposal proposal)
    {
        switch (Outcome)
        {
            case Decision.AutoApprove: proposal.AutoApprove(Summary); break;
            case Decision.NeedsHuman: proposal.SendToHuman(Summary); break;
            default: proposal.Reject(Summary); break;
        }
    }
}

/// <summary>
/// Runs every rule and combines their answers: the strictest answer wins.
/// Deterministic, no I/O, no clock: the same input always gives the same decision.
/// </summary>
public sealed class PolicyEngine
{
    private readonly IReadOnlyList<IPaymentRule> _rules;

    public PolicyEngine(IEnumerable<IPaymentRule> rules)
    {
        _rules = rules.ToList();
        if (_rules.Count == 0)
            throw new ArgumentException("A policy engine with no rules would approve everything.", nameof(rules));
    }

    /// <summary>The rules AgentLedger runs on every payment proposal.</summary>
    public static PolicyEngine CreateDefault() => new(
    [
        new RequesterMustHavePolicyRule(),
        new VendorAllowlistRule(),
        new InvoiceMustBePayableRule(),
        new BankAccountMustMatchVendorRule(),
        new RecentBankAccountChangeRule(TimeSpan.FromDays(7)),
        new DuplicateInvoiceRule(),
        new SinglePaymentCapRule(),
        new DailyBudgetRule(),
        new HumanReviewThresholdRule(),
    ]);

    public PolicyDecision Evaluate(PaymentProposal proposal, PolicyContext ctx)
    {
        var verdicts = new List<RuleVerdict>(_rules.Count);

        foreach (var rule in _rules)
        {
            RuleResult result;
            try
            {
                result = rule.Evaluate(proposal, ctx);
            }
            catch (Exception ex) // a broken rule must never let a payment through
            {
                result = RuleResult.Reject($"Rule failed to run: {ex.Message}");
            }

            verdicts.Add(new RuleVerdict(rule.GetType().Name, result.Decision, result.Reason));
        }

        var outcome = verdicts.Max(v => v.Decision); // strictest wins: Reject > NeedsHuman > AutoApprove
        return new PolicyDecision(outcome, verdicts);
    }
}
