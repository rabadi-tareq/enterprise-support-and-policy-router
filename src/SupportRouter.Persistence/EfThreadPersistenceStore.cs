using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using SupportRouter.Contracts;

namespace SupportRouter.Persistence;

public sealed class SessionConflictException(string sessionId, Exception inner)
    : Exception($"Session '{sessionId}' was modified by another request.", inner)
{
    public string SessionId { get; } = sessionId;
}

public sealed class EfThreadPersistenceStore(SupportDbContext db, TimeProvider time)
    : IThreadPersistenceStore, ISessionRepository
{
    private const string EmptyConversation = "[]";

    public async Task<SessionInfo> CreateSessionAsync(string userId, CancellationToken ct)
    {
        using var activity = SupportTelemetry.ActivitySource.StartActivity("persistence.create_session");

        var now = time.GetUtcNow();
        var entity = new AgentSessionEntity
        {
            SessionId = Guid.NewGuid().ToString("N"),
            UserId = userId,
            ActiveDepartment = Department.Coordinator,
            SerializedThreadJson = EmptyConversation,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            RowVersion = []
        };

        db.Sessions.Add(entity);
        await db.SaveChangesAsync(ct);
        return ToInfo(entity);
    }

    public async Task<SessionInfo?> GetSessionAsync(string sessionId, CancellationToken ct)
    {
        var entity = await db.Sessions.AsNoTracking().SingleOrDefaultAsync(x => x.SessionId == sessionId, ct);
        return entity is null ? null : ToInfo(entity);
    }

    public Task<string?> LoadSerializedThreadAsync(string sessionId, CancellationToken ct) =>
        db.Sessions.AsNoTracking()
            .Where(x => x.SessionId == sessionId)
            .Select(x => (string?)x.SerializedThreadJson)
            .SingleOrDefaultAsync(ct);

    public async Task SaveSerializedThreadAsync(
        string sessionId, string userId, Department activeDept, string serializedState, CancellationToken ct)
    {
        using var activity = SupportTelemetry.ActivitySource.StartActivity("persistence.save_thread");
        activity?.SetTag("support.session_id", sessionId);

        var now = time.GetUtcNow();
        var entity = await db.Sessions.SingleOrDefaultAsync(x => x.SessionId == sessionId, ct);

        if (entity is null)
        {
            entity = new AgentSessionEntity
            {
                SessionId = sessionId,
                UserId = userId,
                CreatedAtUtc = now,
                RowVersion = []
            };
            db.Sessions.Add(entity);
        }
        else if (!string.Equals(entity.UserId, userId, StringComparison.Ordinal))
        {
            throw new SessionNotFoundException(sessionId);
        }

        entity.ActiveDepartment = activeDept;
        entity.SerializedThreadJson = serializedState;
        entity.UpdatedAtUtc = now;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new SessionConflictException(sessionId, ex);
        }
    }

    public async Task RecordHandoffAsync(string sessionId, Department from, Department to, string reason, CancellationToken ct)
    {
        using var activity = SupportTelemetry.ActivitySource.StartActivity("persistence.record_handoff");
        activity?.SetTag("support.from", from.ToString());
        activity?.SetTag("support.to", to.ToString());

        db.HandoffAudits.Add(new HandoffAuditEntity
        {
            SessionId = sessionId,
            FromDepartment = from,
            ToDepartment = to,
            Reason = reason.Length > 1000 ? reason[..1000] : reason,
            OccurredAtUtc = time.GetUtcNow()
        });

        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<HandoffRecord>> GetHandoffsAsync(string sessionId, CancellationToken ct)
    {
        var rows = await db.HandoffAudits.AsNoTracking()
            .Where(x => x.SessionId == sessionId)
            .OrderBy(x => x.Id)
            .ToListAsync(ct);

        return rows.Select(x => new HandoffRecord(x.FromDepartment, x.ToDepartment, x.Reason, x.OccurredAtUtc)).ToList();
    }

    private static SessionInfo ToInfo(AgentSessionEntity e) =>
        new(e.SessionId, e.UserId, e.ActiveDepartment, e.CreatedAtUtc, e.UpdatedAtUtc);
}
