using SupportRouter.Contracts;
using SupportRouter.Tests.Infrastructure;

namespace SupportRouter.Tests;

/// <summary>T2.1 - the Coordinator hands each intent to the right specialist and the handoff is audited.</summary>
public sealed class RoutingAccuracyTests
{
    [Theory]
    [InlineData("I was charged twice on my latest invoice", Department.Billing)]
    [InlineData("How long is your data retention period for HIPAA records?", Department.Compliance)]
    [InlineData("Our API returns a 429 error and webhook timeouts", Department.Technical)]
    public async Task Coordinator_routes_intent_to_correct_specialist_and_audits_handoff(string message, Department expected)
    {
        await using var host = await SupportTestHost.CreateAsync();
        var sessionId = await host.CreateSessionAsync("user-1");

        var response = await host.SendAsync(sessionId, "user-1", message);

        Assert.Equal(expected, response.ActiveDepartment);
        Assert.True(response.HandoffOccurred);

        var audit = Assert.Single(await host.GetHandoffsAsync(sessionId));
        Assert.Equal(Department.Coordinator, audit.From);
        Assert.Equal(expected, audit.To);
        Assert.False(string.IsNullOrWhiteSpace(audit.Reason));
    }

    [Fact]
    public async Task Ambiguous_request_stays_with_coordinator_without_handoff()
    {
        await using var host = await SupportTestHost.CreateAsync();
        var sessionId = await host.CreateSessionAsync("user-1");

        var response = await host.SendAsync(sessionId, "user-1", "Hello, I need some help");

        Assert.Equal(Department.Coordinator, response.ActiveDepartment);
        Assert.False(response.HandoffOccurred);
        Assert.Empty(response.Citations);
        Assert.Empty(await host.GetHandoffsAsync(sessionId));
    }

    [Fact]
    public async Task Topic_change_returns_through_coordinator_to_the_new_specialist()
    {
        await using var host = await SupportTestHost.CreateAsync();
        var sessionId = await host.CreateSessionAsync("user-1");
        await host.SendAsync(sessionId, "user-1", "I was charged twice on my invoice");

        var response = await host.SendAsync(sessionId, "user-1", "What is the HIPAA data retention policy?");

        Assert.Equal(Department.Compliance, response.ActiveDepartment);
        Assert.True(response.HandoffOccurred);
        Assert.NotEmpty(response.Citations);
        Assert.All(response.Citations, c => Assert.StartsWith("compliance-", c.DocumentId));

        var audits = await host.GetHandoffsAsync(sessionId);
        Assert.Equal(
            [(Department.Coordinator, Department.Billing), (Department.Billing, Department.Coordinator), (Department.Coordinator, Department.Compliance)],
            audits.Select(a => (a.From, a.To)).ToArray());
    }
}
