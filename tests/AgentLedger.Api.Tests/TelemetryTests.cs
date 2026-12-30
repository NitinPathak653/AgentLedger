using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net.Http.Json;
using System.Text.Json;
using AgentLedger.Agent;
using AgentLedger.AI;
using AgentLedger.AI.Tests;
using AgentLedger.Api.Policy;
using Microsoft.Extensions.AI;
using static AgentLedger.AI.Tests.FakeChatClient;

namespace AgentLedger.Api.Tests;

/// <summary>Step 18: one run is one trace, and the trace does not repeat what the documents say.</summary>
[Collection("api")]
public sealed class TelemetryTests : IDisposable
{
    private readonly ApiFactory _api;
    private readonly List<Activity> _spans = [];
    private readonly ActivityListener _listener;
    private readonly string _folder = Directory.CreateTempSubdirectory("agentledger-runs-").FullName;

    public TelemetryTests(ApiFactory api)
    {
        _api = api;
        _listener = new ActivityListener // plays the dashboard
        {
            ShouldListenTo = source => source.Name.StartsWith("AgentLedger."),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = span => { lock (_spans) _spans.Add(span); },
        };
        ActivitySource.AddActivityListener(_listener);
    }

    public void Dispose()
    {
        _listener.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private static readonly AITool[] Tools =
    [
        AIFunctionFactory.Create((string invoiceId) => $$"""{"invoiceNumber":"INV-1","status":"Planned","payOn":"{{DateTime.UtcNow:yyyy-MM-dd}}"}""", "get_payment_plan"),
        AIFunctionFactory.Create((string invoiceId, string justification) => """{"status":"AutoApproved","reason":"SECRET-RESULT"}""", "propose_payment"),
    ];

    private static ChatResponse Plan() => Wants("get_payment_plan", new { invoiceId = "1" });
    private static ChatResponse Propose() => Wants("propose_payment", new { invoiceId = "1", justification = "SECRET-JUSTIFICATION" });

    private Task<AgentRun> RunAsync(RunLimits limits, params ChatResponse[] script) =>
        new InvoiceAgent(ChatClientFactory.Watched(new FakeChatClient(script)), Tools, TimeProvider.System, limits, new ModelPrice(2m, 10m), new RunStore(_folder))
            .ProcessAsync("INV-1");

    /// <summary>Other test classes run at the same time and make spans too, so we only take those of one trace.</summary>
    private List<Activity> SpansOf(string? traceId)
    {
        lock (_spans) return _spans.Where(s => s.TraceId.ToString() == traceId).OrderBy(s => s.StartTimeUtc).ToList();
    }

    [Fact]
    public async Task One_run_is_one_trace()
    {
        var run = await RunAsync(new RunLimits(), Plan(), Propose(), Says("Done."));

        var saved = Assert.Single(new RunStore(_folder).Load(DateOnly.FromDateTime(DateTime.UtcNow)));
        Assert.Equal(run.TraceId, saved.TraceId); // the file knows where to look in the dashboard
        var spans = SpansOf(run.TraceId);
        var root = Assert.Single(spans, s => s.ParentSpanId == default);
        Assert.Equal(("process_invoice", "INV-1"), (root.OperationName, root.GetTagItem("agentledger.invoice")));
        Assert.Equal(3, spans.Count(s => s.OperationName.StartsWith("chat")));
        Assert.Equal(["execute_tool get_payment_plan", "execute_tool propose_payment"],
            spans.Select(s => s.OperationName).Where(name => name.StartsWith("execute_tool")));
        Assert.Equal(("AutoApproved", 300L, 60L), (root.GetTagItem("agentledger.outcome"), root.GetTagItem("agentledger.input_tokens"), root.GetTagItem("agentledger.output_tokens")));
    }

    [Fact]
    public async Task The_trace_does_not_repeat_the_texts()
    {
        var run = await RunAsync(new RunLimits(), Plan(), Propose(), Says("SECRET-REPORT"));

        var spans = SpansOf(run.TraceId);
        Assert.NotEmpty(spans);
        var everything = string.Join("\n", spans.SelectMany(s => s.TagObjects).Select(tag => $"{tag.Key}={tag.Value}"));
        Assert.DoesNotContain("SECRET", everything);
    }

    [Fact]
    public async Task A_stopped_run_is_an_error_in_the_trace()
    {
        var run = await RunAsync(new RunLimits { ModelCalls = 2 }, Plan());

        var root = Assert.Single(SpansOf(run.TraceId), s => s.OperationName == "process_invoice");
        Assert.Equal((ActivityStatusCode.Error, "The limit of 2 model calls is reached."), (root.Status, root.StatusDescription));
    }

    [Fact]
    public async Task The_cost_of_a_run_is_counted()
    {
        using var meters = new MeterListener();
        var costs = new List<double>();
        meters.InstrumentPublished = (instrument, listener) => { if (instrument.Name == "agentledger.agent.cost") listener.EnableMeasurementEvents(instrument); };
        meters.SetMeasurementEventCallback<double>((_, cost, _, _) => { lock (costs) costs.Add(cost); });
        meters.Start();

        await RunAsync(new RunLimits(), Plan(), Propose(), Says("Done."));

        lock (costs) Assert.Contains(0.0012, costs); // 300 tokens * 2 $ + 60 tokens * 10 $, per million
    }

    [Fact]
    public async Task The_decision_belongs_to_the_trace_of_the_caller()
    {
        var invoiceId = await _api.RecordInvoiceAsync("PO-1028");
        var caller = ActivityTraceId.CreateRandom();
        var request = new HttpRequestMessage(HttpMethod.Post, "/payment-proposals") { Content = JsonContent.Create(new { invoiceId, justification = "SECRET" }) };
        request.Headers.Add("X-Requested-By", "agent:ap-agent-1");
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        request.Headers.Add("traceparent", $"00-{caller}-{ActivitySpanId.CreateRandom()}-01"); // what HttpClient sends by itself in real life

        var response = await _api.CreateClientWithKey(ApiFactory.McpServerKey).SendAsync(request);

        response.EnsureSuccessStatusCode();
        var answer = await response.Content.ReadFromJsonAsync<JsonElement>();
        var decision = Assert.Single(SpansOf(caller.ToString()), s => s.OperationName == "policy_decision");
        Assert.Equal("agent:ap-agent-1", decision.GetTagItem("agentledger.requested_by"));
        Assert.Equal(answer.GetProperty("proposalId").GetGuid(), decision.GetTagItem("agentledger.proposal_id"));
        Assert.Equal("Reject", decision.GetTagItem("agentledger.decision")); // Old Mill Packaging is not an active supplier (Step 5)
        Assert.Contains(decision.Events, rule => rule.Name == "VendorAllowlistRule"); // the rules that did not say yes
    }
}