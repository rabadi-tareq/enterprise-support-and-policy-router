namespace SupportRouter.Contracts;

public interface IScopedKnowledgeProvider
{
    Department AllowedScope { get; }

    Task<IReadOnlyList<(KnowledgeChunk Chunk, float Score)>> SearchAsync(
        string query, int topK = 3, CancellationToken ct = default);
}

public interface IThreadPersistenceStore
{
    Task<string?> LoadSerializedThreadAsync(string sessionId, CancellationToken ct);

    Task SaveSerializedThreadAsync(string sessionId, string userId, Department activeDept, string serializedState, CancellationToken ct);

    Task RecordHandoffAsync(string sessionId, Department from, Department to, string reason, CancellationToken ct);
}

/// <summary>Session lifecycle and audit queries that complement <see cref="IThreadPersistenceStore"/>.</summary>
public interface ISessionRepository
{
    Task<SessionInfo> CreateSessionAsync(string userId, CancellationToken ct);

    Task<SessionInfo?> GetSessionAsync(string sessionId, CancellationToken ct);

    Task<IReadOnlyList<HandoffRecord>> GetHandoffsAsync(string sessionId, CancellationToken ct);
}

public interface ISupportConversationService
{
    Task<SupportTurnResponse> RunTurnAsync(string sessionId, SupportTurnRequest request, CancellationToken ct);

    Task<SessionHistoryResponse> GetHistoryAsync(string sessionId, string userId, CancellationToken ct);
}

/// <summary>Thrown when a session does not exist or belongs to a different user.</summary>
public sealed class SessionNotFoundException(string sessionId)
    : Exception($"Session '{sessionId}' was not found.")
{
    public string SessionId { get; } = sessionId;
}
