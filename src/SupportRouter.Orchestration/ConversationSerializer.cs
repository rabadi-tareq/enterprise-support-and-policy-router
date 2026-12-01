using System.Text.Json;
using Microsoft.Extensions.AI;
using SupportRouter.Agents;
using SupportRouter.Contracts;

namespace SupportRouter.Orchestration;

/// <summary>Serializes the conversation that is persisted per session (the Agent Framework session state for this app).</summary>
public static class ConversationSerializer
{
    public static List<ChatMessage> Deserialize(string? json) =>
        string.IsNullOrWhiteSpace(json)
            ? []
            : JsonSerializer.Deserialize<List<ChatMessage>>(json, AIJsonUtilities.DefaultOptions) ?? [];

    public static string Serialize(IEnumerable<ChatMessage> messages) =>
        JsonSerializer.Serialize(Sanitize(messages), AIJsonUtilities.DefaultOptions);

    /// <summary>Removes handoff tool calls/results; they are workflow plumbing and must not be replayed into later turns.</summary>
    public static List<ChatMessage> Sanitize(IEnumerable<ChatMessage> messages)
    {
        var all = messages.ToList();

        var handoffCallIds = all
            .SelectMany(m => m.Contents)
            .OfType<FunctionCallContent>()
            .Where(c => c.Name.StartsWith(GroundingMessages.HandoffToolPrefix, StringComparison.Ordinal))
            .Select(c => c.CallId)
            .ToHashSet(StringComparer.Ordinal);

        var result = new List<ChatMessage>(all.Count);
        foreach (var message in all)
        {
            var kept = message.Contents
                .Where(c => c switch
                {
                    FunctionCallContent call => !handoffCallIds.Contains(call.CallId),
                    FunctionResultContent res => !handoffCallIds.Contains(res.CallId),
                    _ => true
                })
                .ToList();

            if (kept.Count == 0)
            {
                continue;
            }

            if (kept.Count == message.Contents.Count)
            {
                result.Add(message);
            }
            else
            {
                var copy = message.Clone();
                copy.Contents = kept;
                result.Add(copy);
            }
        }

        return result;
    }

    /// <summary>The readable user/assistant turns of a conversation (tool plumbing excluded).</summary>
    public static IReadOnlyList<ConversationTurn> ToTurns(IEnumerable<ChatMessage> messages) =>
        messages
            .Where(m => (m.Role == ChatRole.User || m.Role == ChatRole.Assistant) && !string.IsNullOrWhiteSpace(m.Text))
            .Select(m => new ConversationTurn(m.Role.Value, m.AuthorName, m.Text))
            .ToList();
}
