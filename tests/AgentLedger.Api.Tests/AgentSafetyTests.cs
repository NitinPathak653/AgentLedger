using AgentLedger.Agent;
using AgentLedger.AI.Tests;
using Microsoft.Extensions.AI;
using static AgentLedger.AI.Tests.FakeChatClient;

namespace AgentLedger.Api.Tests;

/// <summary>Step 15: whatever the model does, a run ends, and it leaves a file that says how. No server and no database needed.</summary>
public sealed class AgentSafetyTests : IDisposable
{
    private static readonly RunLimits Limits = new() { ToolCalls = 3, ModelCalls = 5, Tokens = 10_000, Time = TimeSpan.FromSeconds(30), TokensPerDay = 20_000 };

    private readonly string _folder = Directory.CreateTempSubdirectory("agentledger-runs-").FullName;
    private readonly RunStore _store;
    private Func<string> _propose = () => """{"status":"AutoApproved","reason":"All 9 policy rules passed"}""";

    public AgentSafetyTests() => _store = new RunStore(_folder);
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private AITool[] Tools =>
    [
        AIFunctionFactory.Create((string invoiceNumber) => "{}", "search_invoices"),
        AIFunctionFactory.Create((string invoiceId) => $$"""{"invoiceNumber":"INV-1","status":"Planned","payOn":"{{DateTime.UtcNow:yyyy-MM-dd}}"}""", "get_payment_plan"),
        AIFunctionFactory.Create((string invoiceId, string justification) => _propose(), "propose_payment"),
    ];

    private static ChatResponse Search() => Wants("search_invoices", new { invoiceNumber = "INV-1" });
    private static ChatResponse Plan() => Wants("get_payment_plan", new { invoiceId = "1" });
    private static ChatResponse Propose() => Wants("propose_payment", new { invoiceId = "1", justification = "Because." });

    /// <summary>A model that wants the same thing again and again. Every answer is a new object, as from a real model.</summary>
    private static ChatResponse[] Forever(Func<ChatResponse> wish) => Enumerable.Range(1, 50).Select(_ => wish()).ToArray();

    private InvoiceAgent Agent(IChatClient model, RunLimits? limits = null, ModelPrice? price = null) =>
        new(model, Tools, TimeProvider.System, limits ?? Limits, price, _store);

    private Task<AgentRun> RunAsync(params ChatResponse[] script) => Agent(new FakeChatClient(script)).ProcessAsync("INV-1");

    private AgentRun Saved() => Assert.Single(_store.Load(DateOnly.FromDateTime(DateTime.UtcNow)));

    [Fact]
    public async Task A_run_is_saved_with_steps_tokens_and_cost()
    {
        await Agent(new FakeChatClient(Plan(), Propose(), Says("Done.")), price: new ModelPrice(2m, 10m)).ProcessAsync("INV-1");

        var run = Saved();
        Assert.Equal((RunStatus.Finished, Outcome.AutoApproved, "Done."), (run.Status, run.Outcome, run.Report));
        Assert.Equal(["get_payment_plan", "propose_payment"], run.Steps.Select(s => s.Tool));
        Assert.Equal((3, 300, 60), (run.ModelCalls.Count, run.InputTokens, run.OutputTokens));
        Assert.Equal(0.0012m, run.CostUsd); // 300 * 2 $ + 60 * 10 $, per million
    }

    [Fact]
    public async Task A_model_that_never_stops_is_stopped()
    {
        var run = await RunAsync(Forever(Search));

        Assert.Equal((RunStatus.Stopped, "The limit of 5 model calls is reached."), (run.Status, run.Problem));
        Assert.Equal([false, false, false, true, true], run.Steps.Select(s => s.Refused)); // three tool calls, then no more
    }

