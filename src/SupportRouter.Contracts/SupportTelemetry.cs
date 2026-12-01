using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace SupportRouter.Contracts;

/// <summary>Shared ActivitySource and Meter so every layer emits into the same OpenTelemetry source.</summary>
public static class SupportTelemetry
{
    public const string SourceName = "SupportRouter";

    /// <summary>Source/meter name used by the IChatClient, embedding and agent OpenTelemetry middleware.</summary>
    public const string AiSourceName = "SupportRouter.AI";

    public static readonly ActivitySource ActivitySource = new(SourceName);

    public static readonly Meter Meter = new(SourceName);

    public static readonly Counter<long> Handoffs =
        Meter.CreateCounter<long>("supportrouter.handoffs", description: "Department handoffs performed.");

    public static readonly Counter<long> RetrievalHits =
        Meter.CreateCounter<long>("supportrouter.retrieval.hits", description: "Retrievals that returned grounded passages.");

    public static readonly Counter<long> RetrievalMisses =
        Meter.CreateCounter<long>("supportrouter.retrieval.misses", description: "Retrievals with no passage above the relevance threshold.");
}
