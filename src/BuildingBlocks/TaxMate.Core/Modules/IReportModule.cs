using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace TaxMate.Core.Modules;

/// <summary>
/// Контракт вертикального модуля отчёта. Host регистрирует модули и применяет их миграции.
/// </summary>
public interface IReportModule
{
    string ReportTypeId { get; }
    string DisplayName { get; }

    void AddServices(IServiceCollection services, IConfiguration configuration);

    Task MigrateAsync(IServiceProvider services, CancellationToken ct = default);
}
