using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TaxMate.Core.Abstractions;
using TaxMate.Modules.Platform.Infrastructure.Auth;
using TaxMate.Modules.Platform.Infrastructure.Extensions;
using TaxMate.Modules.Platform.Infrastructure.Persistence;
using TaxMate.Modules.Platform.Infrastructure.Rates;
using TaxMate.Shared.Configs;

namespace TaxMate.Modules.Platform;

/// <summary>
/// Платформенный модуль: клиенты, курсы валют, каталог отчётов, Identity, общие эндпоинты.
/// Это НЕ отчёт — модуль не реализует IReportModule. AddTaxKit здесь не регистрируется.
/// </summary>
public static class PlatformModule
{
    /// <summary>Служебный идентификатор модуля (не тип отчёта).</summary>
    public const string ReportTypeId = "platform";

    private const string DefaultConnectionString =
        "Host=127.0.0.1;Port=5432;Database=taxmate_db;Username=postgres;Password=postgres;Include Error Detail=true";

    public static IServiceCollection AddPlatformModule(
        this IServiceCollection services,
        IConfiguration config,
        IHostEnvironment env)
    {
        var databaseConfig = new DatabaseAppConfiguration
        {
            AppDbConnection = config["Database:AppDbConnection"] ?? DefaultConnectionString
        };

        // Курсы валют (ЦБ РФ)
        services.AddMemoryCache();
        services.AddHttpClient<CbrFxRateClient>(client =>
            {
                client.Timeout = TimeSpan.FromMinutes(2);
            })
            .ConfigurePrimaryHttpMessageHandler(CbrFxRateClient.CreateHandler);
        services.AddScoped<IFxRateStore, FxRateStore>();
        services.AddScoped<IFxRateService, FxRateService>();

        services.Configure<AuthOptions>(config.GetSection(AuthOptions.SectionName));

        // Текущий пользователь + аудит
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUserAccessor, CurrentUserAccessor>();
        services.AddScoped<SetByUserIdInterceptor>();

        // Хранилища
        services.AddScoped<IClientStore, ClientStore>();
        services.AddScoped<ReportCatalogStore>();
        services.AddScoped<IReportCatalogWriter>(sp => sp.GetRequiredService<ReportCatalogStore>());
        services.AddScoped<IReportCatalogReader>(sp => sp.GetRequiredService<ReportCatalogStore>());

        // БД + Identity
        services.AddDbContext<PlatformDbContext>((serviceProvider, options) =>
        {
            options.UseNpgsql(databaseConfig.AppDbConnection);
            options.AddInterceptors(serviceProvider.GetRequiredService<SetByUserIdInterceptor>());
            if (env.IsDevelopment())
            {
                options.EnableSensitiveDataLogging();
                options.EnableDetailedErrors();
            }
        });
        services.AddPlatformIdentity();

        return services;
    }

    /// <summary>
    /// Применить миграции Platform (с baseline для БД, созданных старым AppDbContext).
    /// </summary>
    public static async Task MigrateAsync(IServiceProvider sp, CancellationToken ct = default)
    {
        await using var scope = sp.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        await PlatformMigrationBaseline.EnsureMigratedAsync(db, ct);

        // Идемпотентный backfill каталога из legacy app.tax_reports (если таблица ещё есть).
        var legacyExists = await db.Database
            .SqlQueryRaw<bool>(Data.LegacyReportTables.TaxReportsExistsSql)
            .SingleAsync(ct);
        if (legacyExists)
            await db.Database.ExecuteSqlRawAsync(Data.LegacyReportTables.BackfillReportCatalog, ct);
    }
}
