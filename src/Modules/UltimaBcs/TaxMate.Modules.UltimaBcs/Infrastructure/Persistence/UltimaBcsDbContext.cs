using Microsoft.EntityFrameworkCore;
using TaxMate.Modules.UltimaBcs.Infrastructure.Persistence.Entities;
using TaxMate.Shared.Extensions;

namespace TaxMate.Modules.UltimaBcs.Infrastructure.Persistence;

/// <summary>
/// Контекст модуля Ultima / BCS. Все таблицы лежат в схеме <see cref="Schema"/>.
/// </summary>
public class UltimaBcsDbContext : DbContext
{
    public const string Schema = "ultima_bcs";
    public const string MigrationsHistoryTable = "__EFMigrationsHistory";

    public UltimaBcsDbContext(DbContextOptions<UltimaBcsDbContext> options) : base(options)
    {
    }

    public DbSet<TaxReportEntity> TaxReports => Set<TaxReportEntity>();
    public DbSet<OpenPositionLotEntity> OpenPositionLots => Set<OpenPositionLotEntity>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.HasDefaultSchema(Schema);

        builder.Entity<TaxReportEntity>(e =>
        {
            e.ToTable("tax_reports", Schema);
            e.HasKey(x => x.Id).HasName("pk_tax_reports");

            e.Property(x => x.ReportType).HasMaxLength(64).IsRequired();
            e.Property(x => x.SourceFileName).HasMaxLength(512);
            e.Property(x => x.BrokerName).HasMaxLength(256);
            e.Property(x => x.Agreement).HasMaxLength(256);
            e.Property(x => x.SessionId).HasMaxLength(64);
            e.Property(x => x.CalculationJson).HasColumnType("jsonb");
            e.Property(x => x.ManualExpensesJson).HasColumnType("jsonb");
            e.Property(x => x.DocumentJson).HasColumnType("jsonb");

            e.HasIndex(x => new { x.ClientId, x.TaxYear, x.ReportType })
                .IsUnique()
                .HasFilter("deleted_at IS NULL")
                .HasDatabaseName("ix_tax_reports_client_year_type");

            e.HasQueryFilter(x => x.DeletedAt == null);
        });

        builder.Entity<OpenPositionLotEntity>(e =>
        {
            e.ToTable("open_position_lots", Schema);
            e.HasKey(x => x.Id).HasName("pk_open_position_lots");

            e.Property(x => x.InstrumentKey).HasMaxLength(32).IsRequired();
            e.Property(x => x.TradeId).HasMaxLength(64);
            e.Property(x => x.Ticker).HasMaxLength(512);
            e.Property(x => x.AssetKind).HasMaxLength(32).IsRequired();
            e.Property(x => x.Currency).HasMaxLength(8).IsRequired();
            e.Property(x => x.TaxCodeHint).HasMaxLength(16);
            e.Property(x => x.Venue).HasMaxLength(64);
            e.Property(x => x.QuantityRemaining).HasPrecision(18, 8);
            e.Property(x => x.QuantityOriginal).HasPrecision(18, 8);
            e.Property(x => x.PurchaseCostFx).HasPrecision(18, 8);
            e.Property(x => x.PurchaseCostRub).HasPrecision(18, 4);
            e.Property(x => x.CommissionFx).HasPrecision(18, 8);
            e.Property(x => x.CommissionRub).HasPrecision(18, 4);

            e.HasIndex(x => new { x.SourceReportId, x.InstrumentKey })
                .HasFilter("deleted_at IS NULL AND quantity_remaining > 0")
                .HasDatabaseName("ix_open_lots_report_instrument");

            e.HasOne(x => x.SourceReport)
                .WithMany()
                .HasForeignKey(x => x.SourceReportId)
                .IsRequired()
                .HasConstraintName("fk_open_position_lots_tax_reports_source_report_id")
                .OnDelete(DeleteBehavior.Cascade);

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
