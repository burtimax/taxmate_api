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
