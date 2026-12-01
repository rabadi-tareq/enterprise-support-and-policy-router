using System.Collections.Concurrent;
using SupportRouter.Contracts;

namespace SupportRouter.Agents;

public sealed record GroundedPassage(KnowledgeChunk Chunk, float Score);

/// <summary>
/// Per-request state shared by the agents of one conversation turn: the retrievals each department performed,
/// the citations they produced, and whether the safe "no verified documentation" fallback was issued.
/// </summary>
public sealed class SupportTurnContext
{
    private readonly ConcurrentDictionary<(Department, string), IReadOnlyList<GroundedPassage>> _retrievals = new();
    private readonly ConcurrentDictionary<Department, IReadOnlyList<Citation>> _citations = new();
    private readonly ConcurrentDictionary<Department, bool> _fallbacks = new();

    public void Reset()
    {
        _retrievals.Clear();
        _citations.Clear();
        _fallbacks.Clear();
    }

    internal bool TryGetRetrieval(Department department, string query, out IReadOnlyList<GroundedPassage> passages) =>
        _retrievals.TryGetValue((department, query), out passages!);

    internal void RecordRetrieval(Department department, string query, IReadOnlyList<GroundedPassage> passages)
    {
        _retrievals[(department, query)] = passages;

        _citations[department] = passages
            .Select(p => new Citation(p.Chunk.DocumentId, p.Chunk.DocumentTitle, p.Chunk.Section, p.Score))
            .DistinctBy(c => (c.DocumentId, c.Section))
            .OrderByDescending(c => c.RelevanceScore)
            .ToList();
    }

    internal void RecordFallback(Department department)
    {
        _fallbacks[department] = true;
        _citations.TryRemove(department, out _);
    }

    public bool FallbackIssuedBy(Department department) => _fallbacks.ContainsKey(department);

    public IReadOnlyList<Citation> CitationsFor(Department department) =>
        !FallbackIssuedBy(department) && _citations.TryGetValue(department, out var citations) ? citations : [];
}
