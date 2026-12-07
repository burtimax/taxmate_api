using FluentAssertions;
using TaxMate.Modules._Template.Infrastructure;
using Xunit;

namespace TaxMate.Modules._Template.Tests.Parsing;

public class SampleReportParserTests
{
    [Fact]
    public void CanParse_WhenCalled_ReturnsFalse()
    {
        var parser = new SampleReportParser();
        using var stream = new MemoryStream();

        var result = parser.CanParse(stream, "report.pdf");

        result.Should().BeFalse();
    }

    // TODO: добавьте тесты на реальные фикстуры отчётов (Parse_WhenValidReport_ReturnsDocument и т.д.).
}
