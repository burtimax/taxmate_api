using System.Text;
using System.Text.Json;
using FluentAssertions;
using TaxMate.TaxKit.Export;
using TaxMate.TaxKit.Models;
using Xunit;

namespace TaxMate.TaxKit.Tests;

public class DeclarationDeExporterTests
{
    private readonly DeclarationDeExporter _exporter = new();

    [Fact]
    public void Export_WhenDerivativeClose_SubtractSumIncludesCommission()
    {
        var result = new TaxCalculationResult
        {
            TaxYear = 2025,
            PeriodTo = "31.12.2025",
            Operations =
            [
                new TaxOperation
                {
                    Id = "close-1",
                    Kind = IncomeKind.DerivativeClose,
                    IncomeCode = "1533",
                    IncomeDate = new DateOnly(2025, 6, 23),
                    Currency = "USD",
                    CurrencyNumericCode = "840",
                    Description = "Execution OTC Equity Derivative № F1",
                    IncomeAmountFx = 410_000m,
                    IncomeAmountRub = 32_185_656m,
                    IncomeFxRate = 78.5016m,
                    ExpenseAmountRub = 34_565_419m,
                    CommissionAmountRub = 17_282.71m
                }
            ]
        };

        var doc = DeserializeDe5(_exporter.Export(result));
        var row = doc.CurrencyIncomeList.Should().ContainSingle().Subject;

        row.IncomeCod.Should().Be("1533");
        row.SubtractCod.Should().Be("220");
        row.SubtractSum.Should().Be(34_565_419m + 17_282.71m);
        row.IncomeSum.Should().Be(410_000m);
        row.IncomeRoubleSum.Should().Be(32_185_656m);
    }

    [Fact]
    public void Export_WhenSecuritySale_SubtractIsExpenseOnly_AndCommissionsGoToAggregate()
    {
        var result = new TaxCalculationResult
        {
            TaxYear = 2024,
            PeriodTo = "31.12.2024",
            Operations =
            [
                new TaxOperation
                {
                    Id = "sell-1",
                    Kind = IncomeKind.SecuritySale,
                    IncomeCode = "1530",
                    IncomeDate = new DateOnly(2024, 7, 16),
                    Currency = "USD",
                    CurrencyNumericCode = "840",
                    Description = "Shares Sell US46641Q8371 qty=2000",
                    Isin = "US46641Q8371",
                    Ticker = "JPMorgan Ultra-Short Income ETF",
                    IncomeAmountFx = 100_880m,
                    IncomeAmountRub = 8_858_040.78m,
                    IncomeFxRate = 87.8077m,
                    ExpenseAmountRub = 9_294_966.16m,
                    CommissionAmountRub = 18_022.32m
                }
            ]
        };

        var doc = DeserializeDe4(_exporter.Export(result));
        doc.CurrencyIncomeList.Should().HaveCount(2);

        var sale = doc.CurrencyIncomeList.Should()
            .ContainSingle(x => x.IncomeSum == 100_880m).Subject;
        sale.SubtractCod.Should().Be("201");
        sale.SubtractSum.Should().Be(9_294_966.16m);
        sale.SourseName.Should().Be("Trade settlement Securities JPMorgan Ultra-Short Income ETF\tUS46641Q8371");

        var fees = doc.CurrencyIncomeList.Should()
            .ContainSingle(x => x.SourseName == "Комиссии").Subject;
        fees.IncomeCod.Should().Be("1530");
        fees.SubtractCod.Should().Be("201");
        fees.SubtractSum.Should().Be(18_022.32m);
    }

