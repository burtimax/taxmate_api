using TaxMate.Modules.UltimaBcs.Domain;

namespace TaxMate.Modules.UltimaBcs.Application.Abstractions;

public interface IUltimaBcsReportParser
{
    bool CanParse(Stream pdfStream);
    UltimaBcsReportDocument Parse(Stream pdfStream, string? fileName = null);
}
