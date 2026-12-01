using Microsoft.EntityFrameworkCore;

namespace SupportRouter.Persistence;

public sealed class SupportDbContext(DbContextOptions<SupportDbContext> options) : DbContext(options)
{
    public DbSet<AgentSessionEntity> Sessions => Set<AgentSessionEntity>();

    public DbSet<HandoffAuditEntity> HandoffAudits => Set<HandoffAuditEntity>();

    public DbSet<KnowledgeChunkEntity> KnowledgeChunks => Set<KnowledgeChunkEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AgentSessionEntity>(e =>
        {
            e.ToTable("AgentSessions");
            e.HasKey(x => x.SessionId);
            e.Property(x => x.SessionId).HasMaxLength(64);
            e.Property(x => x.UserId).HasMaxLength(128).IsRequired();
            e.Property(x => x.ActiveDepartment).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.SerializedThreadJson).IsRequired();

            if (Database.IsSqlServer())
            {
                e.Property(x => x.RowVersion).IsRowVersion();
            }
            else
            {
                // Providers without a native rowversion get an application-managed token (see SaveChanges overrides).
                e.Property(x => x.RowVersion).IsConcurrencyToken();
            }

            e.HasIndex(x => x.UserId);
            e.HasMany(x => x.Handoffs).WithOne().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<HandoffAuditEntity>(e =>
        {
            e.ToTable("HandoffAudits");
            e.HasKey(x => x.Id);
            e.Property(x => x.SessionId).HasMaxLength(64).IsRequired();
            e.Property(x => x.FromDepartment).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.ToDepartment).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
            e.HasIndex(x => x.SessionId);
        });

        modelBuilder.Entity<KnowledgeChunkEntity>(e =>
        {
            e.ToTable("KnowledgeChunks");
            e.HasKey(x => new { x.EmbeddingModelId, x.ChunkId });
            e.Property(x => x.EmbeddingModelId).HasMaxLength(128);
            e.Property(x => x.ChunkId).HasMaxLength(256);
            e.Property(x => x.Scope).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.DocumentId).HasMaxLength(256).IsRequired();
            e.Property(x => x.DocumentTitle).HasMaxLength(256).IsRequired();
            e.Property(x => x.Section).HasMaxLength(256).IsRequired();
            e.Property(x => x.Content).IsRequired();
            e.Property(x => x.ContentHash).HasMaxLength(64).IsRequired();
            e.Property(x => x.Embedding).IsRequired();
        });
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampManagedRowVersions();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampManagedRowVersions();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void StampManagedRowVersions()
    {
        if (Database.IsSqlServer())
        {
            return;
        }

        foreach (var entry in ChangeTracker.Entries<AgentSessionEntity>()
                     .Where(x => x.State is EntityState.Added or EntityState.Modified))
        {
            entry.Entity.RowVersion = Guid.NewGuid().ToByteArray();
        }
    }
}