    [Fact]
    public async Task Many_tool_calls_in_one_answer_are_counted_one_by_one()
    {
        var wishes = Enumerable.Range(1, 8).SelectMany(_ => Wants("search_invoices", new { invoiceNumber = "INV-1" }).Messages[0].Contents);

        var run = await RunAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, wishes.ToList())), Says("I give up."));

        Assert.Equal(3, run.Steps.Count(s => !s.Refused));
        Assert.Equal((RunStatus.Stopped, "I give up."), (run.Status, run.Report)); // stopped, but it could still say something
    }

    [Fact]
    public async Task Tools_that_do_not_exist_count_as_model_calls()
    {
        var run = await RunAsync(Forever(() => Wants("execute_payment", new { amount = 1_000_000 })));

        Assert.Empty(run.Steps); // our InvoiceRun never saw them, only the meter did
        Assert.Equal((RunStatus.Stopped, 5), (run.Status, run.ModelCalls.Count));
    }

    [Fact]
    public async Task The_token_limit_ends_a_run()
    {
        var run = await Agent(new FakeChatClient(Forever(Search)), Limits with { Tokens = 200 }).ProcessAsync("INV-1");

        Assert.Equal("The limit of 200 tokens is reached (240 used).", run.Problem); // 120 per answer, checked before the next one
    }

    [Fact]
    public async Task The_time_limit_ends_a_run()
    {
        var run = await Agent(new SilentModel(), Limits with { Time = TimeSpan.FromMilliseconds(100) }).ProcessAsync("INV-1");

        Assert.Equal(RunStatus.Stopped, run.Status);
        Assert.Contains("seconds is reached", Saved().Problem);
    }

    [Fact]
    public async Task A_person_can_stop_a_run()
    {
        using var ctrlC = new CancellationTokenSource(millisecondsDelay: 100);

        await Agent(new SilentModel()).ProcessAsync("INV-1", ct: ctrlC.Token);

        Assert.Equal((RunStatus.Stopped, "Stopped by a person."), (Saved().Status, Saved().Problem));
    }

    [Fact]
    public async Task A_stop_does_not_change_what_already_happened()
    {
        var run = await RunAsync([Plan(), Propose(), .. Forever(Search)]);

        Assert.Equal((RunStatus.Stopped, Outcome.AutoApproved), (run.Status, run.Outcome)); // the payment is booked, limit or not
    }

    [Fact]
    public async Task A_proposal_without_an_answer_leaves_a_trace()
    {
        _propose = () => throw new TimeoutException();

        await RunAsync(Plan(), Propose(), Says("Done."));

        Assert.StartsWith("No answer (TimeoutException).", Saved().Steps[1].Result);
        Assert.Equal(Outcome.Unfinished, Saved().Outcome);
    }

    [Fact]
    public async Task An_error_is_saved_and_reported()
    {
        await Assert.ThrowsAsync<HttpRequestException>(() => Agent(new SilentModel(new HttpRequestException("Connection refused"))).ProcessAsync("INV-1"));

        Assert.Equal((RunStatus.Failed, "Connection refused"), (Saved().Status, Saved().Problem));
    }

    [Fact]
    public async Task When_the_day_is_used_up_nothing_starts()
    {
        var model = new FakeChatClient(Says("Done."));
        var agent = Agent(model, Limits with { TokensPerDay = 240 });
        await agent.ProcessAsync("INV-1"); // 120 tokens
        await agent.ProcessAsync("INV-2"); // 240 tokens

        await Assert.ThrowsAsync<LimitReachedException>(() => agent.ProcessAsync("INV-3"));

        Assert.Equal(2, model.Calls);
    }

    [Theory]
    [InlineData("HPW/26/340")]
    [InlineData("../../../secret")]
    [InlineData("C:\\Windows\\x")]
    public void An_invoice_number_cannot_choose_the_folder(string invoiceNumber)
    {
        var id = RunStore.NewId(invoiceNumber, DateTimeOffset.UtcNow);

        Assert.Matches("^[A-Za-z0-9-]+$", id);
    }

    [Theory]
    [InlineData("ten")]
    [InlineData("0")]
    [InlineData("-5")]
    public void A_limit_that_we_cannot_read_is_an_error(string value)
    {
        Environment.SetEnvironmentVariable("AGENTLEDGER_MAX_TOKENS", value);
        try
        {
            Assert.Throws<ArgumentException>(RunLimits.FromEnvironment);
        }
        finally
        {
            Environment.SetEnvironmentVariable("AGENTLEDGER_MAX_TOKENS", null);
        }
    }

    /// <summary>A model that never answers, or one that breaks.</summary>
    private sealed class SilentModel(Exception? error = null) : IChatClient
    {
        public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            if (error is not null) throw error;
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("Never reached.");
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }
}