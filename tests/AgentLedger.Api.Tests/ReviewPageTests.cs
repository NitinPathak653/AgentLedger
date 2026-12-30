using System.Net;
using System.Net.Http.Json;
using AgentLedger.Web;
using AgentLedger.Web.Components.Pages;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace AgentLedger.Api.Tests;

/// <summary>Step 19: presses the buttons of the page. There is no browser, no API and no database.</summary>
public sealed class ReviewPageTests : BunitContext
{
    private static readonly Guid Id = Guid.NewGuid();
    private readonly FakeApi _api = new();

    public ReviewPageTests()
    {
        AddAuthorization().SetAuthorized("human:tester");
        Services.AddSingleton(TimeProvider.System);
        Services.AddHttpClient<LedgerClient>(http => http.BaseAddress = new Uri("http://api")).ConfigurePrimaryHttpMessageHandler(() => _api);
    }

    private sealed class FakeApi : HttpMessageHandler
    {
        public Review Review { get; set; } = new(Id, "NeedsHuman", 6_000m, "EUR", "agent:ap-agent-1", DateTimeOffset.UtcNow, "Above the threshold",
            new("Test Vendor", true, "DE00123456789012345678", DateTimeOffset.UtcNow.AddDays(-3), 0, null),
            new("INV-1", "PO-1", new DateOnly(2026, 12, 1), 6_000m, 6_000m, null, "Matched"),
            [new("CHAIR", "Chair", 20, 20, 20, 300m, 300m)], [], null, new("THE-AI-SAYS-HURRY", []), []);
        public string? Refusal { get; set; }
        public List<string> Posts { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Method == HttpMethod.Get) return new(HttpStatusCode.OK) { Content = JsonContent.Create(Review) };

            Posts.Add($"{request.RequestUri!.AbsolutePath} {await request.Content!.ReadAsStringAsync(ct)}");
            if (Refusal is not null) return new(HttpStatusCode.Conflict) { Content = JsonContent.Create(new { detail = Refusal }) };
            Review = Review with { Status = "Approved" };
            return new(HttpStatusCode.OK);
        }
    }

    private IRenderedComponent<ReviewPage> Open()
    {
        var page = Render<ReviewPage>(parameters => parameters.Add(p => p.Id, Id));
        page.WaitForElement("#reason");
        return page;
    }

    [Fact]
    public void The_text_of_the_AI_comes_after_the_facts_and_in_its_own_box()
    {
        var page = Open();

        Assert.Contains("THE-AI-SAYS-HURRY", page.Find(".claims").TextContent);
        Assert.Contains("Written by the AI", page.Find(".claims").TextContent);
        Assert.Equal(1, page.Markup.Split("THE-AI-SAYS-HURRY").Length - 1); // nowhere else
        Assert.True(page.Markup.IndexOf("DE00123456789012345678") < page.Markup.IndexOf("THE-AI-SAYS-HURRY"));
        Assert.Contains("CHANGED 3 DAYS AGO", page.Markup);
    }

    [Fact]
    public void Approving_needs_a_reason_and_sends_it()
    {
        var page = Open();
        Assert.True(page.Find("button.yes").HasAttribute("disabled"));

        page.Find("#reason").Input("Phoned the vendor");
        page.Find("button.yes").Click();

        page.WaitForAssertion(() => Assert.Contains("Approved", page.Markup));
        Assert.Equal($$"""/approvals/{{Id}}/approve {"reason":"Phoned the vendor"}""", Assert.Single(_api.Posts));
        Assert.Empty(page.FindAll("button")); // decided: nothing left to press
    }

    [Fact]
    public void What_is_forbidden_can_only_be_rejected()
    {
        _api.Review = _api.Review with { WhyNotApprove = "The rules do not allow this payment any more" };
        var page = Open();

        page.Find("#reason").Input("I want it anyway");

        Assert.True(page.Find("button.yes").HasAttribute("disabled"));
        Assert.False(page.Find("button.no").HasAttribute("disabled"));
    }

    [Fact]
    public void If_the_API_says_no_the_person_reads_why()
    {
        _api.Refusal = "A proposal that is Approved cannot become Approved.";
        var page = Open();

        page.Find("#reason").Input("Compared with the order");
        page.Find("button.yes").Click();

        page.WaitForAssertion(() => Assert.Equal(_api.Refusal, page.Find("[role=alert]").TextContent));
    }
}