using System.ClientModel;
using Azure.AI.OpenAI;
using Azure.Identity;
using Microsoft.Extensions.AI;
using OllamaSharp;
using OpenAI;
using SupportRouter.Contracts;

namespace SupportRouter.Agents.Configuration;

/// <summary>Maps <see cref="AiOptions"/> to provider SDKs. Everything downstream only sees Microsoft.Extensions.AI abstractions.</summary>
public static class AiClientFactory
{
    public static AiProvider ParseProvider(AiOptions options) =>
        Enum.TryParse<AiProvider>(options.Provider, ignoreCase: true, out var provider)
            ? provider
            : throw new InvalidOperationException(
                $"Unsupported AI:Provider '{options.Provider}'. Expected one of: {string.Join(", ", Enum.GetNames<AiProvider>())}.");

    public static IChatClient CreateChatClient(AiOptions options)
    {
        IChatClient inner = ParseProvider(options) switch
        {
            AiProvider.Ollama => new OllamaApiClient(new Uri(options.Ollama.Endpoint), options.ModelId),
            AiProvider.OpenAI => CreateOpenAIClient(options).GetChatClient(options.ModelId).AsIChatClient(),
            AiProvider.AzureOpenAI => CreateAzureClient(options)
                .GetChatClient(string.IsNullOrWhiteSpace(options.AzureOpenAI.DeploymentName) ? options.ModelId : options.AzureOpenAI.DeploymentName)
                .AsIChatClient(),
            _ => throw new InvalidOperationException("Unsupported provider.")
        };

        return inner
            .AsBuilder()
            .UseOpenTelemetry(sourceName: SupportTelemetry.AiSourceName,
                configure: c => c.EnableSensitiveData = options.Guardrails.EnableSensitiveDataLogging)
            .Build();
    }

    public static IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(AiOptions options)
    {
        IEmbeddingGenerator<string, Embedding<float>> inner = ParseProvider(options) switch
        {
            AiProvider.Ollama => new OllamaApiClient(new Uri(options.Ollama.Endpoint), options.EmbeddingModelId),
            AiProvider.OpenAI => CreateOpenAIClient(options).GetEmbeddingClient(options.EmbeddingModelId).AsIEmbeddingGenerator(),
            AiProvider.AzureOpenAI => CreateAzureClient(options).GetEmbeddingClient(options.EmbeddingModelId).AsIEmbeddingGenerator(),
            _ => throw new InvalidOperationException("Unsupported provider.")
        };

        return inner
            .AsBuilder()
            .UseOpenTelemetry(sourceName: SupportTelemetry.AiSourceName,
                configure: c => c.EnableSensitiveData = options.Guardrails.EnableSensitiveDataLogging)
            .Build();
    }

    private static OpenAIClient CreateOpenAIClient(AiOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.OpenAI.ApiKey))
        {
            throw new InvalidOperationException("AI:OpenAI:ApiKey is required when AI:Provider is OpenAI. Supply it via user-secrets or environment variables.");
        }

        var clientOptions = new OpenAIClientOptions();
        if (!string.IsNullOrWhiteSpace(options.OpenAI.Endpoint))
        {
            clientOptions.Endpoint = new Uri(options.OpenAI.Endpoint);
        }

        return new OpenAIClient(new ApiKeyCredential(options.OpenAI.ApiKey), clientOptions);
    }

    private static AzureOpenAIClient CreateAzureClient(AiOptions options)
    {
        var azure = options.AzureOpenAI;
        if (string.IsNullOrWhiteSpace(azure.Endpoint))
        {
            throw new InvalidOperationException("AI:AzureOpenAI:Endpoint is required when AI:Provider is AzureOpenAI.");
        }

        var endpoint = new Uri(azure.Endpoint);
        if (azure.UseManagedIdentity)
        {
            return new AzureOpenAIClient(endpoint, new DefaultAzureCredential());
        }

        if (string.IsNullOrWhiteSpace(azure.ApiKey))
        {
            throw new InvalidOperationException("AI:AzureOpenAI:ApiKey is required when UseManagedIdentity is false.");
        }

        return new AzureOpenAIClient(endpoint, new ApiKeyCredential(azure.ApiKey));
    }
}
