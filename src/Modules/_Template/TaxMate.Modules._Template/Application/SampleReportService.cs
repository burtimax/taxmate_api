using TaxMate.Core.Abstractions;
using TaxMate.Modules._Template.Domain;

namespace TaxMate.Modules._Template.Application;

/// <summary>
/// Оркестрация сценариев модуля: parse → сохранить в схему модуля → записать в общий каталог отчётов.
/// Зависимости от платформы — только через контракты TaxMate.Core:
/// <see cref="IClientStore"/> (поиск клиента по identifiers) и <see cref="IReportCatalogWriter"/> (запись в каталог).
/// </summary>
public sealed class SampleReportService
{
    private readonly ISampleReportParser _parser;
    private readonly IClientStore _clients;
    private readonly IReportCatalogWriter _catalog;

    public SampleReportService(
        ISampleReportParser parser,
        IClientStore clients,
        IReportCatalogWriter catalog)
    {
        _parser = parser;
        _clients = clients;
        _catalog = catalog;
    }

    /// <summary>
    /// Заглушка сценария парсинга.
    /// TODO:
    /// 1. Проверить _parser.CanParse(...).
    /// 2. Вызвать _parser.Parse(...).
    /// 3. Найти клиента через _clients.FindByIdentifierAsync(...) — ClientId хранится как Guid? без FK.
    /// 4. Сохранить отчёт в SampleDbContext (схема sample_report), при отсутствии клиента — ClientId = null.
    /// 5. Вызвать RegisterInCatalogAsync(...).
    /// </summary>
    public Task<SampleReportDocument> ParseAsync(Stream content, string? fileName, CancellationToken ct = default)
    {
        if (!_parser.CanParse(content, fileName))
            throw new NotSupportedException("Файл не подходит под формат отчёта sample-report. TODO: реализуйте парсер.");

        return Task.FromResult(_parser.Parse(content, fileName));
    }

    /// <summary>Ищет клиента по agreement_number; не создаёт автоматически.</summary>
    public async Task<Guid?> ResolveClientIdAsync(
        string? agreementNumber,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(agreementNumber))
            return null;

        var client = await _clients.FindByIdentifierAsync(
            ClientIdentifierTypes.AgreementNumber,
            agreementNumber.Trim(),
            ct);
        return client?.Id;
    }

    /// <summary>Регистрирует (upsert) отчёт модуля в общем каталоге.</summary>
    public Task RegisterInCatalogAsync(
        Guid? clientId,
        Guid moduleReportId,
        SampleReportDocument document,
        CancellationToken ct = default)
    {
        return _catalog.UpsertAsync(new ReportCatalogUpsert
        {
            ClientId = clientId,
            ReportTypeId = ReportTypeIds.SampleReport,
            ModuleReportId = moduleReportId,
            TaxYear = document.TaxYear,
            PeriodFrom = document.PeriodFrom,
            PeriodTo = document.PeriodTo,
            Title = document.SourceFileName,
            SourceFileName = document.SourceFileName,
            Agreement = document.Agreement,
            Status = "Draft"
        }, ct);
    }
}
