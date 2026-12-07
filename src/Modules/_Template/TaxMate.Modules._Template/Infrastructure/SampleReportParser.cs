using TaxMate.Modules._Template.Application;
using TaxMate.Modules._Template.Domain;

namespace TaxMate.Modules._Template.Infrastructure;

/// <summary>
/// Заглушка парсера.
/// TODO: реализуйте определение формата (CanParse) и разбор файла (Parse).
/// </summary>
public sealed class SampleReportParser : ISampleReportParser
{
    public bool CanParse(Stream content, string? fileName = null)
    {
        // TODO: проверить сигнатуру/заголовки файла и вернуть true для поддерживаемого формата.
        return false;
    }

    public SampleReportDocument Parse(Stream content, string? fileName = null)
    {
        // TODO: реализовать разбор отчёта.
        throw new NotImplementedException("TODO: реализуйте SampleReportParser.Parse.");
    }
}
