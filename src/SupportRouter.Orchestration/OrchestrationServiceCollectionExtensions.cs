using Microsoft.Extensions.DependencyInjection;
using SupportRouter.Contracts;

namespace SupportRouter.Orchestration;

public static class OrchestrationServiceCollectionExtensions
{
    public static IServiceCollection AddSupportOrchestration(this IServiceCollection services)
    {
        services.AddScoped<HandoffWorkflowFactory>();
        services.AddScoped<ISupportConversationService, SupportConversationService>();
        return services;
    }
}
