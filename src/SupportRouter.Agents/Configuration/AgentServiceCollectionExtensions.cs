using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using SupportRouter.Agents.Specialists;
using SupportRouter.Agents.Tools;
using SupportRouter.Knowledge;

namespace SupportRouter.Agents.Configuration;

public static class AgentServiceCollectionExtensions
{
    /// <summary>Binds the "AI" section and registers provider-switchable IChatClient / IEmbeddingGenerator singletons.</summary>
    public static IServiceCollection AddSupportAi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AiOptions>().Bind(configuration.GetSection(AiOptions.SectionName));

        services.TryAddSingleton<IChatClient>(sp =>
            AiClientFactory.CreateChatClient(sp.GetRequiredService<IOptions<AiOptions>>().Value));

        services.TryAddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(sp =>
            AiClientFactory.CreateEmbeddingGenerator(sp.GetRequiredService<IOptions<AiOptions>>().Value));

        services.AddOptions<KnowledgeOptions>()
            .Configure<IOptions<AiOptions>>((knowledge, ai) => knowledge.EmbeddingModelId = ai.Value.EmbeddingModelId);

        return services;
    }

    /// <summary>
    /// Registers the four agents as scoped services. Each specialist receives only its own keyed
    /// <see cref="Contracts.IScopedKnowledgeProvider"/>, which is how least privilege is enforced.
    /// </summary>
    public static IServiceCollection AddSupportAgents(this IServiceCollection services)
    {
        services.TryAddSingleton<IInvoiceSummaryService, SampleInvoiceSummaryService>();
        services.TryAddSingleton<IPolicyCatalogService, SamplePolicyCatalogService>();
        services.TryAddSingleton<IServiceStatusService, SampleServiceStatusService>();

        services.AddOptions<AiOptions>();
        services.TryAddScoped<SupportTurnContext>();
        services.TryAddScoped<CoordinatorAgent>();
        services.TryAddScoped<BillingAgent>();
        services.TryAddScoped<ComplianceAgent>();
        services.TryAddScoped<TechnicalAgent>();
        services.TryAddScoped<SupportAgentRoster>();
        return services;
    }
}
