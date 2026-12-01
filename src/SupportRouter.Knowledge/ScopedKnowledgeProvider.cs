using Microsoft.Extensions.AI;
using SupportRouter.Contracts;

namespace SupportRouter.Knowledge;

/// <summary>
/// Retrieval bound to exactly one department. The scope is fixed at construction and applied inside the
/// index search, so a prompt can never widen it.
/// </summary>
public sealed class ScopedKnowledgeProvider : IScopedKnowledgeProvider
{
    private const int MaxTopK = 10;

    private readonly InMemoryVectorIndex _index;
    private readonly IEmbeddingGenerator<string, Embedding<float>> _embeddings;

    public ScopedKnowledgeProvider(
        Department allowedScope,
        InMemoryVectorIndex index,
        IEmbeddingGenerator<string, Embedding<float>> embeddings)
    {
        if (allowedScope == Department.Coordinator)
        {
            throw new ArgumentOutOfRangeException(nameof(allowedScope), "The Coordinator has no knowledge scope.");
        }

        AllowedScope = allowedScope;
        _index = index;
        _embeddings = embeddings;
    }

    public Department AllowedScope { get; }

    public async Task<IReadOnlyList<(KnowledgeChunk Chunk, float Score)>> SearchAsync(
        string query, int topK = 3, CancellationToken ct = default)
    {
        using var activity = SupportTelemetry.ActivitySource.StartActivity("knowledge.search");
        activity?.SetTag("support.department", AllowedScope.ToString());

        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        topK = Math.Clamp(topK, 1, MaxTopK);

        var generated = await _embeddings.GenerateAsync([query], cancellationToken: ct);
        var results = _index.Search(AllowedScope, generated[0].Vector.Span, topK);

        activity?.SetTag("support.results", results.Count);
        return results;
    }
}
