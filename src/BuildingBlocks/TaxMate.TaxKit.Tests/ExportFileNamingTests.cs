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
}
