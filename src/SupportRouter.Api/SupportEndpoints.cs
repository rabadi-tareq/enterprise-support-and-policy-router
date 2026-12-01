using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using SupportRouter.Contracts;
using SupportRouter.Knowledge;
using SupportRouter.Persistence;

namespace SupportRouter.Api;

public static class SupportEndpoints
{
    public static IEndpointRouteBuilder MapSupportEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");

        var sessions = api.MapGroup("/sessions").WithTags("Sessions");
        sessions.MapPost("/", CreateSession)
            .WithName("CreateSession")
            .WithSummary("Creates a new persistent support session.");
        sessions.MapPost("/{sessionId}/messages", PostMessage)
            .WithName("PostMessage")
            .WithSummary("Runs one conversation turn through the handoff workflow and persists the updated session.");
        sessions.MapGet("/{sessionId}/history", GetHistory)
            .WithName("GetHistory")
            .WithSummary("Returns the conversation turns and the handoff audit trail for a session.");

        api.MapPost("/knowledge/ingest", Ingest)
            .WithTags("Knowledge")
            .WithName("IngestKnowledge")
            .WithSummary("Seeds or re-indexes the sample policies into department-scoped vector collections.");

        return app;
    }

    private static async Task<Results<Ok<CreateSessionResponse>, ValidationProblem>> CreateSession(
        CreateSessionRequest request, ISessionRepository sessions, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request?.UserId) || request.UserId.Length > 128)
        {
            return TypedResults.ValidationProblem(Errors(nameof(request.UserId), "UserId is required (max 128 characters)."));
        }

        var session = await sessions.CreateSessionAsync(request.UserId.Trim(), ct);
        return TypedResults.Ok(new CreateSessionResponse(session.SessionId));
    }

    private static async Task<Results<Ok<SupportTurnResponse>, ValidationProblem, ProblemHttpResult>> PostMessage(
        string sessionId, SupportTurnRequest request, ISupportConversationService conversations, ILogger<SupportTurnResponse> logger, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request?.UserId))
        {
            return TypedResults.ValidationProblem(Errors(nameof(request.UserId), "UserId is required."));
        }

        if (string.IsNullOrWhiteSpace(request.Message) || request.Message.Length > Orchestration.SupportConversationService.MaxMessageLength)
        {
            return TypedResults.ValidationProblem(Errors(nameof(request.Message),
                $"Message is required (max {Orchestration.SupportConversationService.MaxMessageLength} characters)."));
        }

        try
        {
            return TypedResults.Ok(await conversations.RunTurnAsync(sessionId, request, ct));
        }
        catch (SessionNotFoundException)
        {
            return TypedResults.Problem("Session not found.", statusCode: StatusCodes.Status404NotFound);
        }
        catch (SessionConflictException)
        {
            return TypedResults.Problem("The session was modified by another request. Retry the message.", statusCode: StatusCodes.Status409Conflict);
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "AI provider request failed");
            return TypedResults.Problem("The AI provider is unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return TypedResults.Problem("The request exceeded the configured timeout.", statusCode: StatusCodes.Status504GatewayTimeout);
        }
    }

    private static async Task<Results<Ok<SessionHistoryResponse>, ValidationProblem, ProblemHttpResult>> GetHistory(
        string sessionId, [FromQuery] string? userId, ISupportConversationService conversations, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return TypedResults.ValidationProblem(Errors(nameof(userId), "The userId query parameter is required."));
        }

        try
        {
            return TypedResults.Ok(await conversations.GetHistoryAsync(sessionId, userId, ct));
        }
        catch (SessionNotFoundException)
        {
            return TypedResults.Problem("Session not found.", statusCode: StatusCodes.Status404NotFound);
        }
    }

    private static async Task<Results<Ok<IngestionResponse>, ProblemHttpResult>> Ingest(
        KnowledgeIngestionService ingestion, ILogger<KnowledgeIngestionService> logger, CancellationToken ct)
    {
        try
        {
            var result = await ingestion.IngestAsync(ct);
            return TypedResults.Ok(new IngestionResponse(result.Documents, result.Chunks, result.EmbeddingsGenerated, result.EmbeddingsReused));
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Embedding provider request failed during ingestion");
            return TypedResults.Problem("The embedding provider is unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    private static Dictionary<string, string[]> Errors(string field, string message) =>
        new() { [field] = [message] };
}
