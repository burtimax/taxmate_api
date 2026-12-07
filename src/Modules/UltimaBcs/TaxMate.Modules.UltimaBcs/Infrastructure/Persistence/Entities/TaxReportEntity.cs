using Microsoft.EntityFrameworkCore;
using TaxMate.Modules.UltimaBcs.Domain;

namespace TaxMate.Modules.UltimaBcs.Infrastructure.Persistence.Entities;

public enum TaxReportStatus
{
    Draft = 0,
    Ready = 1,
    Exported = 2
}

/// <summary>
/// Налоговый отчёт за календарный год. Хранится только последний снимок.
/// </summary>
public class TaxReportEntity : ModuleBaseEntity
{
    [Comment("Клиент (без FK на Platform). Null — отчёт ещё не привязан.")]
    public Guid? ClientId { get; set; }

    [Comment("Налоговый год.")]
    public int TaxYear { get; set; }

    [Comment("Начало периода.")]
    public DateOnly PeriodFrom { get; set; }

    [Comment("Конец периода.")]
    public DateOnly PeriodTo { get; set; }

    [Comment("Тип отчёта (ultima-bcs).")]
    public string ReportType { get; set; } = ReportTypeIds.UltimaBcs;

    [Comment("Имя исходного PDF.")]
    public string? SourceFileName { get; set; }

    [Comment("Брокер.")]
    public string? BrokerName { get; set; }

    [Comment("Договор из выписки.")]
    public string? Agreement { get; set; }

    [Comment("Статус отчёта.")]
    public TaxReportStatus Status { get; set; } = TaxReportStatus.Draft;

    [Comment("Последний снимок расчёта (JSON).")]
    public string? CalculationJson { get; set; }

    [Comment("Ручные расходы (JSON).")]
    public string? ManualExpensesJson { get; set; }

    [Comment("Распарсенный документ (JSON).")]
    public string? DocumentJson { get; set; }

    [Comment("Идентификатор рабочей сессии (кэш).")]
    public string? SessionId { get; set; }
}
