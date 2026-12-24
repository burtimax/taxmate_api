using System.Globalization;
using System.Text;
using FluentAssertions;
using TaxMate.TaxKit.Export;
using TaxMate.TaxKit.Models;
using Xunit;

namespace TaxMate.TaxKit.Tests;

public class DeclarationDc3ExporterTests
{
    private readonly DeclarationDeExporter _exporter = new();

    [Fact]
    public void Read_ReferenceDc3_ParsesHeaderAndTwoDerivativeIncomes()
    {
        var path = FindReferenceDc3();
        var doc = DlsgReader.Read(File.ReadAllBytes(path));

        doc.Header.Should().Be(DlsgFormat.BuildHeader(2023));
        doc.TaxYear.Should().Be(2023);

        var sections = DlsgReader.SplitSections(doc.Records);
        sections.Select(s => s.Name).Should().Contain(["@DeclInfo", "@PersonName", "@DeclForeign"]);

        var foreign = sections.Should().ContainSingle(s => s.Name == "@DeclForeign").Subject;
        foreign.Fields.Should().Equal("2");

        var incomes = sections.Where(s => s.Name.StartsWith("@CurrencyIncome", StringComparison.Ordinal)).ToList();
        incomes.Should().HaveCount(2);
        incomes[0].Name.Should().Be("@CurrencyIncome0000");
        incomes[0].Fields.Should().HaveCount(26);
        incomes[0].Fields[1].Should().Be("1533");
        incomes[0].Fields[2].Should().Be("(08)Доходы по оп-циям с ПФИ (не обращ-ся на орг. рынке ЦБ)");
        incomes[0].Fields[4].Should().Be("784");
        incomes[0].Fields[5].Should().Be("784");
        incomes[0].Fields[6].Should().Be("44994");
        DlsgFormat.FromExcelSerial(44994).Should().Be(new DateTime(2023, 3, 9));
        incomes[0].Fields[8].Should().Be("1");
        incomes[0].Fields[9].Should().Be("840");
        incomes[0].Fields[10].Should().Be("7545.77");
        incomes[0].Fields[11].Should().Be("100");
        incomes[0].Fields[15].Should().Be("849.86");
        incomes[0].Fields[16].Should().Be("64128.48");
        incomes[1].Fields[6].Should().Be("45117");
        incomes[1].Fields[10].Should().Be("9168.79");
        incomes[1].Fields[15].Should().Be("864.03");
        incomes[1].Fields[16].Should().Be("79221.1");
    }

    [Fact]
    public void Export_WhenTaxYear2023_WritesDc3WithCp1251AndDerivativeDeduction()
    {
        var result = new TaxCalculationResult
        {
            TaxYear = 2023,
            PeriodTo = "31.12.2023",
            Agreement = "475971IB",
            Operations =
            [
                new TaxOperation
                {
                    Id = "fixing-1",
                    Kind = IncomeKind.Fixing,
                    IncomeCode = "1533",
                    IncomeDate = new DateOnly(2023, 3, 9),
                    Currency = "USD",
                    CurrencyNumericCode = "840",
                    Description = "Fixing OTC Equity Derivative № F475971IB2022071100018",
                    IncomeAmountFx = 849.86m,
                    IncomeAmountRub = 64_128.48m,
                    IncomeFxRate = 75.4577m
                },
                new TaxOperation
                {
                    Id = "close-1",
                    Kind = IncomeKind.DerivativeClose,
                    IncomeCode = "1533",
                    IncomeDate = new DateOnly(2023, 12, 18),
                    Currency = "USD",
                    CurrencyNumericCode = "840",
                    Description = "Execution OTC Equity Derivative № F1",
                    IncomeAmountFx = 472_500m,
                    IncomeAmountRub = 42_381_643.50m,
                    IncomeFxRate = 89.6966m,
                    ExpenseAmountRub = 40_934_925m,
                    CommissionAmountRub = 0m
                }
            ]
        };

        var export = _exporter.Export(result, new DeclarationExportOptions
        {
            SurName = "Анашкина",
            Name = "Ольга",
            Patronymic = "Александровна",
            Inn = "770500674241",
            InspectionNumber = "7706"
        });

        export.FileName.Should().Be("475971IB.dc3");
        export.ContentType.Should().Be("application/octet-stream");
        Encoding.UTF8.GetString(export.Content).Should().NotStartWith("{");

        var doc = DlsgReader.Read(export.Content);
        doc.Header.Should().StartWith("DLSG");
        doc.TaxYear.Should().Be(2023);

        var sections = DlsgReader.SplitSections(doc.Records);
        var person = sections.Should().ContainSingle(s => s.Name == "@PersonName").Subject;
        person.Fields[0].Should().Be("Анашкина");
        person.Fields[3].Should().Be("770500674241");

        var incomes = sections.Where(s => s.Name.StartsWith("@CurrencyIncome", StringComparison.Ordinal)).ToList();
        incomes.Should().HaveCount(2);

        var fixing = incomes[0];
        fixing.Fields.Should().HaveCount(26);
        fixing.Fields[1].Should().Be("1533");
        fixing.Fields[2].Should().Be("(08)Доходы по оп-циям с ПФИ (не обращ-ся на орг. рынке ЦБ)");
        fixing.Fields[6].Should().Be(DlsgFormat.ToExcelSerial(new DateTime(2023, 3, 9)).ToString(CultureInfo.InvariantCulture));
        fixing.Fields[8].Should().Be("1");
        fixing.Fields[10].Should().Be("7545.77");
        fixing.Fields[15].Should().Be("849.86");
        fixing.Fields[16].Should().Be("64128.48");
        fixing.Fields[19].Should().Be("220");
        fixing.Fields[20].Should().Be("0");

        var close = incomes[1];
        close.Fields[19].Should().Be("220");
        close.Fields[20].Should().Be("40934925");
        close.Fields[10].Should().Be("8969.66");
    }

