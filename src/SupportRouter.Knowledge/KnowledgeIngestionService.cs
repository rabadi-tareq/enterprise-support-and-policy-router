using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using SupportRouter.Contracts;

namespace SupportRouter.Knowledge;

public sealed class KnowledgeIngestionService(
    IKnowledgeDocumentSource source,
    IDocumentChunker chunker,
    IEmbeddingGenerator<string, Embedding<float>> embeddings,
    IChunkEmbeddingStore store,
    InMemoryVectorIndex index,
    IOptions<KnowledgeOptions> options)
{
    /// <summary>Chunks every document, embeds only new or changed chunks, persists the cache and swaps the live index.</summary>
    public async Task<IngestionResult> IngestAsync(CancellationToken ct)
    {
        using var activity = SupportTelemetry.ActivitySource.StartActivity("knowledge.ingest");

        var modelId = options.Value.EmbeddingModelId;
        var documents = source.GetDocuments();
        var chunks = documents.SelectMany(chunker.Chunk).ToList();

        var cached = (await store.LoadAsync(modelId, ct)).ToDictionary(e => e.Chunk.ChunkId, StringComparer.Ordinal);

        var result = new List<EmbeddedChunk>(chunks.Count);
        var toEmbed = new List<(KnowledgeChunk Chunk, string Hash)>();

        foreach (var chunk in chunks)
        {
            var hash = Hash(EmbeddingText(chunk));
            if (cached.TryGetValue(chunk.ChunkId, out var hit) && hit.ContentHash == hash)
            {
                result.Add(hit with { Chunk = chunk });
            }
            else
            {
                toEmbed.Add((chunk, hash));
            }
        }

        if (toEmbed.Count > 0)
        {
            var generated = await embeddings.GenerateAsync(toEmbed.Select(x => EmbeddingText(x.Chunk)).ToList(), cancellationToken: ct);
            for (var i = 0; i < toEmbed.Count; i++)
            {
                result.Add(new EmbeddedChunk(toEmbed[i].Chunk, toEmbed[i].Hash, generated[i].Vector.ToArray()));
            }
        }

        await store.ReplaceAsync(modelId, result, ct);
        index.Replace(result);

        activity?.SetTag("support.chunks", result.Count);
        return new IngestionResult(documents.Count, result.Count, toEmbed.Count, result.Count - toEmbed.Count);
    }

    /// <summary>Warms the in-memory index from the durable cache without calling the embedding model.</summary>
    public async Task<int> LoadFromCacheAsync(CancellationToken ct)
    {
        var cached = await store.LoadAsync(options.Value.EmbeddingModelId, ct);
        index.Replace(cached);
        return cached.Count;
    }

    private static string EmbeddingText(KnowledgeChunk chunk) =>
        $"{chunk.DocumentTitle} - {chunk.Section}\n{chunk.Content}";

    private static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
