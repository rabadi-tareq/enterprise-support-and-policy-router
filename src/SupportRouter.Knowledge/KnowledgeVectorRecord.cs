using Microsoft.Extensions.VectorData;
using SupportRouter.Contracts;

namespace SupportRouter.Knowledge;

/// <summary>
/// Vector-store-shaped record for a knowledge chunk. The in-memory index stores <see cref="EmbeddedChunk"/>,
/// but this annotated shape lets the same data move to any Microsoft.Extensions.VectorData store unchanged.
/// </summary>
public sealed class KnowledgeVectorRecord
{
    [VectorStoreKey]
    public string ChunkId { get; set; } = default!;

    [VectorStoreData(IsIndexed = true)]
    public Department Scope { get; set; }

    [VectorStoreData]
    public string DocumentId { get; set; } = default!;

    [VectorStoreData]
    public string DocumentTitle { get; set; } = default!;

    [VectorStoreData]
    public string Section { get; set; } = default!;

    [VectorStoreData]
    public string Content { get; set; } = default!;

    [VectorStoreVector(768, DistanceFunction = DistanceFunction.CosineSimilarity)]
    public ReadOnlyMemory<float> Embedding { get; set; }
}
