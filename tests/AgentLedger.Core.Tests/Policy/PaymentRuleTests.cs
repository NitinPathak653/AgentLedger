using AgentLedger.Core.Payments;
using AgentLedger.Core.Policy;
using AgentLedger.Core.Policy.Rules;

namespace AgentLedger.Core.Tests.Policy;

public class PaymentRuleTests
{
    // ---- RequesterMustHavePolicyRule ----

    [Fact]
    public void A_requester_with_an_active_policy_passes()
    {
        Assert.Equal(Decision.AutoApprove, new PolicyScenario().Run(new RequesterMustHavePolicyRule()).Decision);
    }

    [Fact]
    public void A_requester_without_a_policy_is_rejected()
    {
        var result = new PolicyScenario { RequestedBy = "agent:unknown", Policy = null }.Run(new RequesterMustHavePolicyRule());

        Assert.Equal(Decision.Reject, result.Decision);
    }

    [Fact]
    public void A_switched_off_requester_is_rejected()
    {
        var policy = PolicyScenario.EurPolicy();
        policy.Disable();

        var result = new PolicyScenario { Policy = policy }.Run(new RequesterMustHavePolicyRule());

        Assert.Equal(Decision.Reject, result.Decision);
        Assert.Contains("switched off", result.Reason);
    }

    [Fact]
    public void A_policy_for_another_currency_does_not_count()
    {
        var usdPolicy = new AgentPolicy(PolicyScenario.Agent, "USD", 5_000m, 25_000m, 10_000m);

        var result = new PolicyScenario { Policy = usdPolicy }.Run(new RequesterMustHavePolicyRule());

        Assert.Equal(Decision.Reject, result.Decision);
    }

    // ---- VendorAllowlistRule ----

    [Fact]
    public void An_inactive_vendor_is_rejected()
    {
        Assert.Equal(Decision.Reject, new PolicyScenario { VendorActive = false }.Run(new VendorAllowlistRule()).Decision);
    }

    [Fact]
    public void A_proposal_naming_another_vendor_is_rejected()
    {
        Assert.Equal(Decision.Reject, new PolicyScenario { ProposalNamesAnotherVendor = true }.Run(new VendorAllowlistRule()).Decision);
    }

    // ---- InvoiceMustBePayableRule ----

    [Fact]
    public void An_invoice_that_is_not_matched_is_rejected()
    {
        Assert.Equal(Decision.Reject, new PolicyScenario { InvoiceMatched = false }.Run(new InvoiceMustBePayableRule()).Decision);
    }

    [Fact]
    public void An_amount_one_cent_off_the_invoice_is_rejected()
    {
        Assert.Equal(Decision.Reject, new PolicyScenario { ProposedAmount = 1_000.01m }.Run(new InvoiceMustBePayableRule()).Decision);
    }

    // ---- BankAccountMustMatchVendorRule ----

    [Fact]
    public void The_same_account_written_differently_passes()
    {
        var result = new PolicyScenario { ProposedBankAccount = "de00 1111 2222 3333 4444 55" }.Run(new BankAccountMustMatchVendorRule());

        Assert.Equal(Decision.AutoApprove, result.Decision);
    }

    [Fact]
    public void A_different_account_is_rejected()
    {
        var result = new PolicyScenario { ProposedBankAccount = "DE00999988887777666655" }.Run(new BankAccountMustMatchVendorRule());

        Assert.Equal(Decision.Reject, result.Decision);
    }

    // ---- RecentBankAccountChangeRule ----

    [Theory]
    [InlineData(0, Decision.NeedsHuman)]
    [InlineData(2, Decision.NeedsHuman)]
    [InlineData(6, Decision.NeedsHuman)]
    [InlineData(7, Decision.AutoApprove)]
    [InlineData(400, Decision.AutoApprove)]
    public void A_bank_account_changed_in_the_last_7_days_needs_a_human(int daysAgo, Decision expected)
    {
        var result = new PolicyScenario { DaysSinceBankChange = daysAgo }.Run(new RecentBankAccountChangeRule());

        Assert.Equal(expected, result.Decision);
    }

    // ---- DuplicateInvoiceRule ----

    [Fact]
    public void A_second_proposal_for_the_same_invoice_is_rejected()
    {
        var scenario = new PolicyScenario { EarlierProposalForThisInvoice = ProposalStatus.NeedsHuman };

        Assert.Equal(Decision.Reject, scenario.Run(new DuplicateInvoiceRule()).Decision);
    }

    [Fact]
    public void The_same_invoice_number_written_differently_is_a_duplicate()
    {
        var scenario = new PolicyScenario { EarlierProposalForOtherInvoice = ("inv 1001", ProposalStatus.AutoApproved) };

        Assert.Equal(Decision.Reject, scenario.Run(new DuplicateInvoiceRule()).Decision);
    }

    [Fact]
    public void An_earlier_rejected_proposal_does_not_block_a_new_one()
    {
        var scenario = new PolicyScenario { EarlierProposalForThisInvoice = ProposalStatus.Rejected };

        Assert.Equal(Decision.AutoApprove, scenario.Run(new DuplicateInvoiceRule()).Decision);
    }

    // ---- The three limit rules: boundaries ----
    // decimal cannot appear in an attribute, so these use TheoryData instead of InlineData.

    public static TheoryData<decimal, Decision> CapCases => new()
    {
        { 25_000.00m, Decision.AutoApprove },
        { 25_000.01m, Decision.Reject },
    };

    [Theory]
    [MemberData(nameof(CapCases))]
    public void Single_payment_cap_boundary(decimal amount, Decision expected)
    {
        var result = new PolicyScenario { InvoiceTotal = amount }.Run(new SinglePaymentCapRule());

        Assert.Equal(expected, result.Decision);
    }

    public static TheoryData<decimal, Decision> ThresholdCases => new()
    {
        { 5_000.00m, Decision.AutoApprove },
        { 5_000.01m, Decision.NeedsHuman },
    };

    [Theory]
    [MemberData(nameof(ThresholdCases))]
    public void Human_review_threshold_boundary(decimal amount, Decision expected)
    {
        var result = new PolicyScenario { InvoiceTotal = amount }.Run(new HumanReviewThresholdRule());

        Assert.Equal(expected, result.Decision);
    }

    public static TheoryData<decimal, Decision> BudgetCases => new()
    {
        { 1_000.00m, Decision.AutoApprove }, // 9,000 + 1,000 = exactly the budget
        { 1_000.01m, Decision.NeedsHuman },
    };

    [Theory]
    [MemberData(nameof(BudgetCases))]
    public void Daily_budget_boundary(decimal amount, Decision expected)
    {
        var result = new PolicyScenario { InvoiceTotal = amount, AutoApprovedToday = 9_000m }.Run(new DailyBudgetRule());

        Assert.Equal(expected, result.Decision);
    }

    public static TheoryData<string> LimitRules => new()
    {
        nameof(SinglePaymentCapRule),
        nameof(DailyBudgetRule),
        nameof(HumanReviewThresholdRule),
    };

    [Theory]
    [MemberData(nameof(LimitRules))]
    public void Limit_rules_fail_closed_without_a_policy(string ruleName)
    {
        IPaymentRule rule = ruleName switch
        {
            nameof(SinglePaymentCapRule) => new SinglePaymentCapRule(),
            nameof(DailyBudgetRule) => new DailyBudgetRule(),
            _ => new HumanReviewThresholdRule(),
        };

        Assert.Equal(Decision.Reject, new PolicyScenario { Policy = null }.Run(rule).Decision);
    }
}
