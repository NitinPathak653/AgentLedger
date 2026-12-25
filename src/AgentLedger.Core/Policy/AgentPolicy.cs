using AgentLedger.Core.Common;

namespace AgentLedger.Core.Policy;

/// <summary>
/// The limits for one requester (an agent, or a person) in one currency.
/// This is data, not code: finance can change a limit without a new release.
/// </summary>
public class AgentPolicy
{
    public Guid Id { get; private set; }
    public string RequestedBy { get; private set; } = null!;   // e.g. "agent:ap-agent-1"
    public string Currency { get; private set; } = null!;
    public decimal HumanReviewThreshold { get; private set; }   // above this, a person must look
    public decimal MaxSinglePayment { get; private set; }       // above this, never
    public decimal DailyBudget { get; private set; }            // most it may auto-approve per day
    public bool IsEnabled { get; private set; }                 // the kill switch

    private AgentPolicy() { } // for EF Core

    public AgentPolicy(string requestedBy, string currency, decimal humanReviewThreshold,
        decimal maxSinglePayment, decimal dailyBudget)
    {
        if (string.IsNullOrWhiteSpace(requestedBy))
            throw new ArgumentException("A policy must say whose limits these are.", nameof(requestedBy));
        if (humanReviewThreshold <= 0m || maxSinglePayment <= 0m || dailyBudget <= 0m)
            throw new ArgumentOutOfRangeException(nameof(maxSinglePayment), "Limits must be positive.");
        if (humanReviewThreshold > maxSinglePayment)
            throw new ArgumentException("The human review threshold cannot be above the payment cap.", nameof(humanReviewThreshold));

        Id = Guid.CreateVersion7();
        RequestedBy = requestedBy.Trim();
        Currency = Money.Zero(currency).Currency; // reuses Money's currency validation
        HumanReviewThreshold = humanReviewThreshold;
        MaxSinglePayment = maxSinglePayment;
        DailyBudget = dailyBudget;
        IsEnabled = true;
    }

    public void Disable() => IsEnabled = false;
    public void Enable() => IsEnabled = true;
}
