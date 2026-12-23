using System.Text;
using FluentAssertions;
using TaxMate.Modules.UltimaBcs.Infrastructure.Parsing;
using Xunit;

namespace TaxMate.Modules.UltimaBcs.Tests;

public class UltimaBcsReportParserTests
{
    private readonly UltimaBcsReportParser _parser = new();

    private static string? FindSamplePdf()
    {
        var candidates = new[]
        {
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "..",
                "ТехЗадание", "Калашникова", "готовый_ОДДС+документы_Калашникова_С_В_за_2025_год",
                "100862IB_2025-01-01_2025-12-31.pdf")),
            Path.GetFullPath(Path.Combine(
                @"c:\Users\timof\Documents\Projects\046_taxmate_report_parsing\ТехЗадание\Калашникова\готовый_ОДДС+документы_Калашникова_С_В_за_2025_год\100862IB_2025-01-01_2025-12-31.pdf"))
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    private static string? FindTzPdf(params string[] relativeParts)
    {
        var fromOutput = Path.GetFullPath(Path.Combine(
            new[] { AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "..", ".." }
                .Concat(relativeParts).ToArray()));
        var fromRepo = Path.GetFullPath(Path.Combine(
            new[] { @"c:\Users\timof\Documents\Projects\046_taxmate_report_parsing" }
                .Concat(relativeParts).ToArray()));
        return new[] { fromOutput, fromRepo }.FirstOrDefault(File.Exists);
    }

    [Fact]
    public void Parse_WhenSamplePdf_ExtractsOutstandingDerivativesAndOpeningFees()
    {
        var path = FindSamplePdf();
        if (path is null)
            return; // sample PDF не в CI — пропускаем без fail

        using var stream = File.OpenRead(path);
        var doc = _parser.Parse(stream, Path.GetFileName(path));

        doc.OutstandingOtcPositions.Should().NotBeEmpty();
        doc.OutstandingOtcPositions.Select(x => x.TradeId).Should().Contain(new[]
        {
            "F100862IB2025300600029",
            "F100862IB2025071000050"
        });

        var openBuy = doc.Trades.Should()
            .Contain(t => t.TradeId == "F100862IB2025170300077" && t.Kind == "New").Subject;
        openBuy.Commission.Should().Be(205m);
        openBuy.PaymentDate.Should().Be("18.03.2025");

        var outstandingWithFee = doc.OutstandingOtcPositions
            .Should().Contain(p => p.TradeId == "F100862IB2025071000050").Subject;
        outstandingWithFee.Commission.Should().Be(151.5m);
        outstandingWithFee.Notional.Should().Be(303_000m);
    }

    [Fact]
    public void Parse_WhenPartialSharePurchasesPdf_ReadsQuantityAmountAndAdr()
    {
        var path = FindTzPdf("ТехЗадание", "Покупка акций частями пример.pdf");
        if (path is null)
            return;

        using var stream = File.OpenRead(path);
        var doc = _parser.Parse(stream, Path.GetFileName(path));

        doc.SecurityTransfers.Should().NotBeEmpty();
        doc.SecurityTransfers.Should().OnlyContain(x => x.Quantity > 0);

        var teslaSell = doc.SecurityTransfers.Should()
            .Contain(x => x.TradeId == "3330410GTNA4").Subject;
        teslaSell.AssetType.Should().Be("Shares");
        teslaSell.OperationType.Should().Be("Sell");
        teslaSell.Quantity.Should().Be(25m);
        teslaSell.Price.Should().Be(312.67m);
        teslaSell.Amount.Should().Be(7_816.75m);

        var teslaBuy = doc.SecurityTransfers.Should()
            .Contain(x => x.TradeId == "2123560GTNA2").Subject;
        teslaBuy.Quantity.Should().Be(25m);
        teslaBuy.Price.Should().Be(340.10m);
        teslaBuy.Amount.Should().Be(8_502.50m);

        doc.SecurityTransfers.Where(x => x.AssetType == "ADR").Should().NotBeEmpty();
        var adrBuy = doc.SecurityTransfers.Should()
            .Contain(x => x.TradeId == "2676853GTNA2").Subject;
        adrBuy.Quantity.Should().Be(250m);
        adrBuy.Amount.Should().Be(5_497.50m);

        var adrSell = doc.SecurityTransfers.Should()
            .Contain(x => x.TradeId == "2938107GTNA2").Subject;
        adrSell.OperationType.Should().Be("Sell");
        adrSell.Quantity.Should().Be(100m);
        adrSell.Amount.Should().Be(2_730.00m);

        doc.CashTransfers.Should().Contain(x =>
            x.Amount == 7_816.75m &&
            x.Details != null &&
            x.Details.Contains("3330410GTNA4"));
        doc.CashTransfers.Should().Contain(x => x.Amount == 5_996.56m);
    }

