using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace TaxMate.Modules.Platform.Infrastructure.Persistence;

/// <summary>
/// Design-time фабрика для `dotnet ef`.
/// </summary>
public class PlatformDbContextFactory : IDesignTimeDbContextFactory<PlatformDbContext>
{
    public PlatformDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<PlatformDbContext>();
        var connectionString =
            "Host=127.0.0.1;Port=5432;Database=taxmate_db;Username=postgres;Password=postgres;Include Error Detail=true";
        optionsBuilder.UseNpgsql(connectionString);
        return new PlatformDbContext(optionsBuilder.Options);
    }
}
