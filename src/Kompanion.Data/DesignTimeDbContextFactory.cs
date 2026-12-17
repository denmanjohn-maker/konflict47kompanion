using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Kompanion.Data;

/// <summary>Lets <c>dotnet ef</c> create migrations without a database or the web app.</summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<KompanionDbContext>
{
    public KompanionDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<KompanionDbContext>().UseNpgsql("Host=localhost").Options);
}
