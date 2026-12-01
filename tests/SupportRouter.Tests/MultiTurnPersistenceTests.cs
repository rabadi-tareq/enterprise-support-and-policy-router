using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SupportRouter.Contracts;
using SupportRouter.Persistence;
using SupportRouter.Tests.Infrastructure;

namespace SupportRouter.Tests;

/// <summary>T2.3 - conversation state and the active department survive across requests (fresh DI scope per turn).</summary>
public sealed class MultiTurnPersistenceTests
{
    [Fact]
    public async Task Active_department_and_conversation_survive_across_scopes()
    {
        await using var host = await SupportTestHost.CreateAsync();
        var sessionId = await host.CreateSessionAsync("user-1");

        var turn1 = await host.SendAsync(sessionId, "user-1", "I was charged twice on my invoice");
        Assert.Equal(Department.Billing, turn1.ActiveDepartment);
        Assert.True(turn1.HandoffOccurred);

        // Turn 2 runs in a brand-new DI scope; the only shared state is the database.
        var turn2 = await host.SendAsync(sessionId, "user-1", "And how do refunds and credits work?");

        Assert.Equal(Department.Billing, turn2.ActiveDepartment);
        Assert.False(turn2.HandoffOccurred);
        Assert.NotEmpty(turn2.Citations);

        // The billing agent saw turn 1 when answering turn 2.
        var lastBillingCall = host.Chat.Calls.Last(c => c.Role == nameof(Department.Billing));
        Assert.Contains("I was charged twice on my invoice", lastBillingCall.Transcript);
        Assert.Contains("And how do refunds and credits work?", lastBillingCall.Transcript);

        var audits = await host.GetHandoffsAsync(sessionId);
        Assert.Single(audits);
    }

    [Fact]
    public async Task History_returns_readable_turns_without_handoff_plumbing()
    {
        await using var host = await SupportTestHost.CreateAsync();
        var sessionId = await host.CreateSessionAsync("user-1");
        await host.SendAsync(sessionId, "user-1", "I was charged twice on my invoice");
        await host.SendAsync(sessionId, "user-1", "How do refunds work?");

        await using var scope = host.Services.CreateAsyncScope();
        var history = await scope.ServiceProvider
            .GetRequiredService<ISupportConversationService>()
            .GetHistoryAsync(sessionId, "user-1", CancellationToken.None);

        Assert.Equal(Department.Billing, history.ActiveDepartment);
        Assert.Equal(["user", "assistant", "user", "assistant"], history.Turns.Select(t => t.Role));
        Assert.Single(history.Handoffs);
    }

    [Fact]
    public async Task Store_round_trips_serialized_state_across_database_contexts()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SupportDbContext>().UseSqlite(connection).Options;

        string sessionId;
        await using (var db = new SupportDbContext(options))
        {
            await db.Database.EnsureCreatedAsync();
            var store = new EfThreadPersistenceStore(db, TimeProvider.System);
            sessionId = (await store.CreateSessionAsync("user-1", CancellationToken.None)).SessionId;
            await store.SaveSerializedThreadAsync(sessionId, "user-1", Department.Technical, """[{"role":"user"}]""", CancellationToken.None);
            await store.RecordHandoffAsync(sessionId, Department.Coordinator, Department.Technical, "api errors", CancellationToken.None);
        }

        await using (var db = new SupportDbContext(options))
        {
            var store = new EfThreadPersistenceStore(db, TimeProvider.System);
            var session = await store.GetSessionAsync(sessionId, CancellationToken.None);

            Assert.Equal(Department.Technical, session!.ActiveDepartment);
            Assert.Equal("""[{"role":"user"}]""", await store.LoadSerializedThreadAsync(sessionId, CancellationToken.None));
            Assert.Single(await store.GetHandoffsAsync(sessionId, CancellationToken.None));
        }
    }

    [Fact]
    public async Task Concurrent_writers_get_an_optimistic_concurrency_conflict()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SupportDbContext>().UseSqlite(connection).Options;

        await using var first = new SupportDbContext(options);
        await using var second = new SupportDbContext(options);
        await first.Database.EnsureCreatedAsync();

        var firstStore = new EfThreadPersistenceStore(first, TimeProvider.System);
        var secondStore = new EfThreadPersistenceStore(second, TimeProvider.System);
        var sessionId = (await firstStore.CreateSessionAsync("user-1", CancellationToken.None)).SessionId;

        // Both contexts track the same row version; the first save wins, the second must fail.
        _ = await first.Sessions.SingleAsync(s => s.SessionId == sessionId);
        _ = await second.Sessions.SingleAsync(s => s.SessionId == sessionId);

        await firstStore.SaveSerializedThreadAsync(sessionId, "user-1", Department.Billing, "[]", CancellationToken.None);

        await Assert.ThrowsAsync<SessionConflictException>(() =>
            secondStore.SaveSerializedThreadAsync(sessionId, "user-1", Department.Compliance, "[]", CancellationToken.None));
    }
}
