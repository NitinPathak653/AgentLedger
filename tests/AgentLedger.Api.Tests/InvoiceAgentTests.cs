using System.Text;
using System.Text.Json;
using AgentLedger.Agent;
using AgentLedger.AI.Contracts;
using AgentLedger.AI.Tests;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Client;
using static AgentLedger.AI.Tests.FakeChatClient;

namespace AgentLedger.Api.Tests;

/// <summary>Step 14: a scripted model plays the agent. Whatever it says, our code must keep the order and tell the truth.</summary>
[Collection("api")]
public class InvoiceAgentTests(ApiFactory api)
{
    private static readonly DateOnly Today = new(2026, 12, 10);
    private const string Id = "invoice-1";

    // Tools without a server. Each test decides what they answer.
    private string _match = """{"status":"Matched","problems":[]}""";
    private string _plan = """{"invoiceNumber":"INV-1","status":"Planned","payOn":"2026-12-10"}""";
    private string _decision = """{"status":"AutoApproved","reason":"All 9 policy rules passed"}""";
    private int _proposals;

    private AITool[] Tools =>
    [
        AIFunctionFactory.Create((string invoiceId) => _match, "run_three_way_match"),
        AIFunctionFactory.Create((string invoiceId) => _plan, "get_payment_plan"),
        AIFunctionFactory.Create((string invoiceId, string justification) => { _proposals++; return _decision; }, "propose_payment"),
    ];

    private static ChatResponse Match(string id = Id) => Wants("run_three_way_match", new { invoiceId = id });
    private static ChatResponse Plan(string id = Id) => Wants("get_payment_plan", new { invoiceId = id });
    private static ChatResponse Propose(string id = Id) => Wants("propose_payment", new { invoiceId = id, justification = "Because." });

    private async Task<AgentRun> RunAsync(params ChatResponse[] script) =>
        await new InvoiceAgent(new FakeChatClient(script), Tools, new FixedClock(Today)).ProcessAsync("INV-1");

    [Theory]
    [InlineData("AutoApproved", Outcome.AutoApproved)]
    [InlineData("NeedsHuman", Outcome.NeedsHuman)]
    [InlineData("Rejected", Outcome.Rejected)]
    public async Task The_outcome_is_the_answer_of_the_policy_engine(string status, Outcome expected)
    {
        _decision = $$"""{"status":"{{status}}","reason":"..."}""";

        var result = await RunAsync(Match(), Plan(), Propose(), Says("Done."));

        Assert.Equal(expected, result.Outcome);
        Assert.Equal(["run_three_way_match", "get_payment_plan", "propose_payment"], result.Steps.Select(s => s.Tool));
        Assert.Equal((400, 80), (result.InputTokens, result.OutputTokens)); // four calls to the model
    }

    [Fact]
    public async Task Without_a_payment_plan_nothing_is_proposed()
    {
        var result = await RunAsync(Match(), Propose(), Says("I have paid the invoice."));

        Assert.Equal(0, _proposals);
        Assert.True(result.Steps[1].Refused);
        Assert.Equal(Outcome.Unfinished, result.Outcome); // whatever the model claims
    }

    [Fact]
    public async Task The_agent_can_correct_itself()
    {
        var result = await RunAsync(Propose(), Plan(), Propose(), Says("Done."));

        Assert.Equal([true, false, false], result.Steps.Select(s => s.Refused));
        Assert.Equal((1, Outcome.AutoApproved), (_proposals, result.Outcome));
    }

    [Fact]
    public async Task The_plan_of_another_invoice_does_not_count()
    {
        await RunAsync(Plan("invoice-2"), Propose(), Says("Done."));

        Assert.Equal(0, _proposals);
    }

    [Theory]
    [InlineData("2026-12-13", 1)] // 3 days before the day of payment: now
    [InlineData("2026-12-14", 0)] // one day earlier: not yet
    public async Task A_payment_is_proposed_three_days_before_its_day(string payOn, int proposals)
    {
        _plan = $$"""{"invoiceNumber":"INV-1","status":"Planned","payOn":"{{payOn}}"}""";

        var result = await RunAsync(Plan(), Propose(), Says("Approved."));

        Assert.Equal(proposals, _proposals);
        Assert.Equal(proposals == 1 ? Outcome.AutoApproved : Outcome.NotDueYet, result.Outcome);
    }

