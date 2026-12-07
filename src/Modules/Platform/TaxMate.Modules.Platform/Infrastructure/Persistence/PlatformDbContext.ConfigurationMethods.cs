using System.Linq.Expressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;
using TaxMate.Modules.Platform.Infrastructure.Persistence.Entities;
using TaxMate.Shared.Extensions;

namespace TaxMate.Modules.Platform.Infrastructure.Persistence;

public partial class PlatformDbContext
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
    private static void SetSchemasToTables(ModelBuilder builder)
    {
        builder.Entity<UserEntity>().ToTable("users", IdentitySchema);
        builder.Entity<IdentityRole<Guid>>().ToTable("roles", IdentitySchema);
        builder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles", IdentitySchema);
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims", IdentitySchema);
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins", IdentitySchema);
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens", IdentitySchema);
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims", IdentitySchema);

        builder.Entity<ClientEntity>().ToTable("clients", AppSchema);
        builder.Entity<ClientIdentifierEntity>().ToTable("client_identifiers", AppSchema);
        builder.Entity<FxRateEntity>().ToTable("fx_rates", AppSchema);
        builder.Entity<ReportCatalogEntity>().ToTable("report_catalog", AppSchema);
    }

    /// <summary>
    /// Настройка фильтров запросов (soft-delete).
    /// </summary>
    public static void SetFilters(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserEntity>()
            .HasQueryFilter(e => e.DeletedAt == null);

        var entities = modelBuilder.Model
            .GetEntityTypes()
            .Where(e => e.ClrType.BaseType == typeof(BaseEntity))
            .Select(e => e.ClrType)
            .ToList();

        Expression<Func<BaseEntity, bool>> expression = del => del.DeletedAt == null;

        foreach (var e in entities)
        {
            var p = Expression.Parameter(e);
            var body = ReplacingExpressionVisitor.Replace(expression.Parameters.Single(), p, expression.Body);
            modelBuilder.Entity(e).HasQueryFilter(Expression.Lambda(body, p));
        }
    }

    /// <summary>
    /// Индексы и ограничения. FK на UserEntity для аудит-полей намеренно НЕ создаются.
    /// </summary>
    public static void ConfigureEntities(ModelBuilder builder)
    {
        builder.Entity<UserEntity>()
            .HasIndex(u => u.NormalizedEmail)
            .IsUnique()
            .HasFilter("deleted_at IS NULL")
            .HasDatabaseName("ix_users_normalized_email");

        builder.Entity<ClientEntity>(e =>
        {
            e.Property(x => x.FullName).HasMaxLength(512).IsRequired();
            e.Property(x => x.Description).HasColumnType("text");

            e.HasIndex(x => x.FullName)
                .HasDatabaseName("ix_clients_full_name");

            e.HasMany(x => x.Identifiers)
                .WithOne(x => x.Client!)
                .HasForeignKey(x => x.ClientId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ClientIdentifierEntity>(e =>
        {
            e.Property(x => x.Type).HasMaxLength(64).IsRequired();
            e.Property(x => x.Value).HasMaxLength(256).IsRequired();

            e.HasIndex(x => x.ClientId)
                .HasDatabaseName("ix_client_identifiers_client_id");

            e.HasIndex(x => new { x.Type, x.Value })
                .IsUnique()
                .HasFilter("deleted_at IS NULL")
                .HasDatabaseName("ix_client_identifiers_type_value");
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

        builder.Entity<ReportCatalogEntity>(e =>
        {
            e.Property(x => x.ReportTypeId).HasMaxLength(64).IsRequired();
            e.Property(x => x.Title).HasMaxLength(512);
            e.Property(x => x.Status).HasMaxLength(32).IsRequired();
            e.Property(x => x.SourceFileName).HasMaxLength(512);
            e.Property(x => x.Agreement).HasMaxLength(256);

            e.HasIndex(x => new { x.ReportTypeId, x.ModuleReportId })
                .IsUnique()
                .HasFilter("deleted_at IS NULL")
                .HasDatabaseName("ix_report_catalog_type_module_report");

            e.HasIndex(x => x.ClientId)
                .HasDatabaseName("ix_report_catalog_client_id");
        });
    }
}
