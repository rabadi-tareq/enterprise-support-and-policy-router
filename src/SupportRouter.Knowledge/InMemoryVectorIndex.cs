using SupportRouter.Contracts;

namespace SupportRouter.Knowledge;

/// <summary>Process-wide in-memory vector index. Every search is filtered by department scope in code.</summary>
public sealed class InMemoryVectorIndex
{
    private volatile EmbeddedChunk[] _chunks = [];

    public int Count => _chunks.Length;

    public void Replace(IEnumerable<EmbeddedChunk> chunks) => _chunks = [.. chunks];

    public IReadOnlyList<(KnowledgeChunk Chunk, float Score)> Search(Department scope, ReadOnlySpan<float> queryVector, int topK)
    {
        var snapshot = _chunks;
        var scored = new List<(KnowledgeChunk Chunk, float Score)>();

        foreach (var embedded in snapshot)
        {
            if (embedded.Chunk.Scope != scope || embedded.Vector.Length != queryVector.Length)
            {
                continue;
            }

            scored.Add((embedded.Chunk, VectorMath.CosineSimilarity(queryVector, embedded.Vector)));
        }

        return scored
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Chunk.ChunkId, StringComparer.Ordinal)
            .Take(topK)
            .ToList();
    }
}

public static class VectorMath
{
    public static float CosineSimilarity(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        if (a.Length != b.Length || a.Length == 0)
        {
            return 0f;
        }

        double dot = 0, normA = 0, normB = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }

        return normA == 0 || normB == 0 ? 0f : (float)(dot / (Math.Sqrt(normA) * Math.Sqrt(normB)));
    }
}
