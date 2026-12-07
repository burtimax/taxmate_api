using System.Linq.Expressions;
using Infrastructure.Db.App.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;
using Shared.Extensions;

namespace Infrastructure.Db.App;

public partial class AppDbContext
{
    /// <summary>
    /// Таблицы, свойства, ключи, внеш. ключи, индексы переводит в snake_case.
    /// </summary>
    protected void SetAllToSnakeCase(ModelBuilder builder)
    {
        foreach (var entityType in builder.Model.GetEntityTypes())
        {
            var tableName = entityType.GetTableName();
            if (!string.IsNullOrEmpty(tableName))
                entityType.SetTableName(tableName.ToSnakeCase());

            foreach (var property in entityType.GetProperties())
            {
                var schema = entityType.GetSchema();
                var storeTable = entityType.GetTableName();
                if (string.IsNullOrEmpty(storeTable)) continue;
                var storeObjectIdentifier = StoreObjectIdentifier.Table(storeTable, schema);
                var columnName = property.GetColumnName(storeObjectIdentifier);
                if (!string.IsNullOrEmpty(columnName))
                    property.SetColumnName(columnName.ToSnakeCase());
            }

            foreach (var key in entityType.GetKeys())
            {
                var name = key.GetName();
                if (!string.IsNullOrEmpty(name))
                    key.SetName(name.ToSnakeCase());
            }

            foreach (var key in entityType.GetForeignKeys())
            {
                var name = key.GetConstraintName();
                if (!string.IsNullOrEmpty(name))
                    key.SetConstraintName(name.ToSnakeCase());
            }

            foreach (var index in entityType.GetIndexes())
            {
                var name = index.GetDatabaseName();
                if (!string.IsNullOrEmpty(name))
                    index.SetDatabaseName(name.ToSnakeCase());
            }
        }
    }

    /// <summary>
    /// Задать наименование таблиц и схемы для таблиц.
    /// </summary>
    private void SetSchemasToTables(ModelBuilder builder)
    {
        builder.Entity<UserEntity>().ToTable("users", IdentitySchema);
        builder.Entity<IdentityRole<Guid>>().ToTable("roles", IdentitySchema);
        builder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles", IdentitySchema);
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims", IdentitySchema);
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins", IdentitySchema);
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens", IdentitySchema);
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims", IdentitySchema);

        builder.Entity<ClientEntity>().ToTable("clients", AppSchema);
        builder.Entity<TaxReportEntity>().ToTable("tax_reports", AppSchema);
        builder.Entity<OpenPositionLotEntity>().ToTable("open_position_lots", AppSchema);
        builder.Entity<FxRateEntity>().ToTable("fx_rates", AppSchema);
    }

    /// <summary>
    /// Настройка фильтров запросов.
    /// </summary>
    public static void SetFilters(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserEntity>()
            .HasQueryFilter(e => e.DeletedAt == null);

        var entities = modelBuilder.Model
            .GetEntityTypes()
            .Where(e => e.ClrType.BaseType == typeof(BaseEntity))
            .Select(e => e.ClrType);

        Expression<Func<BaseEntity, bool>> expression = del => del.DeletedAt == null;

        foreach (var e in entities)
        {
            var p = Expression.Parameter(e);
            var body = ReplacingExpressionVisitor.Replace(expression.Parameters.Single(), p, expression.Body);
            modelBuilder.Entity(e).HasQueryFilter(Expression.Lambda(body, p));
        }
    }

    public static void ConfigureEntities(ModelBuilder builder)
    {
        builder.Entity<UserEntity>()
            .HasIndex(u => u.NormalizedEmail)
            .IsUnique()
            .HasFilter("deleted_at IS NULL")
            .HasDatabaseName("ix_users_normalized_email");

        ConfigureAuditNavigations<ClientEntity>(builder);
        ConfigureAuditNavigations<TaxReportEntity>(builder);
        ConfigureAuditNavigations<OpenPositionLotEntity>(builder);
        ConfigureAuditNavigations<FxRateEntity>(builder);

        builder.Entity<ClientEntity>(e =>
        {
            e.Property(x => x.FullName).HasMaxLength(512).IsRequired();
            e.Property(x => x.Inn).HasMaxLength(20);
            e.Property(x => x.AgreementNumber).HasMaxLength(128);
            e.Property(x => x.Phone).HasMaxLength(64);
            e.Property(x => x.Email).HasMaxLength(256);

            e.HasIndex(x => x.Inn)
                .IsUnique()
                .HasFilter("deleted_at IS NULL AND inn IS NOT NULL AND inn <> ''")
                .HasDatabaseName("ix_clients_inn");

            e.HasIndex(x => x.AgreementNumber)
                .IsUnique()
                .HasFilter("deleted_at IS NULL AND agreement_number IS NOT NULL AND agreement_number <> ''")
                .HasDatabaseName("ix_clients_agreement_number");

            e.HasIndex(x => x.Phone)
                .HasFilter("deleted_at IS NULL AND phone IS NOT NULL AND phone <> ''")
                .HasDatabaseName("ix_clients_phone");

            e.HasIndex(x => x.FullName)
                .HasDatabaseName("ix_clients_full_name");

            e.HasMany(x => x.Reports)
                .WithOne(x => x.Client!)
                .HasForeignKey(x => x.ClientId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasMany(x => x.OpenLots)
                .WithOne(x => x.Client!)
                .HasForeignKey(x => x.ClientId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TaxReportEntity>(e =>
        {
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
        });

        builder.Entity<OpenPositionLotEntity>(e =>
        {
            e.Property(x => x.InstrumentKey).HasMaxLength(32).IsRequired();
            e.Property(x => x.Ticker).HasMaxLength(128);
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

            e.HasIndex(x => new { x.ClientId, x.InstrumentKey })
                .HasFilter("deleted_at IS NULL AND quantity_remaining > 0")
                .HasDatabaseName("ix_open_lots_client_instrument");

            e.HasOne(x => x.SourceReport)
                .WithMany()
                .HasForeignKey(x => x.SourceReportId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<FxRateEntity>(e =>
        {
            e.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            e.Property(x => x.Rate).HasPrecision(18, 6);

            e.HasIndex(x => new { x.Currency, x.RateDate })
                .IsUnique()
                .HasFilter("deleted_at IS NULL")
                .HasDatabaseName("ix_fx_rates_currency_date");
        });
    }

    private static void ConfigureAuditNavigations<TEntity>(ModelBuilder builder) where TEntity : BaseEntity
    {
        builder.Entity<TEntity>()
            .HasOne(x => x.CreatedBy)
            .WithMany()
            .HasForeignKey(x => x.CreatedById)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Entity<TEntity>()
            .HasOne(x => x.UpdatedBy)
            .WithMany()
            .HasForeignKey(x => x.UpdatedById)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Entity<TEntity>()
            .HasOne(x => x.DeletedBy)
            .WithMany()
            .HasForeignKey(x => x.DeletedById)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
