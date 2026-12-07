using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TaxMate.Core.Abstractions;
using TaxMate.Core.Modules;
using TaxMate.Modules.UltimaBcs.Application.Abstractions;
using TaxMate.Modules.UltimaBcs.Application.Services;
using TaxMate.Modules.UltimaBcs.Application.Tax;
using TaxMate.Modules.UltimaBcs.Domain;
using TaxMate.Modules.UltimaBcs.Infrastructure.Parsing;
using TaxMate.Modules.UltimaBcs.Infrastructure.Persistence;
using TaxMate.Modules.UltimaBcs.Infrastructure.Sessions;
using TaxMate.Shared.Configs;
using TaxMate.TaxKit.Export;

namespace TaxMate.Modules.UltimaBcs;

/// <summary>
/// Вертикальный модуль отчётов Ultima / BCS.
/// От host/Platform требуются: IFxRateService, IClientStore, IReportCatalogWriter
/// (и опционально ICurrentUserAccessor для аудит-полей).
/// </summary>
public sealed class UltimaBcsReportModule : IReportModule
{
    private const string DefaultConnection =
        "Host=127.0.0.1;Port=5432;Database=taxmate_db;Username=postgres;Password=postgres;Include Error Detail=true";

    public string ReportTypeId => ReportTypeIds.UltimaBcs;

    public string DisplayName => "Ultima / BCS";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        // Идемпотентность: модуль можно подключить и через AddUltimaBcsModule, и через host-цикл по IReportModule.
        if (services.Any(d => d.ServiceType == typeof(UltimaBcsModuleMarker)))
            return;
        services.AddSingleton<UltimaBcsModuleMarker>();

        var connectionString = ResolveConnectionString(configuration);

        services.AddMemoryCache();

        services.AddScoped<UltimaBcsAuditInterceptor>();
        services.AddDbContext<UltimaBcsDbContext>((sp, options) =>
        {
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable(UltimaBcsDbContext.MigrationsHistoryTable, UltimaBcsDbContext.Schema));
            options.AddInterceptors(sp.GetRequiredService<UltimaBcsAuditInterceptor>());
        });

        services.TryAddSingleton<IUltimaBcsReportParser, UltimaBcsReportParser>();
        services.TryAddSingleton<IReportSessionStore, MemoryReportSessionStore>();
        services.TryAddSingleton<UltimaBcsTaxCalculator>();

        services.TryAddScoped<ITaxReportStore, TaxReportStore>();
        services.TryAddScoped<IOpenPositionStore, OpenPositionStore>();
        services.TryAddScoped<UltimaBcsReportService>();
        services.AddScoped<IReportClientLinker, UltimaBcsReportClientLinker>();

        // Экспортёры живут в TaxKit; регистрируем на случай, если host не вызвал AddTaxKit().
        services.TryAddSingleton<IExplanationExcelExporter, ExplanationExcelExporter>();
        services.TryAddSingleton<IDeclarationDeExporter, DeclarationDeExporter>();
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<UltimaBcsDbContext>();

        // Таблица истории миграций лежит в схеме модуля — схема должна существовать до первой миграции.
        await db.Database.ExecuteSqlRawAsync($"CREATE SCHEMA IF NOT EXISTS {UltimaBcsDbContext.Schema}", ct);
        await db.Database.MigrateAsync(ct);

        await LegacyDataMigrator.RunAsync(db, ct);
    }

    internal static string ResolveConnectionString(IConfiguration configuration)
    {
        var fromSection = configuration.GetSection("Database").Get<DatabaseAppConfiguration>()?.AppDbConnection;
        if (!string.IsNullOrWhiteSpace(fromSection))
            return fromSection;

        var direct = configuration["Database:AppDbConnection"];
        return string.IsNullOrWhiteSpace(direct) ? DefaultConnection : direct;
    }

    private sealed class UltimaBcsModuleMarker;
}

public static class UltimaBcsModuleExtensions
{
    /// <summary>
    /// Регистрирует модуль Ultima / BCS: парсер, калькулятор, сервис, хранилища и <see cref="UltimaBcsDbContext"/>.
    /// Строка подключения — <c>Database:AppDbConnection</c> (как у Platform).
    /// </summary>
    public static IServiceCollection AddUltimaBcsModule(this IServiceCollection services, IConfiguration configuration)
    {
        var module = new UltimaBcsReportModule();
        module.AddServices(services, configuration);
        services.AddSingleton<IReportModule>(module);
        return services;
    }

    /// <summary>
    /// Применяет миграции схемы <c>ultima_bcs</c> и переносит данные из legacy-схемы <c>app</c>.
    /// </summary>
    public static Task MigrateUltimaBcsAsync(IServiceProvider sp, CancellationToken ct = default)
        => new UltimaBcsReportModule().MigrateAsync(sp, ct);
}
