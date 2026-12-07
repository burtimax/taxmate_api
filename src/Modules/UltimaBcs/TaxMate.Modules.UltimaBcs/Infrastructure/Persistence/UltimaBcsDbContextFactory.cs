using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace TaxMate.Modules.UltimaBcs.Infrastructure.Persistence;

/// <summary>
/// Фабрика для dotnet ef (design-time).
/// </summary>
public sealed class UltimaBcsDbContextFactory : IDesignTimeDbContextFactory<UltimaBcsDbContext>
{
    public UltimaBcsDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("TAXMATE_DB_CONNECTION")
            ?? "Host=127.0.0.1;Port=5432;Database=taxmate_db;Username=postgres;Password=postgres;Include Error Detail=true";

        var optionsBuilder = new DbContextOptionsBuilder<UltimaBcsDbContext>();
        optionsBuilder.UseNpgsql(connectionString, npgsql =>
            npgsql.MigrationsHistoryTable(UltimaBcsDbContext.MigrationsHistoryTable, UltimaBcsDbContext.Schema));
        return new UltimaBcsDbContext(optionsBuilder.Options);
    }
}
