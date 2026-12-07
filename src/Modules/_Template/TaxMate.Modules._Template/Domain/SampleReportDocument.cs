namespace TaxMate.Modules._Template.Domain;

/// <summary>
/// Доменная модель распарсенного отчёта.
/// TODO: опишите реальную структуру (заголовок, период, строки/операции и т.д.).
/// Доменный слой не зависит от EF Core, FastEndpoints и инфраструктуры.
/// </summary>
public sealed class SampleReportDocument
{
    /// <summary>Имя исходного файла отчёта.</summary>
    public string? SourceFileName { get; set; }

    /// <summary>Налоговый год (если применимо).</summary>
    public int? TaxYear { get; set; }

    /// <summary>Начало периода отчёта.</summary>
    public DateOnly? PeriodFrom { get; set; }

    /// <summary>Конец периода отчёта.</summary>
    public DateOnly? PeriodTo { get; set; }

    /// <summary>Номер договора/счёта в отчёте.</summary>
    public string? Agreement { get; set; }

    // TODO: добавьте доменные коллекции (операции, позиции, итоги).
}
