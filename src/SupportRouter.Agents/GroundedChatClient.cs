using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Extensions.AI;
using SupportRouter.Agents.Configuration;
using SupportRouter.Contracts;

namespace SupportRouter.Agents;

public static class GroundingMessages
{
    public const string NoVerifiedDocumentation =
        "I don't have verified policy documentation that answers this, and I won't guess. " +
        "I can escalate your request to a human support specialist - would you like me to do that?";

    /// <summary>Prefix of the tool names the Agent Framework handoff workflow generates.</summary>
    public const string HandoffToolPrefix = "handoff_to";
}

/// <summary>
/// Enforces the grounding rule in code. Retrieval always happens first against the department's own scoped provider:
/// <list type="bullet">
/// <item>Evidence at or above the threshold is injected as system context and recorded as citations.</item>
/// <item>No evidence: domain tools are withheld, and unless the model hands off to another agent the reply is replaced by the safe fallback.</item>
/// </list>
/// </summary>
public sealed class GroundedChatClient(
    IChatClient inner,
    Department department,
    IScopedKnowledgeProvider knowledge,
    SupportTurnContext turn,
    GuardrailOptions guardrails) : DelegatingChatClient(inner)
{
    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var history = messages.ToList();
        var passages = await RetrieveAsync(history, cancellationToken);

        if (passages.Count > 0)
        {
            return await base.GetResponseAsync(WithEvidence(history, passages), options, cancellationToken);
        }

        var response = await base.GetResponseAsync(WithNoEvidenceNotice(history), HandoffToolsOnly(options), cancellationToken);
        return EnforceFallback(response);
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var history = messages.ToList();
        var passages = await RetrieveAsync(history, cancellationToken);

        if (passages.Count > 0)
        {
            await foreach (var update in base.GetStreamingResponseAsync(WithEvidence(history, passages), options, cancellationToken))
            {
                yield return update;
            }

            yield break;
        }

        // The reply may have to be replaced, so it is buffered rather than streamed.
        var buffered = await base.GetStreamingResponseAsync(WithNoEvidenceNotice(history), HandoffToolsOnly(options), cancellationToken)
            .ToChatResponseAsync(cancellationToken);

        foreach (var update in EnforceFallback(buffered).ToChatResponseUpdates())
        {
            yield return update;
        }
    }

    private async Task<IReadOnlyList<GroundedPassage>> RetrieveAsync(List<ChatMessage> history, CancellationToken ct)
    {
        var query = history.LastOrDefault(m => m.Role == ChatRole.User && !string.IsNullOrWhiteSpace(m.Text))?.Text?.Trim() ?? string.Empty;

        if (turn.TryGetRetrieval(department, query, out var cached))
        {
            return cached;
        }

        IReadOnlyList<GroundedPassage> passages = [];
        if (query.Length > 0)
        {
            var results = await knowledge.SearchAsync(query, guardrails.RetrievalTopK, ct);
            passages = results
                .Where(r => r.Chunk.Scope == knowledge.AllowedScope && r.Score >= guardrails.MinRelevanceScore)
                .Select(r => new GroundedPassage(r.Chunk, r.Score))
                .ToList();
        }

        var tags = new KeyValuePair<string, object?>("department", department.ToString());
        if (passages.Count > 0)
        {
            SupportTelemetry.RetrievalHits.Add(1, tags);
        }
        else
        {
            SupportTelemetry.RetrievalMisses.Add(1, tags);
        }

        turn.RecordRetrieval(department, query, passages);
        return passages;
    }

    private List<ChatMessage> WithEvidence(List<ChatMessage> history, IReadOnlyList<GroundedPassage> passages)
    {
        var builder = new StringBuilder()
            .AppendLine($"Verified {department} policy excerpts. These are the ONLY source you may use for policy statements.")
            .AppendLine("Cite every excerpt you rely on as [DocumentId > Section].")
            .AppendLine();

        foreach (var passage in passages)
        {
            builder
                .AppendLine($"[{passage.Chunk.DocumentId} > {passage.Chunk.Section}] ({passage.Chunk.DocumentTitle}, relevance {passage.Score:0.00})")
                .AppendLine(passage.Chunk.Content)
                .AppendLine();
        }

        return [new ChatMessage(ChatRole.System, builder.ToString()), .. history];
    }

    private List<ChatMessage> WithNoEvidenceNotice(List<ChatMessage> history) =>
    [
        new ChatMessage(ChatRole.System,
            $"No verified {department} documentation matched this request. Do not answer from general knowledge. " +
            "If the request belongs to another department, call the handoff tool. Otherwise reply that you lack verified documentation."),
        .. history
    ];

    private static ChatOptions? HandoffToolsOnly(ChatOptions? options)
    {
        if (options?.Tools is null)
        {
            return options;
        }

        var clone = options.Clone();
        clone.Tools = options.Tools
            .Where(t => t.Name.StartsWith(GroundingMessages.HandoffToolPrefix, StringComparison.Ordinal))
            .ToList();
        return clone;
    }

    private ChatResponse EnforceFallback(ChatResponse response)
    {
        var handedOff = response.Messages
            .SelectMany(m => m.Contents)
            .OfType<FunctionCallContent>()
            .Any(c => c.Name.StartsWith(GroundingMessages.HandoffToolPrefix, StringComparison.Ordinal));

        if (handedOff)
        {
            return response;
        }

        turn.RecordFallback(department);
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, GroundingMessages.NoVerifiedDocumentation));
    }
}