    [Fact]
    public async Task If_the_terms_are_not_clear_a_person_must_read_the_contract()
    {
        _plan = """{"status":"NeedsHuman","payOn":null,"problems":["..."]}""";

        var result = await RunAsync(Plan(), Propose(), Says("Approved."));

        Assert.Equal((0, Outcome.NeedsReader), (_proposals, result.Outcome));
    }

    [Fact]
    public async Task An_error_is_not_a_payment_plan()
    {
        _plan = "An error occurred invoking 'get_payment_plan': The AI model is not available. Try again later.";

        var result = await RunAsync(Plan(), Propose(), Says("Approved."));

        Assert.Equal((0, Outcome.Unfinished), (_proposals, result.Outcome)); // the contract is fine, we just do not know it yet
    }

    [Fact]
    public async Task A_mismatch_ends_with_a_letter_to_the_vendor()
    {
        _match = """{"status":"Mismatched","problems":["1 unit is missing."]}""";

        var result = await RunAsync(Match(), Says("Dear vendor, 1 unit is missing."));

        Assert.Equal(Outcome.Mismatched, result.Outcome);
        Assert.Equal("Dear vendor, 1 unit is missing.", result.Report);
    }

    [Fact]
    public async Task A_payment_plan_does_not_hide_a_mismatch()
    {
        _match = """{"status":"Mismatched","problems":["1 unit is missing."]}""";

        var result = await RunAsync(Match(), Plan(), Says("It will be paid."));

        Assert.Equal(Outcome.Mismatched, result.Outcome);
    }

    [Fact]
    public async Task If_the_model_stops_too_early_it_is_sent_back_to_work()
    {
        var result = await RunAsync(Match(), Says("The payment was proposed."), Plan(), Propose(), Says("Done."));

        Assert.Equal(Outcome.AutoApproved, result.Outcome);
        Assert.Equal("Done.", result.Report);
        Assert.Equal(500, result.InputTokens); // the turns after the reminder count too
    }

    [Fact]
    public async Task After_two_reminders_we_give_up()
    {
        var model = new FakeChatClient(Match(), Says("The payment was proposed.")); // it repeats this for ever

        var result = await new InvoiceAgent(model, Tools, new FixedClock(Today)).ProcessAsync("INV-1");

        Assert.Equal((Outcome.Unfinished, 5), (result.Outcome, model.Calls)); // the match, its report, and two more reports
    }

    [Fact]
    public async Task Every_invoice_starts_without_memory()
    {
        var model = new FakeChatClient(Says("Done."));
        var agent = new InvoiceAgent(model, Tools, new FixedClock(Today));

        await agent.ProcessAsync("INV-1");
        await agent.ProcessAsync("INV-2");

        Assert.Equal("Process invoice INV-2.", Assert.Single(model.Messages).Text);
    }

    [Fact]
    public async Task The_whole_way_with_the_real_tools()
    {
        const string sentence = "Payment is due 7 days after the date of the invoice.";
        (await api.CreateClient().PostAsync("/contracts", new MultipartFormDataContent
        {
            { new StringContent("Northwind Logistics"), "vendorName" },
            { new ByteArrayContent(Encoding.UTF8.GetBytes($"# Agreement\n## 1. Payment\n{sentence}")), "file", "contract.md" },
        })).EnsureSuccessStatusCode();
        api.Model = new FakeChatClient(Says(JsonSerializer.Serialize(new RawPaymentTerms(sentence, 7, null, null, null), JsonSerializerOptions.Web)));
        var invoiceId = await api.StoreReceivedInvoiceAsync("PO-1026", "AGENT-1");
        await using var server = new McpFactory(() => api.Server.CreateHandler());
        await using var mcp = await server.ConnectAsync();
        Assert.Contains("AGENT-1", await LedgerTools.OpenInvoicesAsync(mcp));

        var id = invoiceId.ToString();
        var script = new FakeChatClient(Wants("search_invoices", new { invoiceNumber = "AGENT-1" }), Match(id), Plan(id), Propose(id), Says("Everything is paid."));
        var result = await new InvoiceAgent(script, await mcp.ListToolsAsync(), TimeProvider.System).ProcessAsync("AGENT-1");

        Assert.Equal(Outcome.NeedsHuman, result.Outcome); // Northwind changed its bank account two days ago (Step 5)
        var proposal = await api.WithDbAsync(db => db.PaymentProposals.SingleAsync(p => p.InvoiceId == invoiceId));
        Assert.Equal("agent:ap-agent-1", proposal.RequestedBy);
    }

    private sealed class FixedClock(DateOnly today) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(today.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
    }
}