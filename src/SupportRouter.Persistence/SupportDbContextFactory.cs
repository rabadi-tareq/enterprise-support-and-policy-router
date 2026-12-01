using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SupportRouter.Persistence;

/// <summary>Used only by <c>dotnet ef</c> tooling; no database connection is made when scaffolding migrations.</summary>
public sealed class SupportDbContextFactory : IDesignTimeDbContextFactory<SupportDbContext>
{
    public SupportDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SupportDbContext>()
            .UseSqlServer("Server=(local);Database=SupportRouterDesignTime;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;

        return new SupportDbContext(options);
    }
}