    [Theory]
    [InlineData("492.09", 492.09)]
    [InlineData("492,09", 492.09)]
    [InlineData("7 816.75", 7816.75)]
    [InlineData("1 349 752,22", 1349752.22)]
    [InlineData("122 176,13", 122176.13)]
    [InlineData("500 000.00", 500000.00)]
    [InlineData("399.44", 399.44)]
    [InlineData("399,44", 399.44)]
    [InlineData("0.7", 0.7)]
    [InlineData("0,7", 0.7)]
    [InlineData("58 050", 58050)]
    [InlineData("181000", 181000)]
    public void ParseDecimal_ReadsDotAndCommaDecimals(string raw, decimal expected)
    {
        UltimaBcsReportParser.ParseDecimal(raw).Should().Be(expected);
    }

    [Fact]
    public void Parse_WhenCashUsesCommaDecimal_ReadsAmounts()
    {
        using var stream = new MemoryStream(BuildPdf(
            "Account statement report for the period from 01.01.2024 till 31.12.2024",
            "Client: Test Client",
            "Agreement: 779686IB dated 31.07.2022",
            "2. TRANSACTIONS",
            "2.1. Funds transfers",
            "02.01.2024 CLIENT MONEY ACCOUNT CASH (USD) Credit 492,09 USD Fixing OTC Equity Derivative No F779686IB2023270900033",
            "02.01.2024 CLIENT MONEY ACCOUNT CASH (USD) Credit 58 050,00 USD Execution OTC Equity Derivative No F779686IB2023270900033",
            "18.01.2024 CLIENT MONEY ACCOUNT CASH (USD) Debit 74,76 USD Fee Monthly maintenance of securities portfolio for January 2024",
            "2.2. Unsettled fee",
            "3. TRADES / REPO TRADES / FUNDS PLACEMENT"));

        var doc = _parser.Parse(stream, "comma.pdf");

        doc.CashTransfers.Should().HaveCount(3);
        doc.CashTransfers.Should().Contain(x => x.Amount == 492.09m && x.Details!.StartsWith("Fixing"));
        doc.CashTransfers.Should().Contain(x => x.Amount == 58050.00m && x.Details!.StartsWith("Execution"));
        doc.CashTransfers.Should().Contain(x => x.Amount == 74.76m);
    }

    [Fact]
    public void Parse_WhenCashUsesDotDecimal_ReadsAmounts()
    {
        using var stream = new MemoryStream(BuildPdf(
            "Account statement report for the period from 01.01.2023 till 31.12.2023",
            "Client: Test Client",
            "Agreement: 655736IB dated 28.07.2022",
            "2. TRANSACTIONS",
            "2.1. Funds transfers",
            "16.01.2023 CLIENT MONEY ACCOUNT CASH (USD) Credit 934.50 USD Fixing OTC Equity Derivative No F655736IB2022091200005",
            "16.01.2023 CLIENT MONEY ACCOUNT CASH (USD) Credit 500 000.00 USD Execution OTC Equity Derivative No F655736IB2022091200005",
            "3. TRADES / FUNDS PLACEMENT"));

        var doc = _parser.Parse(stream, "dot.pdf");

        doc.CashTransfers.Should().HaveCount(2);
        doc.CashTransfers.Should().Contain(x => x.Amount == 934.50m);
        doc.CashTransfers.Should().Contain(x => x.Amount == 500_000.00m);
    }

    [Fact]
    public void Parse_WhenCashLocationWraps_JoinsTransferLine()
    {
        using var stream = new MemoryStream(BuildPdf(
            "Account statement report for the period from 01.01.2024 till 31.12.2024",
            "2. TRANSACTIONS",
            "2.1. Funds transfers",
            "02.01.2024 BCS BANK CLIENT MONEY ACCOUNT CASH",
            "(USD) Debit 122 176,13 USD Funds transfer",
            "02.01.2024 CLIENT MONEY ACCOUNT CASH (USD) Credit 122 176,13 USD Funds transfer",
            "2.2. Unsettled fee",
            "3. TRADES / REPO TRADES / FUNDS PLACEMENT"));

        var doc = _parser.Parse(stream, "wrap.pdf");

        doc.CashTransfers.Should().HaveCount(2);
        var debit = doc.CashTransfers.Should().ContainSingle(x => x.Type == "Debit").Subject;
        debit.Amount.Should().Be(122_176.13m);
        debit.Location.Should().Contain("BCS BANK");
        debit.Details.Should().Be("Funds transfer");
    }

