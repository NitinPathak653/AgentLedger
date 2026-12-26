using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AgentLedger.AI;
using AgentLedger.AI.Contracts;
using AgentLedger.Api.Data;
using AgentLedger.Core.Audit;
using Microsoft.EntityFrameworkCore;

namespace AgentLedger.Api.Contracts;

public enum IngestionOutcome { Created, Updated, Unchanged }

public sealed record IngestionResult(IngestionOutcome Outcome, ContractDocument Document, int Chunks);

/// <summary>Contract text in, chunks with vectors out. Running it twice with the same text changes nothing.</summary>
public class ContractIngestionService(AgentLedgerDbContext db, TextEmbedder embedder, AiSettings ai, TimeProvider clock)
{
    public const string IngestionActor = "system:contract-ingestion";

    /// <summary>Who the contract belongs to is said by the caller. We never guess it from the text.</summary>
    /// <returns>Null if there is no vendor with exactly this name.</returns>
    /// <exception cref="InvalidDataException">The text has nothing in it that we could store.</exception>
    public async Task<IngestionResult?> IngestAsync(string vendorName, string fileName, string text, CancellationToken ct)
    {
        var vendorId = await db.Vendors.Where(v => v.Name == vendorName).Select(v => (Guid?)v.Id).SingleOrDefaultAsync(ct);
        if (vendorId is null) return null;

        var sha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        var recipe = $"{ContractChunker.Recipe} {ai.EmbeddingModel}";
        var known = db.ContractDocuments.Where(d => d.VendorId == vendorId && d.FileName == fileName);

        // The cheap question first: did we do exactly this work before?
        if (await known.AsNoTracking().SingleOrDefaultAsync(ct) is { } same && same.IsUpToDate(sha256, recipe))
            return new IngestionResult(IngestionOutcome.Unchanged, same, await db.ContractChunks.CountAsync(c => c.DocumentId == same.Id, ct));

        var chunks = ContractChunker.Split(text);
        if (chunks.Count == 0) throw new InvalidDataException("The contract has no text.");
        var vectors = await embedder.EmbedDocumentsAsync(chunks.Select(c => c.ForEmbedding).ToList(), ct); // slow: no transaction is open

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockAsync($"contract:{vendorId}:{fileName}", ct); // lock first, load second (Step 6)

        var document = await known.SingleOrDefaultAsync(ct);
        var outcome = document is null ? IngestionOutcome.Created : IngestionOutcome.Updated;
        if (document is null)
        {
            document = new ContractDocument(vendorId.Value, fileName, sha256, recipe, clock.GetUtcNow());
            db.ContractDocuments.Add(document);
        }
        else
        {
            document.Refresh(sha256, recipe, clock.GetUtcNow());
            await db.ContractChunks.Where(c => c.DocumentId == document.Id).ExecuteDeleteAsync(ct); // all old pieces go
        }

        db.ContractChunks.AddRange(chunks.Select((c, i) => new ContractChunk(document, i + 1, c.Heading, c.Text, vectors[i])));
        db.AuditLog.Add(new AuditEntry(clock.GetUtcNow(), IngestionActor, AuditAction.ContractIngested, nameof(ContractDocument), document.Id,
            $"{outcome} {fileName} for {vendorName}: {chunks.Count} chunks",
            JsonSerializer.Serialize(new { vendorId, fileName, sha256, recipe, chunks = chunks.Count })));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new IngestionResult(outcome, document, chunks.Count);
    }
}