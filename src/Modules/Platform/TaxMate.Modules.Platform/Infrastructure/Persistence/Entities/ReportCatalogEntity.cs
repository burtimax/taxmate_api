using Microsoft.EntityFrameworkCore;

namespace TaxMate.Modules.Platform.Infrastructure.Persistence.Entities;

/// <summary>
/// Запись единого каталога отчётов. Сами данные отчёта хранит модуль <see cref="ReportTypeId"/>,
/// здесь только витринные поля для общего списка. Внешних ключей нет (границы модулей).
/// </summary>
public class ReportCatalogEntity : BaseEntity
{
    [Comment("Клиент (ссылка на app.clients без FK). Null — отчёт ещё не привязан.")]
    public Guid? ClientId { get; set; }

    [Comment("Тип отчёта (идентификатор модуля), например ultima-bcs.")]
    public string ReportTypeId { get; set; } = "";

    [Comment("Идентификатор отчёта внутри модуля.")]
    public Guid ModuleReportId { get; set; }

    [Comment("Налоговый год.")]
    public int? TaxYear { get; set; }

    [Comment("Начало периода.")]
    public DateOnly? PeriodFrom { get; set; }

    [Comment("Конец периода.")]
    public DateOnly? PeriodTo { get; set; }

    [Comment("Заголовок для списка.")]
    public string? Title { get; set; }

    [Comment("Статус отчёта (Draft, Ready, Exported ...).")]
    public string Status { get; set; } = "Draft";

    [Comment("Имя исходного файла.")]
    public string? SourceFileName { get; set; }

    [Comment("Договор из выписки.")]
    public string? Agreement { get; set; }
}
