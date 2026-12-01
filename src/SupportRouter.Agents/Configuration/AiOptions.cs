namespace SupportRouter.Agents.Configuration;

public enum AiProvider
{
    Ollama,
    OpenAI,
    AzureOpenAI
}

public sealed class AiOptions
{
    public const string SectionName = "AI";

    public string Provider { get; set; } = nameof(AiProvider.Ollama);
    public string ModelId { get; set; } = "llama3.2";
    public string EmbeddingModelId { get; set; } = "nomic-embed-text";
    public OllamaOptions Ollama { get; set; } = new();
    public OpenAIOptions OpenAI { get; set; } = new();
    public AzureOpenAIOptions AzureOpenAI { get; set; } = new();
    public GuardrailOptions Guardrails { get; set; } = new();
}

public sealed class OllamaOptions
{
    public string Endpoint { get; set; } = "http://localhost:11434";
}

public sealed class OpenAIOptions
{
    public string ApiKey { get; set; } = "";

    /// <summary>Optional override for OpenAI-compatible endpoints.</summary>
    public string Endpoint { get; set; } = "";
}

public sealed class AzureOpenAIOptions
{
    public string Endpoint { get; set; } = "";

    /// <summary>Chat deployment name; falls back to <see cref="AiOptions.ModelId"/> when empty.</summary>
    public string DeploymentName { get; set; } = "";

    public bool UseManagedIdentity { get; set; } = true;

    /// <summary>Only used when <see cref="UseManagedIdentity"/> is false.</summary>
    public string ApiKey { get; set; } = "";
}

public sealed class GuardrailOptions
{
    /// <summary>Maximum agent hops (handoffs included) allowed while answering a single user message.</summary>
    public int MaxTurns { get; set; } = 8;

    public int RequestTimeoutSeconds { get; set; } = 60;

    public bool EnableSensitiveDataLogging { get; set; }

    /// <summary>Minimum similarity for a chunk to count as grounding evidence.</summary>
    public float MinRelevanceScore { get; set; } = 0.70f;

    public int RetrievalTopK { get; set; } = 3;
}
