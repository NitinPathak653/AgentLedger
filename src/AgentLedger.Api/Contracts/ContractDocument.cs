using Pgvector;

namespace AgentLedger.Api.Contracts;

/// <summary>One contract file that we have ingested. If the file changes, the same row gets new chunks.</summary>
public class ContractDocument
{
    public Guid Id { get; private set; }
    public Guid VendorId { get; private set; }
    public string FileName { get; private set; } = null!;
    public string Sha256 { get; private set; } = null!;  // the fingerprint of the text
    public string Recipe { get; private set; } = null!;  // how we cut it, and which model made the vectors
    public DateTimeOffset IngestedAt { get; private set; }

    private ContractDocument() { } // for EF Core

    public ContractDocument(Guid vendorId, string fileName, string sha256, string recipe, DateTimeOffset ingestedAt)
    {
        Id = Guid.CreateVersion7();
        VendorId = vendorId;
        FileName = fileName;
        Refresh(sha256, recipe, ingestedAt);
    }

    public bool IsUpToDate(string sha256, string recipe) => Sha256 == sha256 && Recipe == recipe;

    public void Refresh(string sha256, string recipe, DateTimeOffset ingestedAt) =>
        (Sha256, Recipe, IngestedAt) = (sha256, recipe, ingestedAt);
}

/// <summary>One piece of a contract with its vector. Never changed, only replaced together with the whole document.</summary>
public class ContractChunk
{
    public Guid Id { get; private set; }
    public Guid DocumentId { get; private set; }
    public Guid VendorId { get; private set; }   // repeated from the document, so that every search can filter by it
    public int Number { get; private set; }      // 1, 2, 3, ... in the order of the document
    public string Heading { get; private set; } = null!;
    public string Text { get; private set; } = null!;
    public Vector Embedding { get; private set; } = null!;

    private ContractChunk() { } // for EF Core

    public ContractChunk(ContractDocument document, int number, string heading, string text, float[] embedding)
    {
        Id = Guid.CreateVersion7();
        DocumentId = document.Id;
        VendorId = document.VendorId;
        Number = number;
        Heading = heading;
        Text = text;
        Embedding = new Vector(embedding);
    }
}