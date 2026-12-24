using System.Globalization;
using TaxMate.TaxKit.Models;

namespace TaxMate.TaxKit.Export;

/// <summary>Экспорт декларации 2023 в формат программы «Декларация» (.dc3).</summary>
internal static class DeclarationDc3Exporter
{
    public static DeclarationExportResult Export(
        TaxCalculationResult result,
        DeclarationExportOptions options,
        string fileName)
    {
        var incomes = DeclarationIncomeMapper.BuildCurrencyIncomes(result);
        var person = DeclarationIncomeMapper.BuildPersonInfo(result, options);
        var writer = new DlsgWriter(2023);

        WriteDeclInfo(writer, options.InspectionNumber);
        WritePersonName(writer, person);
        WritePersonDocument(writer);
        WriteForeigner(writer);
        writer.WriteSection("PhoneForeignerHome");
        writer.WriteRecord("");
        writer.WriteRecord("");
        writer.WriteSection("PhoneForeignerWork");
        writer.WriteRecord("");
        writer.WriteRecord("");
        WritePersonAddress(writer, person.OKTMO);
        writer.WriteSection("HomePhone");
        writer.WriteRecord("");
        writer.WriteRecord("");
        writer.WriteSection("WorkPhone");
        writer.WriteRecord("");
        writer.WriteRecord("");

        writer.WriteSection("DeclForeign");
        writer.WriteRecord(incomes.Count.ToString(CultureInfo.InvariantCulture));
        for (var i = 0; i < incomes.Count; i++)
            WriteCurrencyIncome(writer, i, incomes[i]);

        writer.WriteSection("StandartDeduct");
        writer.WriteRecord("0");
        writer.WriteSection("SocialDeduct");
        writer.WriteRecord("0");
        writer.WriteSection("ConstructionDeduct");
        writer.WriteRecord("0");
        writer.WriteSection("CBDeduct");
        writer.WriteRecord("0");
        writer.WriteSection("InvDeduct");
        writer.WriteRecord("0");

        return new DeclarationExportResult
        {
            Content = writer.ToArray(),
            FileName = fileName,
            ContentType = "application/octet-stream"
        };
    }

    private static void WriteDeclInfo(DlsgWriter writer, string? inspectionNumber)
    {
        writer.WriteSection("DeclInfo");
        writer.WriteRecord(inspectionNumber ?? "");
        writer.WriteRecord("");
        writer.WriteRecord("0");
        writer.WriteRecord("0");
        writer.WriteRecord(DlsgFormat.ToExcelSerial(DateTime.Today).ToString(CultureInfo.InvariantCulture));
        writer.WriteRecord("0");
        writer.WriteRecord("5");
        writer.WriteRecord("0");
        writer.WriteRecord("2");
        for (var i = 0; i < 11; i++)
            writer.WriteRecord("0");
        writer.WriteRecord("");
        writer.WriteRecord("0");
        writer.WriteRecord("");
        writer.WriteRecord("");
        writer.WriteRecord("0");
    }

    private static void WritePersonName(DlsgWriter writer, PersonInfoBlock person)
    {
        writer.WriteSection("PersonName");
        writer.WriteRecord(person.SurName);
        writer.WriteRecord(person.Name);
        writer.WriteRecord(person.Patronymic);
        writer.WriteRecord(person.INN);
        writer.WriteRecord("");
        writer.WriteRecord("0");
    }

    private static void WritePersonDocument(DlsgWriter writer)
    {
        writer.WriteSection("PersonDocument");
        writer.WriteRecord("0");
        writer.WriteRecord("");
        writer.WriteRecord("");
        writer.WriteRecord("0");
        writer.WriteRecord("0");
        writer.WriteRecord("");
        writer.WriteRecord("");
        writer.WriteRecord("0");
    }

    private static void WriteForeigner(DlsgWriter writer)
    {
        writer.WriteSection("Foreigner");
        writer.WriteRecord("");
        writer.WriteRecord("РОССИЯ");
        writer.WriteRecord("");
        writer.WriteRecord("643");
    }

