using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SupportRouter.Contracts;
using SupportRouter.Knowledge;

namespace SupportRouter.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    /// <summary>
    /// Registers the EF Core backed stores. The host registers <see cref="SupportDbContext"/> itself so it can pick the provider.
    /// </summary>
    public static IServiceCollection AddSupportPersistence(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<EfThreadPersistenceStore>();
        services.AddScoped<IThreadPersistenceStore>(sp => sp.GetRequiredService<EfThreadPersistenceStore>());
        services.AddScoped<ISessionRepository>(sp => sp.GetRequiredService<EfThreadPersistenceStore>());
        services.AddScoped<IChunkEmbeddingStore, EfChunkEmbeddingStore>();
        return services;
    }

    /// <summary>Applies migrations on relational SQL Server; other providers (e.g. SQLite dev mode) create the schema directly.</summary>
    public static async Task InitializeSupportDatabaseAsync(this SupportDbContext db, CancellationToken ct = default)
    {
        if (db.Database.IsSqlServer())
        {
            await db.Database.MigrateAsync(ct);
        }
        else
        {
            await db.Database.EnsureCreatedAsync(ct);
        }
    }
}
