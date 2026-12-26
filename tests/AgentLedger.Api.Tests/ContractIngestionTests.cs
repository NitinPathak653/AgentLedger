using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AgentLedger.AI.Contracts;
using AgentLedger.AI.Tests;
using AgentLedger.Core.Audit;
using Microsoft.EntityFrameworkCore;
using Pgvector;
using Pgvector.EntityFrameworkCore;

namespace AgentLedger.Api.Tests;

// Each test uses its own file name, so the tests cannot disturb each other.
[Collection("api")]
public class ContractIngestionTests(ApiFactory api)
{
    private const string Acme = "Acme Office Supplies";
    private const string Contract = "# Agreement\n## 1. Payment\nInvoices are due within 30 days.\n## 2. Delivery\nTrucks arrive on Monday.";

    private Task<HttpResponseMessage> SendAsync(string fileName, byte[] file, string vendorName = Acme) =>
        api.CreateClient().PostAsync("/contracts", new MultipartFormDataContent
        {
            { new StringContent(vendorName), "vendorName" },
            { new ByteArrayContent(file), "file", fileName },
        });

    private async Task<JsonElement> IngestAsync(string fileName, string text, string vendorName = Acme)
    {
        var response = await SendAsync(fileName, Encoding.UTF8.GetBytes(text), vendorName);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static string? OutcomeOf(JsonElement body) => body.GetProperty("outcome").GetString();
    private static Guid IdOf(JsonElement body) => body.GetProperty("id").GetGuid();

    [Fact]
    public async Task A_new_contract_is_stored_with_its_chunks_and_an_audit_entry()
    {
        var response = await SendAsync("new.md", Encoding.UTF8.GetBytes(Contract));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var id = IdOf(await response.Content.ReadFromJsonAsync<JsonElement>());

        var chunks = await api.CreateClient().GetFromJsonAsync<JsonElement>(response.Headers.Location);

        Assert.Equal(["1. Payment", "2. Delivery"], chunks.EnumerateArray().Select(c => c.GetProperty("heading").GetString()));
        Assert.Equal(1, await api.WithDbAsync(db => db.AuditLog.CountAsync(a => a.EntityId == id && a.Action == AuditAction.ContractIngested)));
    }

    [Fact]
    public async Task The_same_file_again_costs_nothing()
    {
        var first = await IngestAsync("same.md", Contract);
        api.Embeddings = new FakeEmbeddingGenerator();

        var second = await IngestAsync("same.md", Contract);

        Assert.Equal("Unchanged", OutcomeOf(second));
        Assert.Equal(IdOf(first), IdOf(second));
        Assert.Empty(api.Embeddings.Texts); // the model was not asked
    }

    [Fact]
    public async Task A_changed_contract_replaces_all_old_chunks()
    {
        var first = await IngestAsync("changed.md", Contract);

        var second = await IngestAsync("changed.md", "# Agreement\n## 1. Payment\nInvoices are due within 60 days.");

        Assert.Equal("Updated", OutcomeOf(second));
        Assert.Equal(IdOf(first), IdOf(second));
        var texts = await api.WithDbAsync(db => db.ContractChunks.Where(c => c.DocumentId == IdOf(first)).Select(c => c.Text).ToListAsync());
        Assert.Equal(["Invoices are due within 60 days."], texts); // nobody can find "30 days" any more
    }

    [Fact]
    public async Task Postgres_finds_the_closest_chunk()
    {
        var id = IdOf(await IngestAsync("nearest.md", Contract));
        var question = new Vector(await new TextEmbedder(new FakeEmbeddingGenerator()).EmbedQuestionAsync("invoices due within how many days"));

        var closest = await api.WithDbAsync(db => db.ContractChunks.Where(c => c.DocumentId == id)
            .OrderBy(c => c.Embedding.CosineDistance(question)).Select(c => c.Heading).FirstAsync());

        Assert.Equal("1. Payment", closest);
    }

    [Fact]
    public async Task Without_a_model_the_old_contract_stays()
    {
        var id = IdOf(await IngestAsync("offline.md", Contract));
        api.Embeddings = new FakeEmbeddingGenerator { Error = new HttpRequestException("connection refused") };

        var response = await SendAsync("offline.md", "## New\nOther text."u8.ToArray());
        api.Embeddings = new FakeEmbeddingGenerator();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(2, await api.WithDbAsync(db => db.ContractChunks.CountAsync(c => c.DocumentId == id)));
    }

    [Fact]
    public async Task Five_uploads_of_one_file_at_the_same_time_give_one_document()
    {
        await Task.WhenAll(Enumerable.Range(1, 5).Select(i => IngestAsync("race.md", $"{Contract} Version {i}.")));

        var documents = await api.WithDbAsync(db => db.ContractDocuments.Where(d => d.FileName == "race.md").Select(d => d.Id).ToListAsync());
        Assert.Equal(2, await api.WithDbAsync(db => db.ContractChunks.CountAsync(c => c.DocumentId == Assert.Single(documents))));
    }

    [Fact]
    public async Task An_unknown_vendor_is_not_found() =>
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync("x.md", Encoding.UTF8.GetBytes(Contract), "Acme Office Supply Ltd")).StatusCode);

    [Theory]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46, 0xFF, 0xFE })] // not UTF-8, like most PDFs
    [InlineData(new byte[] { 0x41, 0x00, 0x42 })]                   // contains a zero byte
    [InlineData(new byte[] { 0x20, 0x0A })]                         // only white space
    public async Task A_file_without_readable_text_is_refused(byte[] file) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync("bad.md", file)).StatusCode);
}