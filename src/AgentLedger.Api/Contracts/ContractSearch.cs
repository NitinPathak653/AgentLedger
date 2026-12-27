using AgentLedger.AI.Contracts;
using AgentLedger.Api.Data;
using Microsoft.EntityFrameworkCore;
using Pgvector;
using Pgvector.EntityFrameworkCore;

namespace AgentLedger.Api.Contracts;

/// <summary>One search result: the clause, where it is from, and how far away it is from the question.</summary>
public sealed record ContractHit(Guid DocumentId, string FileName, string Sha256, int Number, string Heading, string Text, double Distance)
{
    public ContractSource ToSource() => new(FileName, Number, Heading, Text);
}

/// <summary>Finds the clauses of ONE vendor that are closest to a question.</summary>
public class ContractSearch(AgentLedgerDbContext db, TextEmbedder embedder)
{
    public const int MaxHits = 5;

    /// <summary>The closest clause comes first. Empty only if the vendor has no contract at all.</summary>
    public async Task<IReadOnlyList<ContractHit>> FindAsync(Guid vendorId, string question, CancellationToken ct, int maxHits = MaxHits)
    {
        var vector = new Vector(await embedder.EmbedQuestionAsync(question, ct));

        return await (
            from chunk in db.ContractChunks
            join document in db.ContractDocuments on chunk.DocumentId equals document.Id
            where chunk.VendorId == vendorId // always: the clauses of other vendors look just as good
            let distance = chunk.Embedding.CosineDistance(vector)
            orderby distance, chunk.Id
            select new ContractHit(document.Id, document.FileName, document.Sha256, chunk.Number, chunk.Heading, chunk.Text, distance))
            .Take(maxHits)
            .ToListAsync(ct);
    }
}