    [Fact]
    public void Export_WhenRubDividend_UsesCountry643AndUnits1000()
    {
        var result = new TaxCalculationResult
        {
            TaxYear = 2023,
            PeriodTo = "31.12.2023",
            Operations =
            [
                new TaxOperation
                {
                    Id = "div-1",
                    Kind = IncomeKind.Dividend,
                    IncomeCode = "1010",
                    IncomeDate = new DateOnly(2023, 12, 26),
                    TaxWithheldDate = new DateOnly(2023, 12, 26),
                    Currency = "RUB",
                    CurrencyNumericCode = "643",
                    Description = "АО Сбербанк КИБ",
                    IncomeAmountFx = 18_952.73m,
                    IncomeAmountRub = 18_952.73m,
                    IncomeFxRate = 1m,
                    TaxWithheldFx = 5_636.36m,
                    TaxWithheldRub = 5_636.36m
                }
            ]
        };

        var export = _exporter.Export(result);
        export.FileName.Should().EndWith(".dc3");

        var income = DlsgReader.SplitSections(DlsgReader.Read(export.Content).Records)
            .Should().ContainSingle(s => s.Name == "@CurrencyIncome0000").Subject;

        income.Fields[1].Should().Be("1010");
        income.Fields[2].Should().Be("Дивиденды");
        income.Fields[4].Should().Be("643");
        income.Fields[5].Should().Be("643");
        income.Fields[9].Should().Be("643");
        income.Fields[10].Should().Be("1000");
        income.Fields[11].Should().Be("1000");
        income.Fields[14].Should().Be("Российский рубль");
        income.Fields[17].Should().Be("5636.36");
        income.Fields[18].Should().Be("5636.36");
    }

    [Fact]
    public void Export_WhenTaxYear2024_StillWritesDe4Json()
    {
        var result = new TaxCalculationResult
        {
            TaxYear = 2024,
            PeriodTo = "31.12.2024",
            Operations =
            [
                new TaxOperation
                {
                    Id = "fixing-1",
                    Kind = IncomeKind.Fixing,
                    IncomeCode = "1533",
                    IncomeDate = new DateOnly(2024, 2, 10),
                    Currency = "USD",
                    Description = "Fixing",
                    IncomeAmountFx = 100m,
                    IncomeAmountRub = 10_000m,
                    IncomeFxRate = 100m
                }
            ]
        };

        var export = _exporter.Export(result);
        export.FileName.Should().EndWith(".de4");
        export.ContentType.Should().Be("application/json");
        Encoding.UTF8.GetString(export.Content).Should().Contain("CurrencyIncomeList");
    }

    private static string FindReferenceDc3()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "ТехЗадание", "Декларации 2023", "1", "2023 (3).dc3");
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        throw new FileNotFoundException("Не найден эталон ТехЗадание/Декларации 2023/1/2023 (3).dc3");
    }
}
