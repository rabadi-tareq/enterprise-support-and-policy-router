using System.Diagnostics;
using Microsoft.Agents.AI.Workflows;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SupportRouter.Agents;
using SupportRouter.Agents.Configuration;
using SupportRouter.Contracts;

namespace SupportRouter.Orchestration;

public sealed class SupportConversationService(
    ISessionRepository sessions,
    IThreadPersistenceStore threads,
    HandoffWorkflowFactory workflowFactory,
    SupportTurnContext turn,
    IOptions<AiOptions> options,
    ILogger<SupportConversationService> logger) : ISupportConversationService
{
    public const int MaxMessageLength = 4000;

    public const string GuardrailTrippedReply =
        "I wasn't able to settle on the right team for this request, so I'm stopping here rather than guessing. " +
        "I can escalate you to a human support specialist - would you like me to do that?";

    public async Task<SupportTurnResponse> RunTurnAsync(string sessionId, SupportTurnRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.UserId))
        {
            throw new ArgumentException("UserId is required.", nameof(request));
        }

        if (string.IsNullOrWhiteSpace(request.Message) || request.Message.Length > MaxMessageLength)
        {
            throw new ArgumentException($"Message is required and must be at most {MaxMessageLength} characters.", nameof(request));
        }

        using var activity = SupportTelemetry.ActivitySource.StartActivity("support.turn");
        activity?.SetTag("support.session_id", sessionId);

        var session = await sessions.GetSessionAsync(sessionId, ct);
        if (session is null || !string.Equals(session.UserId, request.UserId, StringComparison.Ordinal))
        {
            throw new SessionNotFoundException(sessionId);
        }

        var guardrails = options.Value.Guardrails;
        turn.Reset();

        var history = ConversationSerializer.Deserialize(await threads.LoadSerializedThreadAsync(sessionId, ct));
        history.Add(new ChatMessage(ChatRole.User, request.Message.Trim()));

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(guardrails.RequestTimeoutSeconds));

        var run = await RunWorkflowAsync(session.ActiveDepartment, history, guardrails.MaxTurns, timeout.Token);

        var conversation = run.Messages ?? history;
        var reply = run.GuardrailTripped ? GuardrailTrippedReply : ExtractReply(conversation, history.Count);
        if (run.GuardrailTripped || run.Messages is null)
        {
            conversation = [.. history, new ChatMessage(ChatRole.Assistant, reply)];
        }

        var activeDepartment = run.GuardrailTripped
            ? Department.Coordinator
            : run.Visits.Count > 0 ? run.Visits[^1] : session.ActiveDepartment;

        // Save the thread first so a concurrency conflict never leaves orphaned handoff audits.
        await threads.SaveSerializedThreadAsync(
            sessionId, request.UserId, activeDepartment, ConversationSerializer.Serialize(conversation), ct);

        var handoffs = ExtractHandoffs(run.Visits);
        foreach (var (from, to) in handoffs)
        {
            await threads.RecordHandoffAsync(sessionId, from, to, DescribeReason(from, to), ct);
            SupportTelemetry.Handoffs.Add(1,
                new KeyValuePair<string, object?>("from", from.ToString()),
                new KeyValuePair<string, object?>("to", to.ToString()));
        }

        var citations = run.GuardrailTripped ? [] : turn.CitationsFor(activeDepartment);
        activity?.SetTag("support.active_department", activeDepartment.ToString());
        activity?.SetTag("support.handoffs", handoffs.Count);

        logger.LogInformation(
            "Session {SessionId} answered by {Department} with {Handoffs} handoff(s) and {Citations} citation(s)",
            sessionId, activeDepartment, handoffs.Count, citations.Count);

        return new SupportTurnResponse(sessionId, activeDepartment, reply, citations, HandoffOccurred: handoffs.Count > 0);
    }

    public async Task<SessionHistoryResponse> GetHistoryAsync(string sessionId, string userId, CancellationToken ct)
    {
        var session = await sessions.GetSessionAsync(sessionId, ct);
        if (session is null || !string.Equals(session.UserId, userId, StringComparison.Ordinal))
        {
            throw new SessionNotFoundException(sessionId);
        }

        var messages = ConversationSerializer.Deserialize(await threads.LoadSerializedThreadAsync(sessionId, ct));
        var handoffs = await sessions.GetHandoffsAsync(sessionId, ct);

        return new SessionHistoryResponse(
            sessionId, session.ActiveDepartment, ConversationSerializer.ToTurns(messages), handoffs);
    }

    private async Task<WorkflowRun> RunWorkflowAsync(
        Department start, List<ChatMessage> history, int maxHops, CancellationToken ct)
    {
        var workflow = workflowFactory.Build(start);
        var visits = new List<Department>();
        List<ChatMessage>? output = null;

        using var activity = SupportTelemetry.ActivitySource.StartActivity("support.handoff_workflow");
        activity?.SetTag("support.start_department", start.ToString());

        await using var run = await InProcessExecution.RunStreamingAsync(workflow, history, cancellationToken: ct);
        await run.TrySendMessageAsync(new TurnToken(emitEvents: true));

        await foreach (var workflowEvent in run.WatchStreamAsync(ct))
        {
            switch (workflowEvent)
            {
                case ExecutorInvokedEvent invoked when HandoffWorkflowFactory.DepartmentFromExecutorId(invoked.ExecutorId) is { } department:
                    visits.Add(department);
                    if (visits.Count > maxHops)
                    {
                        logger.LogWarning("Handoff guardrail tripped after {Hops} agent hops", visits.Count);
                        return new WorkflowRun(visits, null, GuardrailTripped: true);
                    }

                    break;

                case WorkflowOutputEvent { Data: List<ChatMessage> messages }:
                    output = messages;
                    break;

                case WorkflowErrorEvent error:
                    throw new InvalidOperationException(
                        $"The support workflow failed: {error.Exception?.Message ?? "unknown error"}", error.Exception);
            }
        }

        activity?.SetTag("support.agent_hops", visits.Count);
        return new WorkflowRun(visits, output, GuardrailTripped: false);
    }

    private static string ExtractReply(List<ChatMessage> conversation, int inputCount)
    {
        var candidates = conversation.Count > inputCount ? conversation.Skip(inputCount) : conversation;
        var text = candidates.LastOrDefault(m => m.Role == ChatRole.Assistant && !string.IsNullOrWhiteSpace(m.Text))?.Text;
        return string.IsNullOrWhiteSpace(text) ? GroundingMessages.NoVerifiedDocumentation : text.Trim();
    }

    private static List<(Department From, Department To)> ExtractHandoffs(IReadOnlyList<Department> visits)
    {
        var handoffs = new List<(Department, Department)>();
        for (var i = 1; i < visits.Count; i++)
        {
            if (visits[i] != visits[i - 1])
            {
                handoffs.Add((visits[i - 1], visits[i]));
            }
        }

        return handoffs;
    }

    private static string DescribeReason(Department from, Department to) =>
        to == Department.Coordinator
            ? $"{from} returned control to the Coordinator: request is outside its department or the topic changed."
            : $"Coordinator routed the request to {to}: {HandoffWorkflowFactory.RouteReason(to)}";

    private sealed record WorkflowRun(IReadOnlyList<Department> Visits, List<ChatMessage>? Messages, bool GuardrailTripped);
}
