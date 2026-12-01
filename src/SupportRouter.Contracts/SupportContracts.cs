namespace SupportRouter.Contracts;

public sealed record Citation(
    string DocumentId,
    string DocumentTitle,
    string Section,
    float RelevanceScore);

public sealed record SupportTurnRequest(
    string UserId,
    string Message);

public sealed record SupportTurnResponse(
    string SessionId,
    Department ActiveDepartment,
    string Reply,
    IReadOnlyList<Citation> Citations,
    bool HandoffOccurred);

public sealed record KnowledgeChunk(
    string ChunkId,
    Department Scope,
    string DocumentId,
    string DocumentTitle,
    string Section,
    string Content);

public sealed record CreateSessionRequest(string UserId);

public sealed record CreateSessionResponse(string SessionId);

public sealed record ConversationTurn(
    string Role,
    string? Author,
    string Text);

public sealed record HandoffRecord(
    Department From,
    Department To,
    string Reason,
    DateTimeOffset OccurredAtUtc);

public sealed record SessionHistoryResponse(
    string SessionId,
    Department ActiveDepartment,
    IReadOnlyList<ConversationTurn> Turns,
    IReadOnlyList<HandoffRecord> Handoffs);

public sealed record SessionInfo(
    string SessionId,
    string UserId,
    Department ActiveDepartment,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record IngestionResponse(
    int Documents,
    int Chunks,
    int EmbeddingsGenerated,
    int EmbeddingsReused);
