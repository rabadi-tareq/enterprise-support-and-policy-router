using SupportRouter.Contracts;

namespace SupportRouter.Knowledge;

public sealed record KnowledgeDocument(Department Scope, string DocumentId, string Markdown);

public sealed record EmbeddedChunk(KnowledgeChunk Chunk, string ContentHash, float[] Vector);

public sealed record IngestionResult(int Documents, int Chunks, int EmbeddingsGenerated, int EmbeddingsReused);

public sealed class KnowledgeOptions
{
    /// <summary>Identifies the embedding model; cached vectors are only reused when this matches.</summary>
    public string EmbeddingModelId { get; set; } = "default";

    public int MaxChunkCharacters { get; set; } = 1200;
}

public interface IKnowledgeDocumentSource
{
    IReadOnlyList<KnowledgeDocument> GetDocuments();
}

public interface IDocumentChunker
{
    IReadOnlyList<KnowledgeChunk> Chunk(KnowledgeDocument document);
}

/// <summary>Durable cache for chunk embeddings so re-indexing does not re-embed unchanged content.</summary>
public interface IChunkEmbeddingStore
{
    Task<IReadOnlyList<EmbeddedChunk>> LoadAsync(string embeddingModelId, CancellationToken ct);

    Task ReplaceAsync(string embeddingModelId, IReadOnlyList<EmbeddedChunk> chunks, CancellationToken ct);
}