    [Fact]
    public void Parse_WhenDubaiStampedPdf_ReadsCommaCashTradesAndOutstanding()
    {
        var path = FindTzPdf("ТехЗадание", "Брок_Отчёт_Дубай_2024_с_штампулькой.pdf");
        if (path is null)
            return;

        using var stream = File.OpenRead(path);
        var doc = _parser.Parse(stream, Path.GetFileName(path));

        doc.Client.Should().Be("Chaplinskii Bogdan Vladislavovich");
        doc.CashTransfers.Should().NotBeEmpty();
        doc.CashTransfers.Should().Contain(x =>
            x.Amount == 492.09m &&
            x.Details != null &&
            x.Details.StartsWith("Fixing") &&
            x.Details.Contains("F779686IB2023270900033"));
        doc.CashTransfers.Should().Contain(x =>
            x.Amount == 58_050.00m &&
            x.Details != null &&
            x.Details.StartsWith("Execution"));
        doc.CashTransfers.Should().Contain(x =>
            x.Amount == 122_176.13m &&
            x.Type == "Debit" &&
            x.Details == "Funds transfer");

        var closed = doc.Trades.Should()
            .Contain(t => t.TradeId == "F779686IB2023270900033" && t.Kind == "Execution").Subject;
        closed.Underlyings.Should().Contain(u => u.Ticker == "MA" && u.InitialPrice == 399.44m);
        closed.Commission.Should().BeNull();

        var opened = doc.Trades.Should()
            .Contain(t => t.TradeId == "F779686IB2024181000063" && t.Kind == "New").Subject;
        opened.Commission.Should().Be(15.00m);
        opened.Notional.Should().Be(13_000m);

        doc.OutstandingOtcPositions.Select(x => x.TradeId).Should().OnlyHaveUniqueItems();
        doc.OutstandingOtcPositions.Should().NotContain(p => p.TradeId == "F779686IB2023020300022");
        doc.OutstandingOtcPositions.Select(x => x.TradeId).Should().Contain(new[]
        {
            "F779686IB2022110800001",
            "F779686IB2024181000063",
            "F779686IB2024141100035",
            "F779686IB2024281200006"
        });

        var prior = doc.OutstandingOtcPositions.Should()
            .ContainSingle(p => p.TradeId == "F779686IB2022110800001").Subject;
        prior.Notional.Should().Be(150_000m);
        prior.ValueCoefficient.Should().Be(0.7m);
        prior.MarketValuation.Should().Be(39_804.20m);

        var current = doc.OutstandingOtcPositions.Should()
            .Contain(p => p.TradeId == "F779686IB2024181000063").Subject;
        current.Notional.Should().Be(13_000m);
        current.Commission.Should().Be(15.00m);
        current.MarketValuation.Should().Be(13_085.38m);
    }

    [Fact]
    public void Parse_WhenOtherClientPdf_ReadsThousandSeparatedQuantityAndAmount()
    {
        var path = FindTzPdf("ТехЗадание", "Пример другого отчета другого клиента.pdf");
        if (path is null)
            return;

        using var stream = File.OpenRead(path);
        var doc = _parser.Parse(stream, Path.GetFileName(path));

        var sell = doc.SecurityTransfers.Should()
            .Contain(x => x.TradeId == "1954229GTNA2").Subject;
        sell.Quantity.Should().Be(3_000m);
        sell.Price.Should().Be(39.70m);
        sell.Amount.Should().Be(119_100.00m);

        doc.CashTransfers.Should().Contain(x =>
            x.Amount == 119_100.00m &&
            x.Details != null &&
            x.Details.Contains("1954229GTNA2"));
    }

    [Fact]
    public void CanParse_WhenUltimaMarkersPresent_ReturnsTrue()
    {
        // Парсер читает PDF (PdfPig), поэтому маркеры упаковываем в минимальный валидный PDF
        // с теми же UTF-8/ASCII строками "Account statement report" и "The Ultima World".
        using var stream = new MemoryStream(BuildPdf("Account statement report", "The Ultima World"));

        var result = _parser.CanParse(stream);

        result.Should().BeTrue();
        stream.Position.Should().Be(0, "парсер должен вернуть поток в начало");
    }

    [Fact]
    public void CanParse_WhenPdfHasNoUltimaMarkers_ReturnsFalse()
    {
        using var stream = new MemoryStream(BuildPdf("Some other broker", "Quarterly summary"));

        _parser.CanParse(stream).Should().BeFalse();
    }

    [Fact]
    public void CanParse_WhenStreamIsNotPdf_ReturnsFalse()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("Account statement report\nThe Ultima World"));

        _parser.CanParse(stream).Should().BeFalse();
    }

    /// <summary>Минимальный одностраничный PDF с Helvetica и переданными строками.</summary>
    private static byte[] BuildPdf(params string[] lines)
    {
        var content = new StringBuilder("BT /F1 12 Tf 72 720 Td 14 TL\n");
        foreach (var line in lines)
            content.Append('(').Append(line.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)")).Append(") Tj T*\n");
        content.Append("ET");
        var contentText = content.ToString();

        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {contentText.Length} >>\nstream\n{contentText}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"
        };

        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xrefOffset = pdf.Length;
        pdf.Append($"xref\n0 {objects.Length + 1}\n");
        pdf.Append("0000000000 65535 f \n");
        foreach (var offset in offsets)
            pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");

        return Encoding.Latin1.GetBytes(pdf.ToString());
    }
}
