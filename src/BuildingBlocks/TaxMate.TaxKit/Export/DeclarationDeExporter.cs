using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using TaxMate.TaxKit.Common;
using TaxMate.TaxKit.Models;

namespace TaxMate.TaxKit.Export;

public sealed class DeclarationDeExporter : IDeclarationDeExporter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    public DeclarationExportResult Export(TaxCalculationResult result, DeclarationExportOptions? options = null)
    {
        options ??= new DeclarationExportOptions();
        var year = result.TaxYear > 0 ? result.TaxYear : DateTime.Now.Year;
        var agreement = options.Agreement ?? result.Agreement;
        var fileName = ExportFileNaming.DeclarationFileName(agreement, options.SourceFileName, year);

        if (year == 2023)
            return DeclarationDc3Exporter.Export(result, options, fileName);

        var incomes = DeclarationIncomeMapper.BuildCurrencyIncomes(result);
        var person = DeclarationIncomeMapper.BuildPersonInfo(result, options);

        object document = year >= 2025
            ? BuildDe5(person, incomes, options)
            : BuildDe4(person, incomes, options);

        var json = JsonSerializer.Serialize(document, JsonOptions);
        return new DeclarationExportResult
        {
            Content = Encoding.UTF8.GetBytes(json),
            FileName = fileName,
            ContentType = "application/json"
        };
    }

    private static DeclarationDe4Document BuildDe4(
        PersonInfoBlock person,
        List<CurrencyIncomeItem> incomes,
        DeclarationExportOptions options) => new()
    {
        PersonInfo = person,
        InspectionNumber = options.InspectionNumber ?? "",
        CurrencyIncomeList = incomes,
        CurrencyQuantity = incomes.Count,
        SourseInfoQuantity = 0
    };

    private static DeclarationDe5Document BuildDe5(
        PersonInfoBlock person,
        List<CurrencyIncomeItem> incomes,
        DeclarationExportOptions options) => new()
    {
        PersonInfo = person,
        InspectionNumber = options.InspectionNumber ?? "",
        CurrencyIncomeList = incomes,
        CurrencyQuantity = incomes.Count,
        SourseInfoQuantity = 0
    };
}
