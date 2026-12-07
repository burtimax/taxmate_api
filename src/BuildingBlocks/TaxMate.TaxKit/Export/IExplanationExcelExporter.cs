using TaxMate.TaxKit.Models;

namespace TaxMate.TaxKit.Export;

public interface IExplanationExcelExporter
{
    byte[] Export(TaxCalculationResult result, string? inn = null);
}