    private static void WritePersonAddress(DlsgWriter writer, string oktmo)
    {
        writer.WriteSection("PersonAddress");
        writer.WriteRecord("0");
        writer.WriteRecord("");
        writer.WriteRecord("0");
        for (var i = 0; i < 8; i++)
            writer.WriteRecord("");
        writer.WriteRecord(oktmo);
    }

    private static void WriteCurrencyIncome(DlsgWriter writer, int index, CurrencyIncomeItem item)
    {
        writer.WriteRecord("@CurrencyIncome" + index.ToString("0000", CultureInfo.InvariantCulture));

        var (units, rate, holdUnits, holdRate, currencyName) = ResolveCurrency(item);
        var (country1, country2) = ResolveCountries(item);

        writer.WriteRecord("0");
        writer.WriteRecord(item.IncomeCod);
        writer.WriteRecord(IncomeDescription(item.IncomeCod));
        writer.WriteRecord(item.SourseName);
        writer.WriteRecord(country1);
        writer.WriteRecord(country2);
        writer.WriteRecord(DlsgFormat.ToExcelSerial(item.IncomeGetDate).ToString(CultureInfo.InvariantCulture));
        writer.WriteRecord(DlsgFormat.ToExcelSerial(item.HoldDate).ToString(CultureInfo.InvariantCulture));
        writer.WriteRecord("1");
        writer.WriteRecord(item.CurrencyCode);
        writer.WriteRecord(FormatNumber(rate));
        writer.WriteRecord(units.ToString(CultureInfo.InvariantCulture));
        writer.WriteRecord(FormatNumber(holdRate));
        writer.WriteRecord(holdUnits.ToString(CultureInfo.InvariantCulture));
        writer.WriteRecord(currencyName);
        writer.WriteRecord(FormatNumber(item.IncomeSum));
        writer.WriteRecord(FormatNumber(item.IncomeRoubleSum));
        writer.WriteRecord(FormatNumber(item.TaxCurrencySum));
        writer.WriteRecord(FormatNumber(item.TaxRoubleSum));

        if (!string.IsNullOrWhiteSpace(item.SubtractCod) || item.SubtractSum > 0)
        {
            writer.WriteRecord(string.IsNullOrWhiteSpace(item.SubtractCod) ? "0" : item.SubtractCod);
            writer.WriteRecord(FormatNumber(item.SubtractSum));
        }
        else
        {
            writer.WriteRecord("0");
            writer.WriteRecord("0");
        }

        writer.WriteRecord("0");
        writer.WriteRecord("0");
        writer.WriteRecord("0");
        writer.WriteRecord("");
        writer.WriteRecord("0");
    }

    private static (int Units, decimal Rate, int HoldUnits, decimal HoldRate, string Name) ResolveCurrency(
        CurrencyIncomeItem item)
    {
        if (item.CurrencyCode == "643")
            return (1000, 1000m, 1000, 1000m, "Российский рубль");

        var name = string.IsNullOrWhiteSpace(item.CurrencyName) ? "Доллар США" : item.CurrencyName;
        return (item.CurrencyUnits, item.CurrencyExchange, item.CurrencyUnitsHoldDate, item.CurrencyExchangeHoldDate, name);
    }

    private static (string Country1, string Country2) ResolveCountries(CurrencyIncomeItem item)
    {
        if (item.CurrencyCode == "643" && item.IncomeCod == "1010")
            return ("643", "643");

        return (item.CountryCode1, item.CountryCode2);
    }

    internal static string IncomeDescription(string incomeCod) => incomeCod switch
    {
        "1010" => "Дивиденды",
        "1530" => "Доходы, полученные по операциям с ценными бумагами, обращающимися на организованном рынке ценных бумаг",
        "1531" => "Доходы по операциям с ценными бумагами, не обращающимися на организованном рынке ценных бумаг",
        "1532" => "Доходы по операциям с производными финансовыми инструментами, которые обращаются на организованном рынке",
        "1533" => "(08)Доходы по оп-циям с ПФИ (не обращ-ся на орг. рынке ЦБ)",
        _ => incomeCod
    };

    private static string FormatNumber(decimal value)
    {
        var rounded = Math.Round(value, 2, MidpointRounding.AwayFromZero);
        return rounded.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
