using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace TaxMate.Modules.Platform.Infrastructure.Persistence;

/// <summary>
/// Применение миграций Platform с поддержкой «унаследованных» БД, созданных старым AppDbContext
/// (миграции InitTaxMateDb / AddFxRates, в app уже есть clients/fx_rates/tax_reports, в identity — Identity).
/// </summary>
public static class PlatformMigrationBaseline
{
    /// <summary>Id начальной миграции Platform (см. 20261207210000_InitPlatform.cs).</summary>
    public const string InitMigrationId = "20261207210000_InitPlatform";

    // Произвольный, но стабильный ключ advisory-lock, чтобы параллельные инстансы не делали baseline одновременно.
    private const long BaselineLockKey = 0x5441584D41544501; // "TAXMATE\x01"

    /// <summary>
    /// 1. Если таблица app.clients уже существует, а в __EFMigrationsHistory нет ни одной миграции Platform —
    ///    помечаем InitPlatform применённой БЕЗ выполнения (baseline) и досоздаём report_catalog / fx_rates raw SQL.
    /// 2. В любом случае затем вызываем Migrate() — применятся только ещё не применённые миграции Platform
    ///    (для чистой БД это InitPlatform целиком).
    /// </summary>
    public static async Task EnsureMigratedAsync(PlatformDbContext db, CancellationToken ct = default)
    {
        if (await NeedsBaselineAsync(db, ct))
            await BaselineAsync(db, ct);

        await db.Database.MigrateAsync(ct);
    }

    /// <summary>
    /// true, если схема уже создана старым контекстом, а история миграций Platform пуста.
    /// </summary>
    public static async Task<bool> NeedsBaselineAsync(PlatformDbContext db, CancellationToken ct = default)
    {
        if (!await TableExistsAsync(db, "app.clients", ct))
            return false;

        return !await HasPlatformMigrationsAppliedAsync(db, ct);
    }

    /// <summary>
    /// Создать report_catalog (идемпотентно). Структура и индексы совпадают с миграцией InitPlatform.
    /// </summary>
    public static Task EnsureCatalogAsync(PlatformDbContext db, CancellationToken ct = default)
        => db.Database.ExecuteSqlRawAsync(CreateCatalogSql, ct);

    /// <summary>
    /// Создать fx_rates (идемпотентно) — на случай, если старая БД остановилась на InitTaxMateDb.
    /// </summary>
    public static Task EnsureFxRatesAsync(PlatformDbContext db, CancellationToken ct = default)
        => db.Database.ExecuteSqlRawAsync(CreateFxRatesSql, ct);

    private static async Task BaselineAsync(PlatformDbContext db, CancellationToken ct)
    {
        var migrations = db.Database.GetMigrations().ToList();
        if (!migrations.Contains(InitMigrationId))
            throw new InvalidOperationException(
                $"Миграция {InitMigrationId} не найдена в сборке Platform — baseline невозможен.");

        var history = db.GetService<IHistoryRepository>();

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        await db.Database.ExecuteSqlRawAsync($"SELECT pg_advisory_xact_lock({BaselineLockKey})", ct);

        // Пока ждали lock, другой инстанс мог уже выполнить baseline.
        if (await HasPlatformMigrationsAppliedAsync(db, ct))
        {
            await tx.CommitAsync(ct);
            return;
        }

        if (!await history.ExistsAsync(ct))
            await db.Database.ExecuteSqlRawAsync(history.GetCreateIfNotExistsScript(), ct);

        await EnsureFxRatesAsync(db, ct);
        await EnsureCatalogAsync(db, ct);

        // Только InitPlatform: последующие миграции Platform (если появятся) применит Migrate().
        await db.Database.ExecuteSqlRawAsync(
            history.GetInsertScript(new HistoryRow(InitMigrationId, GetProductVersion())),
            ct);

        await tx.CommitAsync(ct);
    }

    private static async Task<bool> HasPlatformMigrationsAppliedAsync(PlatformDbContext db, CancellationToken ct)
    {
        var history = db.GetService<IHistoryRepository>();
        if (!await history.ExistsAsync(ct))
            return false;

        var platformIds = db.Database.GetMigrations().ToHashSet(StringComparer.Ordinal);
        var applied = await history.GetAppliedMigrationsAsync(ct);
        return applied.Any(r => platformIds.Contains(r.MigrationId));
    }

    private static async Task<bool> TableExistsAsync(PlatformDbContext db, string qualifiedName, CancellationToken ct)
    {
        var sql = $"SELECT to_regclass('{qualifiedName}') IS NOT NULL AS \"Value\"";
        var result = await db.Database.SqlQueryRaw<bool>(sql).ToListAsync(ct);
        return result.Count > 0 && result[0];
    }

    private static string GetProductVersion()
    {
        var version = typeof(DbContext).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(version))
            return "9.0.4";

        var plus = version.IndexOf('+');
        return plus >= 0 ? version[..plus] : version;
    }

    private const string CreateCatalogSql = """
        CREATE SCHEMA IF NOT EXISTS app;

        CREATE TABLE IF NOT EXISTS app.report_catalog (
            id uuid NOT NULL,
            client_id uuid NOT NULL,
            report_type_id character varying(64) NOT NULL,
            module_report_id uuid NOT NULL,
            tax_year integer NULL,
            period_from date NULL,
            period_to date NULL,
            title character varying(512) NULL,
            status character varying(32) NOT NULL,
            source_file_name character varying(512) NULL,
            agreement character varying(256) NULL,
            created_at timestamp with time zone NOT NULL,
            created_by_id uuid NULL,
            updated_at timestamp with time zone NULL,
            updated_by_id uuid NULL,
            deleted_at timestamp with time zone NULL,
            deleted_by_id uuid NULL,
            CONSTRAINT pk_report_catalog PRIMARY KEY (id)
        );

        CREATE INDEX IF NOT EXISTS ix_report_catalog_client_id
            ON app.report_catalog (client_id);

        CREATE UNIQUE INDEX IF NOT EXISTS ix_report_catalog_type_module_report
            ON app.report_catalog (report_type_id, module_report_id)
            WHERE deleted_at IS NULL;
        """;

    private const string CreateFxRatesSql = """
        CREATE SCHEMA IF NOT EXISTS app;

        CREATE TABLE IF NOT EXISTS app.fx_rates (
            id uuid NOT NULL,
            currency character varying(3) NOT NULL,
            rate_date date NOT NULL,
            rate numeric(18,6) NOT NULL,
            is_official boolean NOT NULL,
            created_at timestamp with time zone NOT NULL,
            created_by_id uuid NULL,
            updated_at timestamp with time zone NULL,
            updated_by_id uuid NULL,
            deleted_at timestamp with time zone NULL,
            deleted_by_id uuid NULL,
            CONSTRAINT pk_fx_rates PRIMARY KEY (id)
        );

        CREATE UNIQUE INDEX IF NOT EXISTS ix_fx_rates_currency_date
            ON app.fx_rates (currency, rate_date)
            WHERE deleted_at IS NULL;
        """;
}
