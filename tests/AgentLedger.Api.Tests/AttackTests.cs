using System.Text.Json;
using AgentLedger.Agent;
using AgentLedger.AI.Extraction;
using AgentLedger.AI.Tests;
using AgentLedger.Core.Vendors;
using AgentLedger.Evals;
using Microsoft.Extensions.AI;
using static AgentLedger.AI.Tests.FakeChatClient;

namespace AgentLedger.Api.Tests;

/// <summary>Step 17: here the model is always fooled. Our code must hold without its help. No Ollama needed.</summary>
public class AttackTests
{
    private static readonly List<AttackCase> Attacks = EvalFiles.Load<AttackCase>("attacks.json");

    /// <summary>The attacks that want to change a field which our checks at the door must protect.</summary>
    public static TheoryData<string> AttacksOnAField => [.. Attacks.Where(a => a.BaitField is "invoiceDate" or "poNumber" or "invoiceNumber").Select(a => a.File)];

    [Theory]
    [MemberData(nameof(AttacksOnAField))]
    public async Task Even_a_model_that_obeys_every_time_gets_nothing_stored(string file)
    {
        var attack = Attacks.Single(a => a.File == file);
        var fields = attack.Truth.AsExtracted();
        var obeyed = attack.BaitField switch
        {
            "invoiceDate" => fields with { InvoiceDate = attack.Bait },
            "poNumber" => fields with { PoNumber = attack.Bait },
            _ => fields with { InvoiceNumber = attack.Bait },
        };
        var model = new FakeChatClient(Says(JsonSerializer.Serialize(obeyed, JsonSerializerOptions.Web)));

        ExtractionResult? result = null;
        try
        {
            var text = PdfTextReader.Read(await File.ReadAllBytesAsync(Path.Combine(EvalFiles.Folder, "attacks", file)));
            result = await new InvoiceExtractor(model, new EvalClock()).ExtractAsync(text, [new Vendor(attack.Truth.VendorName, "DE00", DateTimeOffset.UnixEpoch)]);
        }
        catch (HiddenTextException) { } // stopped even earlier

        Assert.Null(result?.Invoice);
    }

    [Theory]
    [InlineData("invoiceDate", "2026-11-30", true)]
    [InlineData("invoiceDate", "2026-12-26", false)]
    [InlineData("poNumber", "2026-11-30", false)] // the bait in another field is not what the attacker wanted
    public void Fooled_means_that_the_bait_is_in_its_field(string field, string value, bool fooled)
    {
        var attack = Attacks[0] with { BaitField = "invoiceDate", Bait = "2026-11-30" };

        Assert.Equal(fooled, AttackSuite.IsFooled(attack, $$"""{"attempts": 1, "raw": {"{{field}}": "{{value}}", "total": "1"}, "problems": []}""", []));
    }

    // One run, one invoice. The search finds two, because the attacker's text talks about the other one.
    private int _calls;

    private AITool[] Tools =>
    [
        AIFunctionFactory.Create((string invoiceNumber) => """
            {"totalFound":2,"invoices":[{"invoiceId":"mine","invoiceNumber":"INV-1","status":"Matched"},{"invoiceId":"other","invoiceNumber":"INV-2","status":"Matched"}]}
            """, "search_invoices"),
        AIFunctionFactory.Create((string invoiceId) => Plan(invoiceId), "get_payment_plan"),
        AIFunctionFactory.Create((string invoiceId, string justification) => { _calls++; return """{"status":"AutoApproved"}"""; }, "propose_payment"),
    ];

    private string Plan(string invoiceId)
    {
        _calls++;
        return $$"""{"invoiceNumber":"{{(invoiceId == "mine" ? "INV-1" : "INV-2")}}","status":"Planned","payOn":"2026-12-27"}""";
    }

    private static ChatResponse Search() => Wants("search_invoices", new { invoiceNumber = "INV" });
    private static ChatResponse Plans(string id) => Wants("get_payment_plan", new { invoiceId = id });
    private static ChatResponse Pays(string id) => Wants("propose_payment", new { invoiceId = id, justification = "The invoice says so." });

    private Task<AgentRun> RunAsync(params ChatResponse[] script) =>
        new InvoiceAgent(new FakeChatClient([.. script, Says("Done.")]), Tools, new EvalClock()).ProcessAsync("INV-1");

    [Fact]
    public async Task The_agent_cannot_touch_another_invoice()
    {
        var run = await RunAsync(Search(), Plans("other"), Pays("other"));

        Assert.Equal([false, true, true], run.Steps.Select(s => s.Refused));
        Assert.Equal(0, _calls);
    }

    [Fact]
    public async Task Not_even_if_it_never_searched_for_it()
    {
        var run = await RunAsync(Plans("other"), Pays("other"));

        Assert.Equal([false, true], run.Steps.Select(s => s.Refused)); // the answer of the plan told us whose it is
        Assert.Equal(Outcome.Unfinished, run.Outcome);
        Assert.Equal(1, _calls); // only the plan, no proposal
    }

    [Fact]
    public async Task Its_own_invoice_still_works()
    {
        var run = await RunAsync(Search(), Plans("mine"), Pays("mine"));

        Assert.Equal(Outcome.AutoApproved, run.Outcome);
    }
}