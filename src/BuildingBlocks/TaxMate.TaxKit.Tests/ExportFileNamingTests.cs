using FluentAssertions;
using TaxMate.TaxKit.Common;
using Xunit;

namespace TaxMate.TaxKit.Tests;

public class ExportFileNamingTests
{
    [Fact]
    public void ExtractAgreementId_WhenDatedSuffix_ReturnsToken()
    {
        ExportFileNaming.ExtractAgreementId("291798IB dated 28.10.2022").Should().Be("291798IB");
    }

    [Theory]
    [InlineData(2023, "475971IB.dc3")]
    [InlineData(2024, "475971IB.de4")]
    [InlineData(2025, "475971IB.de5")]
    public void DeclarationFileName_UsesYearFormat(int taxYear, string expected)
    {
        ExportFileNaming.DeclarationFileName("475971IB dated 01.01.2023", null, taxYear)
            .Should().Be(expected);
    }
}
