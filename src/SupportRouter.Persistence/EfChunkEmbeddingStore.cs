using System.Runtime.InteropServices;
using Microsoft.EntityFrameworkCore;
using SupportRouter.Knowledge;

namespace SupportRouter.Persistence;

public sealed class EfChunkEmbeddingStore(SupportDbContext db) : IChunkEmbeddingStore
{
    public async Task<IReadOnlyList<EmbeddedChunk>> LoadAsync(string embeddingModelId, CancellationToken ct)
    {
        var rows = await db.KnowledgeChunks.AsNoTracking()
            .Where(x => x.EmbeddingModelId == embeddingModelId)
            .ToListAsync(ct);

        return rows.Select(x => new EmbeddedChunk(
            new Contracts.KnowledgeChunk(x.ChunkId, x.Scope, x.DocumentId, x.DocumentTitle, x.Section, x.Content),
            x.ContentHash,
            MemoryMarshal.Cast<byte, float>(x.Embedding).ToArray())).ToList();
    }

    public async Task ReplaceAsync(string embeddingModelId, IReadOnlyList<EmbeddedChunk> chunks, CancellationToken ct)
    {
        var existing = await db.KnowledgeChunks
            .Where(x => x.EmbeddingModelId == embeddingModelId)
            .ToDictionaryAsync(x => x.ChunkId, StringComparer.Ordinal, ct);

        var incoming = chunks.ToDictionary(c => c.Chunk.ChunkId, StringComparer.Ordinal);

        db.KnowledgeChunks.RemoveRange(existing.Values.Where(x => !incoming.ContainsKey(x.ChunkId)));

        foreach (var (chunkId, embedded) in incoming)
        {
            if (!existing.TryGetValue(chunkId, out var entity))
            {
                entity = new KnowledgeChunkEntity { EmbeddingModelId = embeddingModelId, ChunkId = chunkId };
                db.KnowledgeChunks.Add(entity);
            }

            entity.Scope = embedded.Chunk.Scope;
            entity.DocumentId = embedded.Chunk.DocumentId;
            entity.DocumentTitle = embedded.Chunk.DocumentTitle;
            entity.Section = embedded.Chunk.Section;
            entity.Content = embedded.Chunk.Content;
            entity.ContentHash = embedded.ContentHash;
            entity.Embedding = MemoryMarshal.AsBytes<float>(embedded.Vector).ToArray();
        }

        await db.SaveChangesAsync(ct);
    }
}
