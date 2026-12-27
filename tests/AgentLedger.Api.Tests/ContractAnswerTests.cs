using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AgentLedger.AI.Contracts;
using AgentLedger.AI.Tests;
using AgentLedger.Core.Audit;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Tests;

// Each test uses its own vendor, so the tests cannot disturb each other. Acme belongs to ContractIngestionTests.
[Collection("api")]
public class ContractAnswerTests(ApiFactory api)
{
    private async Task IngestAsync(string vendorName, string text)
    {
        var response = await api.CreateClient().PostAsync("/contracts", new MultipartFormDataContent
        {
            { new StringContent(vendorName), "vendorName" },
            { new ByteArrayContent(Encoding.UTF8.GetBytes(text)), "file", "contract.md" },
        });
        response.EnsureSuccessStatusCode();
    }

    private Task<HttpResponseMessage> AskAsync(string vendorName, string question) =>
        api.CreateClient().PostAsJsonAsync("/contracts/ask", new { vendorName, question });

    private void ModelSays(object answer) =>
        api.Model = new FakeChatClient(FakeChatClient.Says(JsonSerializer.Serialize(answer, JsonSerializerOptions.Web)));

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task An_answer_comes_with_its_quote_and_source()
    {
        const string sentence = "Invoices are payable within 14 days of receipt.";
        await IngestAsync("Delta Facilities Services", $"# Agreement\n## 1. Payment\n{sentence}\n## 2. Delivery\nCleaning takes place at night.");
        ModelSays(new RawContractAnswer(sentence, "payment", "payment", true, "Within 14 days."));

        var body = await ReadAsync(await AskAsync("Delta Facilities Services", "When are invoices payable?"));

        Assert.Equal("Answered", body.GetProperty("outcome").GetString());
        Assert.Equal(sentence, body.GetProperty("quote").GetString());
        Assert.Equal("1. Payment", body.GetProperty("source").GetProperty("heading").GetString());
        Assert.Equal("contract.md", body.GetProperty("source").GetProperty("fileName").GetString());
        Assert.Equal("1. Payment", body.GetProperty("searched")[0].GetProperty("heading").GetString()); // the closest one is first
    }

    [Fact]
    public async Task The_model_never_sees_the_contract_of_another_vendor()
    {
        await IngestAsync("Fastlane Couriers", "# Agreement\n## 1. Payment\nParcels are payable within 7 days.");
        await IngestAsync("Harbor Print Works", "# Agreement\n## 1. Payment\nBrochures are payable within 99 days.");
        ModelSays(new RawContractAnswer("", "", "", false, null));

        var body = await ReadAsync(await AskAsync("Fastlane Couriers", "Brochures are payable within how many days?")); // the words of Harbor

        Assert.Equal("NotFound", body.GetProperty("outcome").GetString());
        Assert.Contains("Parcels", api.Model.Messages[1].Text);
        Assert.DoesNotContain("99 days", api.Model.Messages[1].Text);
    }

    [Fact]
    public async Task Without_a_contract_the_model_is_not_asked()
    {
        api.Model = new FakeChatClient(FakeChatClient.Says("{}"));

        Assert.Equal(HttpStatusCode.NotFound, (await AskAsync("Old Mill Packaging", "When do we pay?")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await AskAsync("Nobody Ltd", "When do we pay?")).StatusCode);
        Assert.Equal(0, api.Model.Calls);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Why?")] // too short to search for
    public async Task A_question_must_be_a_question(string question) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await AskAsync("Delta Facilities Services", question)).StatusCode);

    [Fact]
    public async Task A_plan_is_calculated_from_verified_terms()
    {
        const string sentence = "Payment is due 21 days after the date of the invoice.";
        await IngestAsync("Evergreen Catering", $"# Agreement\n## 1. Payment\n{sentence}");
        var invoiceId = await api.StoreReceivedInvoiceAsync("PO-1013", "PLAN-1");
        ModelSays(new RawPaymentTerms(sentence, 21, null, null, null));

        var body = await ReadAsync(await api.CreateClient().PostAsync($"/invoices/{invoiceId}/payment-plan", content: null));

        var invoiceDate = await api.WithDbAsync(db => db.Invoices.Where(i => i.Id == invoiceId).Select(i => i.InvoiceDate).SingleAsync());
        Assert.Equal("Planned", body.GetProperty("status").GetString());
        Assert.Equal(invoiceDate.AddDays(21).ToString("yyyy-MM-dd"), body.GetProperty("dueDate").GetString());
        Assert.Equal(sentence, body.GetProperty("paymentQuote").GetString());
        Assert.Equal(1, await api.WithDbAsync(db => db.AuditLog.CountAsync(a => a.EntityId == invoiceId && a.Action == AuditAction.PaymentPlanned)));
    }

    [Fact]
    public async Task Terms_that_the_model_invented_give_no_plan()
    {
        await IngestAsync("Granite Furniture Co", "# Agreement\n## 1. Payment\nThe rest is payable within 60 days of the invoice date.");
        var invoiceId = await api.StoreReceivedInvoiceAsync("PO-1020", "PLAN-2");
        ModelSays(new RawPaymentTerms("The rest is payable within 60 days of the invoice date.", 90, null, null, null));

        var body = await ReadAsync(await api.CreateClient().PostAsync($"/invoices/{invoiceId}/payment-plan", content: null));

        Assert.Equal("NeedsHuman", body.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("payOn").ValueKind);
        Assert.Contains("90 days", body.GetProperty("problems")[0].GetString());
    }

    [Fact]
    public async Task Without_a_model_there_is_no_answer_and_no_audit_entry()
    {
        var invoiceId = await api.StoreReceivedInvoiceAsync("PO-1005", "PLAN-3");
        api.Embeddings = new FakeEmbeddingGenerator { Error = new HttpRequestException("connection refused") };

        var response = await api.CreateClient().PostAsync($"/invoices/{invoiceId}/payment-plan", content: null);
        api.Embeddings = new FakeEmbeddingGenerator();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(0, await api.WithDbAsync(db => db.AuditLog.CountAsync(a => a.EntityId == invoiceId)));
    }

    [Fact]
    public async Task An_unknown_invoice_has_no_plan() =>
        Assert.Equal(HttpStatusCode.NotFound, (await api.CreateClient().PostAsync($"/invoices/{Guid.NewGuid()}/payment-plan", content: null)).StatusCode);
}