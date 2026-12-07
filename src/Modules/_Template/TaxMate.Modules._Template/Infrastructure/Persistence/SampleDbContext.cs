using Microsoft.EntityFrameworkCore;
using TaxMate.Shared.Extensions;

namespace TaxMate.Modules._Template.Infrastructure.Persistence;

/// <summary>
/// Контекст модуля. Все таблицы лежат в собственной схеме <see cref="Schema"/>.
/// TODO: при копировании шаблона переименуйте в {Name}DbContext и смените схему.
/// </summary>
public class SampleDbContext : DbContext
{
    public const string Schema = "sample_report";
    public const string MigrationsHistoryTable = "__EFMigrationsHistory";

    public SampleDbContext(DbContextOptions<SampleDbContext> options) : base(options)
    {
    }

    public DbSet<SampleReportEntity> Reports => Set<SampleReportEntity>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.HasDefaultSchema(Schema);

        builder.Entity<SampleReportEntity>(e =>
        {
            e.ToTable("reports", Schema);
            e.HasKey(x => x.Id).HasName("pk_reports");

            e.Property(x => x.SourceFileName).HasMaxLength(512);
            e.Property(x => x.Agreement).HasMaxLength(256);
            e.Property(x => x.DocumentJson).HasColumnType("jsonb");

            // ClientId — просто Guid, без FK на Platform.
            e.HasIndex(x => x.ClientId).HasDatabaseName("ix_reports_client_id");

            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        SetColumnsToSnakeCase(builder);
    }

    private static void SetColumnsToSnakeCase(ModelBuilder builder)
    {
        foreach (var entityType in builder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
                property.SetColumnName(property.Name.ToSnakeCase());
        }
    }
}
