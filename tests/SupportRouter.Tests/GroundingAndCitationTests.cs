using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using SupportRouter.Agents;
using SupportRouter.Agents.Configuration;
using SupportRouter.Contracts;
using SupportRouter.Tests.Infrastructure;

namespace SupportRouter.Tests;

/// <summary>T2.4 - answers are grounded in retrieved documents and cited; with no evidence the agent refuses to guess.</summary>
public sealed class GroundingAndCitationTests
{
    [Fact]
    public async Task Answer_cites_the_documents_it_was_grounded_in()
    {
        await using var host = await SupportTestHost.CreateAsync();
        var sessionId = await host.CreateSessionAsync("user-1");

        var response = await host.SendAsync(sessionId, "user-1", "How do refunds and credits work for a disputed invoice?");

        Assert.Equal(Department.Billing, response.ActiveDepartment);
        Assert.NotEmpty(response.Citations);
        Assert.All(response.Citations, c =>
        {
            Assert.StartsWith("billing-", c.DocumentId);
            Assert.False(string.IsNullOrWhiteSpace(c.Section));
            Assert.True(c.RelevanceScore >= new GuardrailOptions().MinRelevanceScore);
        });
        Assert.Contains(response.Citations, c => response.Reply.Contains(c.DocumentId, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Without_verified_documentation_the_agent_returns_the_safe_fallback_with_no_citations()
    {
        // Nothing ingested: every specialist retrieval comes back empty.
        await using var host = await SupportTestHost.CreateAsync(ingest: false);
        var sessionId = await host.CreateSessionAsync("user-1");

        var response = await host.SendAsync(sessionId, "user-1", "What is the HIPAA data retention policy?");

        Assert.Equal(Department.Compliance, response.ActiveDepartment);
        Assert.Equal(GroundingMessages.NoVerifiedDocumentation, response.Reply);
        Assert.Empty(response.Citations);
    }

    [Fact]
    public async Task Grounded_client_injects_evidence_and_records_citations_when_retrieval_succeeds()
    {
        await using var host = await SupportTestHost.CreateAsync();
        await using var scope = host.Services.CreateAsyncScope();
        var turn = scope.ServiceProvider.GetRequiredService<SupportTurnContext>();
        var knowledge = scope.ServiceProvider.GetRequiredKeyedService<IScopedKnowledgeProvider>(Department.Billing);
        var client = new GroundedChatClient(host.Chat, Department.Billing, knowledge, turn, new GuardrailOptions());

        var response = await client.GetResponseAsync(
            [new ChatMessage(ChatRole.System, "You are the Billing specialist."), new ChatMessage(ChatRole.User, "How do refunds work on my invoice?")]);

        Assert.StartsWith("Here is the answer", response.Text);
        Assert.NotEmpty(turn.CitationsFor(Department.Billing));
        Assert.False(turn.FallbackIssuedBy(Department.Billing));
        Assert.Contains("Verified", host.Chat.Calls.Single().Transcript);
    }

    [Fact]
    public async Task Grounded_client_replaces_ungrounded_answers_and_withholds_domain_tools()
    {
        await using var host = await SupportTestHost.CreateAsync();
        await using var scope = host.Services.CreateAsyncScope();
        var turn = scope.ServiceProvider.GetRequiredService<SupportTurnContext>();
        var knowledge = scope.ServiceProvider.GetRequiredKeyedService<IScopedKnowledgeProvider>(Department.Billing);
        var client = new GroundedChatClient(host.Chat, Department.Billing, knowledge, turn, new GuardrailOptions());

        // Nothing in the billing corpus is about this, so retrieval falls below the relevance threshold.
        var options = new ChatOptions
        {
            Tools = [AIFunctionFactory.Create(() => "secret", "GetInvoiceSummary")]
        };
        var response = await client.GetResponseAsync(
            [new ChatMessage(ChatRole.System, "You are the Billing specialist."), new ChatMessage(ChatRole.User, "What is the airspeed velocity of an unladen swallow?")],
            options);

        Assert.Equal(GroundingMessages.NoVerifiedDocumentation, response.Text);
        Assert.True(turn.FallbackIssuedBy(Department.Billing));
        Assert.Empty(turn.CitationsFor(Department.Billing));
        Assert.Empty(host.Chat.Calls.Single().ToolNames);
    }
}