    [Fact]
    public void Export_WhenBrokerFeesAndSales_AggregatesAllSecurityCommissions()
    {
        var result = new TaxCalculationResult
        {
            TaxYear = 2024,
            PeriodTo = "31.12.2024",
            Operations =
            [
                new TaxOperation
                {
                    Id = "sell-1",
                    Kind = IncomeKind.SecuritySale,
                    IncomeCode = "1530",
                    IncomeDate = new DateOnly(2024, 7, 16),
                    Currency = "USD",
                    Isin = "US74933W4520",
                    Ticker = "US Treasury 3 Month Bill Etf",
                    IncomeAmountFx = 99_820m,
                    IncomeAmountRub = 8_764_964.61m,
                    IncomeFxRate = 87.8077m,
                    ExpenseAmountRub = 9_217_486.85m,
                    CommissionAmountRub = 36_044.63m
                },
                new TaxOperation
                {
                    Id = "maint-1",
                    Kind = IncomeKind.BrokerFee,
                    IncomeCode = "1530",
                    IncomeDate = new DateOnly(2024, 12, 5),
                    Currency = "USD",
                    Description = "Fee Monthly maintenance …",
                    IncomeAmountFx = 0,
                    CommissionAmountRub = 14_827.40m,
                    IncomeFxRate = 101.6797m
                }
            ]
        };

        var doc = DeserializeDe4(_exporter.Export(result));
        var feeRow = doc.CurrencyIncomeList.Should()
            .ContainSingle(x => x.SourseName == "Комиссии").Subject;

        feeRow.SubtractSum.Should().Be(50_872.03m);
        feeRow.IncomeGetDate.Should().Be(new DateTime(2024, 12, 31));
        feeRow.CountryCode1.Should().Be("784");
        feeRow.CountryCode2.Should().Be("784");
        feeRow.CurrencyExchange.Should().Be(10_167.97m);
    }

    [Fact]
    public void Export_WhenMaintenanceAllocatedTo1533_AddsDerivativeCommissionsRow()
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
                },
                new TaxOperation
                {
                    Id = "maint-1-1533",
                    Kind = IncomeKind.BrokerFee,
                    IncomeCode = "1533",
                    IncomeDate = new DateOnly(2024, 1, 18),
                    Currency = "USD",
                    Description = "Fee Monthly maintenance",
                    CommissionAmountRub = 6_605.35m,
                    IncomeFxRate = 88.354m
                }
            ]
        };

        var doc = DeserializeDe4(_exporter.Export(result));
        var feeRow = doc.CurrencyIncomeList.Should()
            .ContainSingle(x => x.SourseName == "Комиссии").Subject;

        feeRow.IncomeCod.Should().Be("1533");
        feeRow.SubtractCod.Should().Be("220");
        feeRow.SubtractSum.Should().Be(6_605.35m);
    }

    [Fact]
    public void Export_WhenNoSecurityCommissions_DoesNotAddCommissionsRow()
    {
        var result = new TaxCalculationResult
        {
            TaxYear = 2025,
            PeriodTo = "31.12.2025",
            Operations =
            [
                new TaxOperation
                {
                    Id = "fixing-1",
                    Kind = IncomeKind.Fixing,
                    IncomeCode = "1533",
                    IncomeDate = new DateOnly(2025, 2, 3),
                    Currency = "USD",
                    Description = "Fixing",
                    IncomeAmountFx = 1m,
                    IncomeAmountRub = 100m,
                    IncomeFxRate = 100m
                }
            ]
        };

        var doc = DeserializeDe5(_exporter.Export(result));

        doc.CurrencyIncomeList.Should().ContainSingle();
        doc.CurrencyIncomeList.Should().NotContain(x => x.SourseName == "Комиссии");
        doc.CurrencyQuantity.Should().Be(1);
    }

    private static DeclarationDe5Document DeserializeDe5(DeclarationExportResult export)
    {
        var json = Encoding.UTF8.GetString(export.Content);
        return JsonSerializer.Deserialize<DeclarationDe5Document>(json)
               ?? throw new InvalidOperationException("de5 deserialize failed");
    }

    private static DeclarationDe4Document DeserializeDe4(DeclarationExportResult export)
    {
        var json = Encoding.UTF8.GetString(export.Content);
        return JsonSerializer.Deserialize<DeclarationDe4Document>(json)
               ?? throw new InvalidOperationException("de4 deserialize failed");
    }
}
