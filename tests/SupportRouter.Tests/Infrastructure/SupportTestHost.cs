using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using SupportRouter.Agents.Configuration;
using SupportRouter.Contracts;
using SupportRouter.Knowledge;
using SupportRouter.Orchestration;
using SupportRouter.Persistence;

namespace SupportRouter.Tests.Infrastructure;

/// <summary>
/// Composition root for tests: real agents, workflow, knowledge and EF Core (SQLite in-memory),
/// with only the chat model and embedding model faked. Every call gets a fresh DI scope.
/// </summary>
public sealed class SupportTestHost : IAsyncDisposable
{
    private readonly SqliteConnection _connection;

    private SupportTestHost(ServiceProvider services, SqliteConnection connection, ScriptedSupportChatClient chat, KeywordEmbeddingGenerator embeddings)
    {
        Services = services;
        _connection = connection;
        Chat = chat;
        Embeddings = embeddings;
    }

    public ServiceProvider Services { get; }

    public ScriptedSupportChatClient Chat { get; }

    public KeywordEmbeddingGenerator Embeddings { get; }

    public static async Task<SupportTestHost> CreateAsync(bool ingest = true)
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var chat = new ScriptedSupportChatClient();
        var embeddings = new KeywordEmbeddingGenerator();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<SupportDbContext>(o => o.UseSqlite(connection));
        services.AddSingleton<IChatClient>(chat);
        services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(embeddings);
        services
            .AddSupportKnowledge(o => o.EmbeddingModelId = "test-embeddings")
            .AddSupportPersistence()
            .AddSupportAgents()
            .AddSupportOrchestration();

        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        var host = new SupportTestHost(provider, connection, chat, embeddings);

        await using (var scope = provider.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<SupportDbContext>().InitializeSupportDatabaseAsync();
            if (ingest)
            {
                await scope.ServiceProvider.GetRequiredService<KnowledgeIngestionService>().IngestAsync(CancellationToken.None);
            }
        }

        return host;
    }

    public async Task<string> CreateSessionAsync(string userId)
    {
        await using var scope = Services.CreateAsyncScope();
        var session = await scope.ServiceProvider.GetRequiredService<ISessionRepository>().CreateSessionAsync(userId, CancellationToken.None);
        return session.SessionId;
    }

    public async Task<SupportTurnResponse> SendAsync(string sessionId, string userId, string message)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISupportConversationService>()
            .RunTurnAsync(sessionId, new SupportTurnRequest(userId, message), CancellationToken.None);
    }

    public async Task<IReadOnlyList<HandoffRecord>> GetHandoffsAsync(string sessionId)
    {
        await using var scope = Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISessionRepository>().GetHandoffsAsync(sessionId, CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
