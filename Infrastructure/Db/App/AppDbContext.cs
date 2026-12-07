using Infrastructure.Db.App.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Db.App;

public partial class AppDbContext : IdentityDbContext<UserEntity, IdentityRole<Guid>, Guid>
{
    private const string AppSchema = "app";
    private const string IdentitySchema = "identity";

    public AppDbContext()
    {
    }

    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<ClientEntity> Clients => Set<ClientEntity>();
    public DbSet<TaxReportEntity> TaxReports => Set<TaxReportEntity>();
    public DbSet<OpenPositionLotEntity> OpenPositionLots => Set<OpenPositionLotEntity>();
    public DbSet<FxRateEntity> FxRates => Set<FxRateEntity>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        SetSchemasToTables(builder);
        SetAllToSnakeCase(builder);
        ConfigureEntities(builder);
        SetFilters(builder);
    }
}
