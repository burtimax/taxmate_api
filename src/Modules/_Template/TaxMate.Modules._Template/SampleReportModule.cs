using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TaxMate.Core.Modules;
using TaxMate.Modules._Template.Application;
using TaxMate.Modules._Template.Domain;
using TaxMate.Modules._Template.Infrastructure;
using TaxMate.Modules._Template.Infrastructure.Persistence;

namespace TaxMate.Modules._Template;

/// <summary>
/// Шаблон вертикального модуля отчёта. НЕ регистрируется в Host — см. README.md.
/// От host/Platform требуются: IClientStore, IReportCatalogWriter (и опционально ICurrentUserAccessor).
/// </summary>
public sealed class SampleReportModule : IReportModule
{
    private const string DefaultConnection =
        "Host=127.0.0.1;Port=5432;Database=taxmate_db;Username=postgres;Password=postgres;Include Error Detail=true";

    public string ReportTypeId => ReportTypeIds.SampleReport;

    public string DisplayName => "Sample report (template)";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        // Идемпотентность: модуль можно подключить и через AddSampleReportModule, и через host-цикл по IReportModule.
        if (services.Any(d => d.ServiceType == typeof(SampleReportModuleMarker)))
            return;
        services.AddSingleton<SampleReportModuleMarker>();

        var connectionString = ResolveConnectionString(configuration);

        services.AddDbContext<SampleDbContext>(options =>
        {
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable(SampleDbContext.MigrationsHistoryTable, SampleDbContext.Schema));
        });

        services.TryAddSingleton<ISampleReportParser, SampleReportParser>();
        services.TryAddScoped<SampleReportService>();

        // TODO: для налоговых отчётов зарегистрируйте сервисы TaxKit (и добавьте ссылку на TaxMate.TaxKit.csproj).
    }

    public Task MigrateAsync(IServiceProvider services, CancellationToken ct = default)
    {
        // TODO: после создания миграций (dotnet ef migrations add Init) замените тело на:
        //
        // await using var scope = services.CreateAsyncScope();
        // var db = scope.ServiceProvider.GetRequiredService<SampleDbContext>();
        // await db.Database.ExecuteSqlRawAsync($"CREATE SCHEMA IF NOT EXISTS {SampleDbContext.Schema}", ct);
        // await db.Database.MigrateAsync(ct);
        //
        // (не используйте EnsureCreated — схема модуля должна версионироваться миграциями).
        return Task.CompletedTask;
    }

    internal static string ResolveConnectionString(IConfiguration configuration)
    {
        var value = configuration["Database:AppDbConnection"];
        return string.IsNullOrWhiteSpace(value) ? DefaultConnection : value;
    }

    private sealed class SampleReportModuleMarker;
}

public static class SampleReportModuleExtensions
{
    /// <summary>
    /// Регистрирует модуль: парсер, сервис, <see cref="SampleDbContext"/> и <see cref="IReportModule"/>.
    /// Строка подключения — <c>Database:AppDbConnection</c>.
    /// </summary>
    public static IServiceCollection AddSampleReportModule(this IServiceCollection services, IConfiguration configuration)
    {
        var module = new SampleReportModule();
        module.AddServices(services, configuration);
        services.AddSingleton<IReportModule>(module);
        return services;
    }
}
