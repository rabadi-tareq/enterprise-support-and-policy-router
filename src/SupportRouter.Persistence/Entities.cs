using SupportRouter.Contracts;

namespace SupportRouter.Persistence;

public sealed class AgentSessionEntity
{
    public string SessionId { get; set; } = default!; // PK
    public string UserId { get; set; } = default!;
    public Department ActiveDepartment { get; set; } = Department.Coordinator;
    public string SerializedThreadJson { get; set; } = default!;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = default!; // Optimistic concurrency

    public List<HandoffAuditEntity> Handoffs { get; set; } = [];
}

public sealed class HandoffAuditEntity
{
    public long Id { get; set; } // PK
    public string SessionId { get; set; } = default!; // FK -> AgentSessionEntity
    public Department FromDepartment { get; set; }
    public Department ToDepartment { get; set; }
    public string Reason { get; set; } = default!;
    public DateTimeOffset OccurredAtUtc { get; set; }
}

/// <summary>Durable cache of a chunk's embedding so restarts and re-ingestion avoid calling the embedding model.</summary>
public sealed class KnowledgeChunkEntity
{
    public string EmbeddingModelId { get; set; } = default!; // PK part 1
    public string ChunkId { get; set; } = default!; // PK part 2
    public Department Scope { get; set; }
    public string DocumentId { get; set; } = default!;
    public string DocumentTitle { get; set; } = default!;
    public string Section { get; set; } = default!;
    public string Content { get; set; } = default!;
    public string ContentHash { get; set; } = default!;
    public byte[] Embedding { get; set; } = default!;
}
