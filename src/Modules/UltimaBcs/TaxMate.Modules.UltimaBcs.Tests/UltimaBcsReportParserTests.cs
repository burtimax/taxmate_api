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
