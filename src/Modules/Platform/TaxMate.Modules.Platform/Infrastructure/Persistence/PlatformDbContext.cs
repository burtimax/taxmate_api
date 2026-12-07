using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TaxMate.Modules.Platform.Infrastructure.Persistence.Entities;

namespace TaxMate.Modules.Platform.Infrastructure.Persistence;

/// <summary>
/// Контекст платформы: клиенты, курсы валют, каталог отчётов, Identity.
/// Схемы: app + identity (те же, что у прежнего AppDbContext).
/// </summary>
public partial class PlatformDbContext : IdentityDbContext<UserEntity, IdentityRole<Guid>, Guid>
{
    public const string AppSchema = "app";
    public const string IdentitySchema = "identity";

    public PlatformDbContext()
    {
    }

    public PlatformDbContext(DbContextOptions<PlatformDbContext> options) : base(options)
    {
    }

    public DbSet<ClientEntity> Clients => Set<ClientEntity>();
    public DbSet<ClientIdentifierEntity> ClientIdentifiers => Set<ClientIdentifierEntity>();
    public DbSet<FxRateEntity> FxRates => Set<FxRateEntity>();
    public DbSet<ReportCatalogEntity> ReportCatalogEntries => Set<ReportCatalogEntity>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        SetSchemasToTables(builder);
        SetAllToSnakeCase(builder);
        ConfigureEntities(builder);
        SetFilters(builder);
    }
}
