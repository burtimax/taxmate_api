using TaxMate.Modules._Template.Domain;

namespace TaxMate.Modules._Template.Application;

/// <summary>
/// Контракт парсера отчёта. Реализация лежит в Infrastructure.
/// </summary>
public interface ISampleReportParser
{
    /// <summary>Определяет, подходит ли файл под формат этого отчёта.</summary>
    bool CanParse(Stream content, string? fileName = null);

    /// <summary>Разбирает файл в доменный документ.</summary>
    SampleReportDocument Parse(Stream content, string? fileName = null);
}
