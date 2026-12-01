using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;
using SupportRouter.Contracts;

namespace SupportRouter.Tests.Infrastructure;

/// <summary>Keyword tables shared by the fake embedding model and the scripted "LLM".</summary>
public static partial class DepartmentKeywords
{
    private static readonly Dictionary<Department, HashSet<string>> Words = new()
    {
        [Department.Billing] = ["invoice", "invoices", "invoicing", "charge", "charged", "charges", "payment", "payments",
            "refund", "refunds", "billing", "credit", "credits", "dispute", "disputes", "disputing"],
        [Department.Compliance] = ["retention", "retained", "hipaa", "soc", "deletion", "encryption", "compliance", "legal", "gdpr"],
        [Department.Technical] = ["api", "timeout", "timeouts", "429", "401", "webhook", "webhooks", "error", "errors",
            "outage", "5xx", "troubleshooting", "rate"]
    };

    [GeneratedRegex("[a-z0-9]+")]
    private static partial Regex WordPattern();

    public static IReadOnlyList<Department> Specialists { get; } = [Department.Billing, Department.Compliance, Department.Technical];

    public static float[] Score(string text)
    {
        var tokens = WordPattern().Matches(text.ToLowerInvariant()).Select(m => m.Value).ToList();
        return Specialists.Select(d => (float)tokens.Count(t => Words[d].Contains(t))).ToArray();
    }

    public static Department? Classify(string text)
    {
        var scores = Score(text);
        var max = scores.Max();
        return max <= 0 ? null : Specialists[Array.IndexOf(scores, max)];
    }
}

/// <summary>Deterministic stand-in for an embedding model: one dimension per department concept.</summary>
public sealed class KeywordEmbeddingGenerator : IEmbeddingGenerator<string, Embedding<float>>
{
    public int GeneratedCount { get; private set; }

    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        var result = new GeneratedEmbeddings<Embedding<float>>();
        foreach (var value in values)
        {
            GeneratedCount++;
            result.Add(new Embedding<float>(DepartmentKeywords.Score(value)));
        }

        return Task.FromResult(result);
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }
}

public sealed record ModelCall(string Role, IReadOnlyList<string> ToolNames, IReadOnlyList<string> MessageTexts)
{
    public string Transcript => string.Join("\n", MessageTexts);
}

/// <summary>
/// Scripted replacement for an LLM. It acts as Coordinator or specialist depending on the agent instructions,
/// follows the handoff tools it is offered, and records every call so tests can inspect what each agent saw.
/// </summary>
public sealed class ScriptedSupportChatClient : IChatClient
{
    private readonly List<ModelCall> _calls = [];

    public IReadOnlyList<ModelCall> Calls
    {
        get
        {
            lock (_calls)
            {
                return [.. _calls];
            }
        }
    }

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var history = messages.ToList();
        var role = DetectRole(history, options);
        var tools = options?.Tools ?? [];

        lock (_calls)
        {
            _calls.Add(new ModelCall(role, tools.Select(t => t.Name).ToList(), history.Select(m => $"{m.Role}: {m.Text}").ToList()));
        }

        var lastUser = history.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? string.Empty;
        var wanted = DepartmentKeywords.Classify(lastUser);

        if (history.Count > 0 && history[^1].Role == ChatRole.Tool)
        {
            return Reply("Done.");
        }

        if (role == "Coordinator")
        {
            var marker = wanted switch
            {
                Department.Billing => "invoices",
                Department.Compliance => "data retention",
                Department.Technical => "API errors",
                _ => null
            };

            var tool = marker is null ? null : tools.FirstOrDefault(t => (t.Description ?? "").Contains(marker, StringComparison.Ordinal));
            return tool is null
                ? Reply("Could you tell me whether this is about billing, compliance or a technical issue?")
                : HandoffTo(tool);
        }

        var own = Enum.Parse<Department>(role);
        if (wanted is not null && wanted != own)
        {
            var back = tools.FirstOrDefault(t => (t.Description ?? "").Contains("Return control to the Coordinator", StringComparison.Ordinal));
            if (back is not null)
            {
                return HandoffTo(back);
            }
        }

        var evidence = history.FirstOrDefault(m => m.Role == ChatRole.System && m.Text.StartsWith("Verified", StringComparison.Ordinal));
        var citation = evidence is null ? null : Regex.Match(evidence.Text, @"\[([a-z0-9\-]+) > ([^\]]+)\]");
        return citation is { Success: true }
            ? Reply($"Here is the answer from the {own} policy [{citation.Groups[1].Value} > {citation.Groups[2].Value}].")
            : Reply("I think I can help with that.");
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        foreach (var update in response.ToChatResponseUpdates())
        {
            yield return update;
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose()
    {
    }

    private static string DetectRole(List<ChatMessage> history, ChatOptions? options)
    {
        var text = (options?.Instructions ?? string.Empty) + "\n" +
                   string.Join("\n", history.Where(m => m.Role == ChatRole.System).Select(m => m.Text));

        if (text.Contains("You are the Coordinator", StringComparison.Ordinal))
        {
            return "Coordinator";
        }

        foreach (var department in DepartmentKeywords.Specialists)
        {
            if (text.Contains($"You are the {department} specialist", StringComparison.Ordinal))
            {
                return department.ToString();
            }
        }

        throw new InvalidOperationException("Could not determine which agent called the model.");
    }

    private static Task<ChatResponse> Reply(string text) =>
        Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, text)));

    private static Task<ChatResponse> HandoffTo(AITool tool) =>
        Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant,
            [new FunctionCallContent(Guid.NewGuid().ToString("N"), tool.Name, new Dictionary<string, object?>())])));
}
