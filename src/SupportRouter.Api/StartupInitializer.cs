using SupportRouter.Contracts;
using SupportRouter.Knowledge;
using SupportRouter.Persistence;

namespace SupportRouter.Api;

/// <summary>Creates/migrates the schema and warms the in-memory vector index from the durable embedding cache.</summary>
public sealed class StartupInitializer(IServiceProvider services, ILogger<StartupInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<SupportDbContext>();
        await db.InitializeSupportDatabaseAsync(cancellationToken);

        var ingestion = scope.ServiceProvider.GetRequiredService<KnowledgeIngestionService>();
        var cached = await ingestion.LoadFromCacheAsync(cancellationToken);

        if (cached == 0)
        {
            logger.LogWarning("Knowledge index is empty. Call POST /api/knowledge/ingest to seed the sample policies.");
        }
        else
        {
            logger.LogInformation("Loaded {Chunks} cached knowledge chunks into the in-memory index.", cached);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
