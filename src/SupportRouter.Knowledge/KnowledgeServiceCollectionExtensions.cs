using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SupportRouter.Contracts;

namespace SupportRouter.Knowledge;

public static class KnowledgeServiceCollectionExtensions
{
    /// <summary>
    /// Registers chunking, ingestion and one keyed <see cref="IScopedKnowledgeProvider"/> per specialist department.
    /// Requires an <c>IEmbeddingGenerator&lt;string, Embedding&lt;float&gt;&gt;</c> registration.
    /// </summary>
    public static IServiceCollection AddSupportKnowledge(
        this IServiceCollection services,
        Action<KnowledgeOptions>? configure = null)
    {
        services.AddOptions<KnowledgeOptions>();
        if (configure is not null)
        {
            services.Configure(configure);
        }

        services.TryAddSingleton<IKnowledgeDocumentSource, EmbeddedSampleDocumentSource>();
        services.TryAddSingleton<IDocumentChunker>(sp =>
            new MarkdownDocumentChunker(sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<KnowledgeOptions>>().Value.MaxChunkCharacters));
        services.TryAddSingleton<InMemoryVectorIndex>();
        services.TryAddSingleton<IChunkEmbeddingStore, NullChunkEmbeddingStore>();
        services.TryAddScoped<KnowledgeIngestionService>();

        foreach (var department in new[] { Department.Billing, Department.Compliance, Department.Technical })
        {
            services.AddKeyedSingleton<IScopedKnowledgeProvider>(department, (sp, key) =>
                new ScopedKnowledgeProvider(
                    (Department)key!,
                    sp.GetRequiredService<InMemoryVectorIndex>(),
                    sp.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>()));
        }

        return services;
    }
}

/// <summary>Default store that caches nothing; replaced by the EF Core implementation in the persistence layer.</summary>
internal sealed class NullChunkEmbeddingStore : IChunkEmbeddingStore
{
    public Task<IReadOnlyList<EmbeddedChunk>> LoadAsync(string embeddingModelId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<EmbeddedChunk>>([]);

    public Task ReplaceAsync(string embeddingModelId, IReadOnlyList<EmbeddedChunk> chunks, CancellationToken ct) =>
        Task.CompletedTask;
}
