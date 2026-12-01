using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SupportRouter.Contracts;
using SupportRouter.Tests.Infrastructure;

namespace SupportRouter.Tests;

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"supportrouter-tests-{Guid.NewGuid():N}.db");

    public ApiFactory()
    {
        // Program.cs reads the provider while building, before WebApplicationFactory can inject configuration.
        Environment.SetEnvironmentVariable("Persistence__Provider", "Sqlite");
        Environment.SetEnvironmentVariable("ConnectionStrings__supportdb", $"Data Source={_dbPath}");
        Environment.SetEnvironmentVariable("AI__EmbeddingModelId", "test-embeddings");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IChatClient>();
            services.RemoveAll<IEmbeddingGenerator<string, Embedding<float>>>();
            services.AddSingleton<IChatClient>(new ScriptedSupportChatClient());
            services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(new KeywordEmbeddingGenerator());
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try
            {
                File.Delete(_dbPath);
            }
            catch (IOException)
            {
            }
        }
    }
}

public sealed class ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Full_conversation_flow_over_http()
    {
        var ingest = await _client.PostAsync("/api/knowledge/ingest", null);
        ingest.EnsureSuccessStatusCode();
        var ingested = await ingest.Content.ReadFromJsonAsync<IngestionResponse>();
        Assert.True(ingested!.Chunks > 0);

        var created = await _client.PostAsJsonAsync("/api/sessions", new CreateSessionRequest("api-user"));
        created.EnsureSuccessStatusCode();
        var sessionId = (await created.Content.ReadFromJsonAsync<CreateSessionResponse>())!.SessionId;

        var turn = await _client.PostAsJsonAsync($"/api/sessions/{sessionId}/messages",
            new SupportTurnRequest("api-user", "I was charged twice on my latest invoice"));
        turn.EnsureSuccessStatusCode();
        var body = (await turn.Content.ReadFromJsonAsync<SupportTurnResponse>())!;
        Assert.Equal(Department.Billing, body.ActiveDepartment);
        Assert.True(body.HandoffOccurred);
        Assert.NotEmpty(body.Citations);

        var history = await _client.GetFromJsonAsync<SessionHistoryResponse>($"/api/sessions/{sessionId}/history?userId=api-user");
        Assert.Equal(Department.Billing, history!.ActiveDepartment);
        Assert.Equal(2, history.Turns.Count);
        Assert.Single(history.Handoffs);
    }

    [Fact]
    public async Task Unknown_session_returns_404()
    {
        var response = await _client.PostAsJsonAsync("/api/sessions/does-not-exist/messages", new SupportTurnRequest("api-user", "hello"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Another_users_session_is_not_readable()
    {
        var created = await _client.PostAsJsonAsync("/api/sessions", new CreateSessionRequest("owner"));
        var sessionId = (await created.Content.ReadFromJsonAsync<CreateSessionResponse>())!.SessionId;

        var response = await _client.GetAsync($"/api/sessions/{sessionId}/history?userId=intruder");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_input_returns_400()
    {
        var created = await _client.PostAsJsonAsync("/api/sessions", new CreateSessionRequest("api-user"));
        var sessionId = (await created.Content.ReadFromJsonAsync<CreateSessionResponse>())!.SessionId;

        var blankMessage = await _client.PostAsJsonAsync($"/api/sessions/{sessionId}/messages", new SupportTurnRequest("api-user", "   "));
        var blankUser = await _client.PostAsJsonAsync("/api/sessions", new CreateSessionRequest(""));
        var noUserHistory = await _client.GetAsync($"/api/sessions/{sessionId}/history");

        Assert.Equal(HttpStatusCode.BadRequest, blankMessage.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, blankUser.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noUserHistory.StatusCode);
    }

    [Fact]
    public async Task Health_endpoint_is_available()
    {
        var response = await _client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
