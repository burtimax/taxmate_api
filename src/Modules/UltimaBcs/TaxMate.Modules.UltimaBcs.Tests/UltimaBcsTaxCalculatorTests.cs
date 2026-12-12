using FluentAssertions;
using TaxMate.Core.Abstractions;
using TaxMate.Modules.UltimaBcs.Application.Tax;
using TaxMate.Modules.UltimaBcs.Domain;
using TaxMate.TaxKit.Models;
using Xunit;

namespace TaxMate.Modules.UltimaBcs.Tests;

public class UltimaBcsTaxCalculatorTests
{
    private const string Isin = "US0378331005";
    private const decimal FixedRate = 90m;

    private readonly UltimaBcsTaxCalculator _calculator = new();

    [Fact]
    public async Task Calculate_WhenSecuritySaleWithPriorLot_UsesFifoAndFx()
    {
        var fx = FixedRateService(FixedRate);
        var priorLotId = Guid.NewGuid();

        // Лот прошлых лет: 10 шт., себестоимость 50 USD за штуку.
        var priorLots = new List<PriorSecurityLot>
        {
            new()
            {
                LotId = priorLotId,
                InstrumentKey = Isin,
                PurchaseDate = new DateOnly(2023, 6, 1),
                Currency = "USD",
                RemainingQty = 10,
                UnitCostFx = 50m,
                CommissionFxPerUnit = 0m
            }
        };

        var document = new UltimaBcsReportDocument
        {
            PeriodFrom = "01.01.2024",
            PeriodTo = "31.12.2024",
            Client = "Test Client",
            SecurityTransfers =
            [
                new SecurityTransfer
                {
                    TradeDate = "15.03.2024",
                    PaymentDate = "15.03.2024",
                    TradeId = "F001",
                    AssetType = "Shares",
                    Isin = Isin,
                    Issuer = "AAPL",
                    OperationType = "Sell",
                    Quantity = 4m,
                    Amount = 400m,
                    Commission = 0m,
                    Currency = "USD",
                    Venue = "NASDAQ"
                }
            ]
        };

        var result = await _calculator.CalculateAsync(document, fx, null, priorLots);

        result.TaxYear.Should().Be(2024);
        result.Operations.Should().ContainSingle();

        var op = result.Operations[0];
        op.Kind.Should().Be(IncomeKind.SecuritySale);
        op.IncomeCode.Should().Be("1530");
        op.Status.Should().Be(OperationStatus.Ok);
        op.IncomeAmountFx.Should().Be(400m);
        op.ExpenseAmountFx.Should().Be(200m, "FIFO: 4 шт. * 50 USD из лота прошлых лет");
        op.IncomeAmountRub.Should().Be(36_000m);
        op.ExpenseAmountRub.Should().Be(18_000m);
        op.FinancialResultRub.Should().Be(18_000m);

        result.PriorLotConsumptions.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new LotConsumption { LotId = priorLotId, QuantityConsumed = 4m });
        result.NeedsManualExpenseCount.Should().Be(0);
    }

    [Fact]
    public async Task Calculate_WhenSaleHasNoPurchase_RequiresManualExpense()
    {
        var fx = FixedRateService(FixedRate);
        var document = new UltimaBcsReportDocument
        {
            PeriodTo = "31.12.2024",
            SecurityTransfers =
            [
                new SecurityTransfer
                {
                    TradeDate = "15.03.2024",
                    PaymentDate = "15.03.2024",
                    AssetType = "Shares",
                    Isin = Isin,
                    OperationType = "Sell",
                    Quantity = 4m,
                    Amount = 400m,
                    Currency = "USD",
                    Venue = "NASDAQ"
                }
            ]
        };

        var result = await _calculator.CalculateAsync(document, fx);

        result.Operations.Should().ContainSingle()
            .Which.Status.Should().Be(OperationStatus.NeedsManualExpense);
        result.NeedsManualExpenseCount.Should().Be(1);
    }

    [Fact]
    public async Task Calculate_WhenNoTrades_ReturnsEmptyOperations()
    {
        var fx = FixedRateService(FixedRate);
        var document = new UltimaBcsReportDocument { PeriodTo = "31.12.2024" };

        var result = await _calculator.CalculateAsync(document, fx);

        result.ReportTypeId.Should().Be(ReportTypeIds.UltimaBcs);
        result.Operations.Should().BeEmpty();
        result.OpenPositions.Should().BeEmpty();
    }

    [Theory]
    [InlineData(2024, 5_000_000)]
    [InlineData(2025, 2_400_000)]
    public void Rules_ProgressiveThreshold_DependsOnYear(int year, long expected)
        => UltimaBcsTaxRules.ProgressiveThreshold(year).Should().Be(expected);

    [Theory]
    [InlineData(2024, "01", "03")]
    [InlineData(2025, "001", "003")]
    public void Rules_DeclarationGroups_UseYearSpecificCodes(int year, string dividends, string securities)
    {
        var groups = UltimaBcsTaxRules.DeclarationGroups(year);

        groups.Select(g => g.GroupCode).Should().Equal(dividends, securities);
        groups[1].IncomeCodes.Should().BeEquivalentTo("1530", "1531", "1533");
    }

    [Fact]
    public void Rules_SplitProgressiveTax_AppliesBothRates()
    {
        var (tax13, tax15) = UltimaBcsTaxRules.SplitProgressiveTax(3_400_000m, 2025);

        tax13.Should().Be(2_400_000m * 0.13m);
        tax15.Should().Be(1_000_000m * 0.15m);
    }

    [Fact]
    public async Task Calculate_WhenDerivativeCloseSameYear_UsesPaymentDateAndOpeningCommissionLegs()
    {
        // Курс дохода (закрытие) 100, курс открытия 80 — комиссия должна идти по 80.
        var fx = new MapFx(new Dictionary<DateOnly, decimal>
        {
            [new DateOnly(2025, 3, 18)] = 80m,
            [new DateOnly(2025, 6, 23)] = 100m
        });

        const string tradeId = "F100862IB2025170300077";
        var document = new UltimaBcsReportDocument
        {
            PeriodFrom = "01.01.2025",
            PeriodTo = "31.12.2025",
            CashTransfers =
            [
                new CashTransfer
                {
                    Date = "23.06.2025",
                    Type = "Credit",
                    Amount = 410_000m,
                    Currency = "USD",
                    Details = $"Execution OTC Equity Derivative № {tradeId}"
                }
            ],
            Trades =
            [
                new OtcTrade
                {
                    TradeId = tradeId,
                    TradeDate = "17.03.2025",
                    PaymentDate = "18.03.2025",
                    BuySell = "Buy",
                    Kind = "New",
                    Notional = 410_000m,
                    ValueCoefficient = 1m,
                    Commission = 205m,
                    Currency = "USD",
                    Venue = "OTC"
                }
            ]
        };

        var result = await _calculator.CalculateAsync(document, fx);
        var op = result.Operations.Should().ContainSingle(o => o.Kind == IncomeKind.DerivativeClose).Subject;

        op.ExpenseAmountFx.Should().Be(410_000m);
        op.ExpenseDate.Should().Be(new DateOnly(2025, 3, 18), "расход на Payment Date, не Trade Date");
        op.CommissionFx.Should().Be(205m);
        op.CommissionLegs.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new CommissionFxLeg { AmountFx = 205m, Date = new DateOnly(2025, 3, 18) });
        op.CommissionDate.Should().Be(new DateOnly(2025, 3, 18));
        op.CommissionFxRate.Should().Be(80m);
        op.ExpenseAmountRub.Should().Be(410_000m * 80m);
        op.CommissionAmountRub.Should().Be(205m * 80m);
        op.IncomeAmountRub.Should().Be(410_000m * 100m);
        op.FinancialResultRub.Should().Be((410_000m * 100m) - (410_000m * 80m) - (205m * 80m));
    }

    [Fact]
    public async Task Calculate_WhenManualExpenseLegacyFields_AppliesExpense()
    {
        var fx = FixedRateService(90m);
        var document = new UltimaBcsReportDocument
        {
            PeriodTo = "31.12.2025",
            SecurityTransfers =
            [
                new SecurityTransfer
                {
                    TradeDate = "10.06.2025",
                    PaymentDate = "11.06.2025",
                    OperationType = "Sell",
                    Isin = "US0378331005",
                    Quantity = 1m,
                    Amount = 200m,
                    Currency = "USD",
                    Venue = "NASDAQ"
                }
            ]
        };

        var adjustments = new List<ManualAdjustment>
        {
            new()
            {
                OperationId = "sell-0-US0378331005-20250611",
                PurchaseDate = new DateOnly(2024, 1, 15),
                ExpenseAmountFx = 100m,
                Note = "legacy"
            }
        };

        var result = await _calculator.CalculateAsync(document, fx, adjustments);
        var op = result.Operations.Should().ContainSingle(o => o.Kind == IncomeKind.SecuritySale).Subject;
        op.ExpenseIsManual.Should().BeTrue();
        op.ExpenseAmountFx.Should().Be(100m);
        op.ExpenseDate.Should().Be(new DateOnly(2024, 1, 15));
        op.Status.Should().Be(OperationStatus.Ok);
        op.StatusMessage.Should().Be("legacy");
    }

    [Fact]
    public async Task Calculate_WhenManualIncomeAndCommission_OverridesFields()
    {
        var fx = FixedRateService(100m);
        const string tradeId = "FMANUAL2025";
        var document = new UltimaBcsReportDocument
        {
            PeriodTo = "31.12.2025",
            CashTransfers =
            [
                new CashTransfer
                {
                    Date = "01.03.2025",
                    Type = "Credit",
                    Amount = 10_000m,
                    Currency = "USD",
                    Details = $"Execution OTC Equity Derivative № {tradeId}"
                }
            ],
            Trades =
            [
                new OtcTrade
                {
                    TradeId = tradeId,
                    TradeDate = "01.01.2025",
                    PaymentDate = "02.01.2025",
                    BuySell = "Buy",
                    Kind = "New",
                    Notional = 8_000m,
                    ValueCoefficient = 1m,
                    Currency = "USD"
                }
            ]
        };

        var opId = "deriv-close-0-" + tradeId;
        var adjustments = new List<ManualAdjustment>
        {
            new()
            {
                OperationId = opId,
                IncomeAmountFx = 12_000m,
                IncomeDate = new DateOnly(2025, 3, 2),
                CommissionFx = 50m,
                CommissionDate = new DateOnly(2025, 1, 2)
            }
        };

        var result = await _calculator.CalculateAsync(document, fx, adjustments);
        var op = result.Operations.Should().ContainSingle(o => o.Kind == IncomeKind.DerivativeClose).Subject;
        op.IncomeIsManual.Should().BeTrue();
        op.IncomeAmountFx.Should().Be(12_000m);
        op.IncomeDate.Should().Be(new DateOnly(2025, 3, 2));
        op.CommissionIsManual.Should().BeTrue();
        op.CommissionFx.Should().Be(50m);
        op.CommissionDate.Should().Be(new DateOnly(2025, 1, 2));
        op.CommissionAmountRub.Should().Be(5_000m);
    }

    [Fact]
    public async Task Calculate_WhenManualNewOperation_AppearsInSummary()
    {
        var fx = FixedRateService(80m);
        var document = new UltimaBcsReportDocument
        {
            PeriodFrom = "01.01.2025",
            PeriodTo = "31.12.2025"
        };

        var adjustments = new List<ManualAdjustment>
        {
            new()
            {
                OperationId = "manual-abc123",
                IsNew = true,
                Kind = "Dividend",
                IncomeCode = "1010",
                IncomeDate = new DateOnly(2025, 5, 10),
                IncomeAmountFx = 1_000m,
                Currency = "USD",
                Description = "Вне отчёта"
            }
        };

        var result = await _calculator.CalculateAsync(document, fx, adjustments);
        var op = result.Operations.Should().ContainSingle().Subject;
        op.IsManualOperation.Should().BeTrue();
        op.IncomeIsManual.Should().BeTrue();
        op.IncomeCode.Should().Be("1010");
        op.IncomeAmountRub.Should().Be(80_000m);
        result.CodeSummaries.Should().ContainSingle(s => s.IncomeCode == "1010")
            .Which.IncomeRub.Should().Be(80_000m);
    }

    [Fact]
    public async Task Calculate_WhenDerivativeCloseWithPriorLot_ConsumesOpeningCommission()
    {
        var fx = FixedRateService(90m);
        var priorLotId = Guid.NewGuid();
        const string tradeId = "F100862IB2024300700006";

        var priorLots = new List<PriorSecurityLot>
        {
            new()
            {
                LotId = priorLotId,
                InstrumentKey = tradeId,
                PurchaseDate = new DateOnly(2024, 7, 30),
                Currency = "USD",
                RemainingQty = 1m,
                UnitCostFx = 155_000m,
                CommissionFxPerUnit = 150m,
                AssetKind = "derivative"
            }
        };

        var document = new UltimaBcsReportDocument
        {
            PeriodTo = "31.12.2025",
            CashTransfers =
            [
                new CashTransfer
                {
                    Date = "03.02.2025",
                    Type = "Credit",
                    Amount = 155_000m,
                    Currency = "USD",
                    Details = $"Execution OTC Equity Derivative № {tradeId}"
                }
            ],
            // В 3.1 часто есть строка Execution с Notional — её нельзя брать вместо prior-лота.
            Trades =
            [
                new OtcTrade
                {
                    TradeId = tradeId,
                    TradeDate = "30.07.2024",
                    PaymentDate = "30.07.2024",
                    BuySell = "Buy",
                    Kind = "Execution",
                    Notional = 155_000m,
                    ValueCoefficient = 1m,
                    Currency = "USD"
                }
            ]
        };

        var result = await _calculator.CalculateAsync(document, fx, null, priorLots);
        var op = result.Operations.Should().ContainSingle(o => o.Kind == IncomeKind.DerivativeClose).Subject;

        op.ExpenseAmountFx.Should().Be(155_000m);
        op.ExpenseDate.Should().Be(new DateOnly(2024, 7, 30));
        op.CommissionFx.Should().Be(150m);
        op.CommissionLegs.Should().ContainSingle()
            .Which.Date.Should().Be(new DateOnly(2024, 7, 30));
        op.CommissionAmountRub.Should().Be(150m * 90m);
        result.PriorLotConsumptions.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new LotConsumption { LotId = priorLotId, QuantityConsumed = 1m });
    }

    [Fact]
    public async Task Calculate_WhenDerivativeCloseWithBuyExecutionInReport_UsesNotionalTimesCoefficient()
    {
        // Переходящая позиция: в отчёте закрытия нет Buy/New и нет prior — только Buy+Execution с датой прошлого года.
        var fx = new MapFx(new Dictionary<DateOnly, decimal>
        {
            [new DateOnly(2024, 12, 20)] = 100m,
            [new DateOnly(2025, 12, 29)] = 77.6923m
        });
        const string tradeId = "F954364IB2024201200035";

        var document = new UltimaBcsReportDocument
        {
            PeriodFrom = "01.01.2025",
            PeriodTo = "31.12.2025",
            CashTransfers =
            [
                new CashTransfer
                {
                    Date = "29.12.2025",
                    Type = "Credit",
                    Amount = 10_150m,
                    Currency = "USD",
                    Details = $"Execution OTC Equity Derivative № {tradeId}"
                }
            ],
            Trades =
            [
                new OtcTrade
                {
                    TradeId = tradeId,
                    TradeDate = "20.12.2024",
                    PaymentDate = "20.12.2024",
                    BuySell = "Buy",
                    Kind = "Execution",
                    Notional = 10_150m,
                    ValueCoefficient = 1m,
                    Currency = "USD",
                    Venue = "OTC"
                }
            ]
        };

        var result = await _calculator.CalculateAsync(document, fx);
        var op = result.Operations.Should().ContainSingle(o => o.Kind == IncomeKind.DerivativeClose).Subject;

        op.Status.Should().Be(OperationStatus.Ok);
        op.ExpenseAmountFx.Should().Be(10_150m);
        op.ExpenseDate.Should().Be(new DateOnly(2024, 12, 20));
        op.ExpenseFxRate.Should().Be(100m);
        op.ExpenseAmountRub.Should().Be(1_015_000m);
        op.IncomeAmountRub.Should().Be(788_576.85m);
        op.CommissionFx.Should().BeNull();
        result.Issues.Should().BeEmpty();
    }

    [Fact]
    public async Task Calculate_WhenOutstandingPriorYearPaymentDate_EmitsOpenPositionWithCostAndPaymentDate()
    {
        var fx = FixedRateService(90m);
        const string tradeId = "F109007B2024041200022";

        var document = new UltimaBcsReportDocument
        {
            PeriodTo = "31.12.2024",
            OutstandingOtcPositions =
            [
                new OutstandingOtcPosition
                {
                    TradeId = tradeId,
                    TradeDate = "04.12.2024",
                    PaymentDate = "04.12.2024",
                    BuySell = "Buy",
                    Notional = 230_000m,
                    ValueCoefficient = 0.5m,
                    Currency = "USD",
                    Venue = "OTC"
                }
            ]
        };

        var result = await _calculator.CalculateAsync(document, fx);

        result.OpenPositions.Should().ContainSingle(p => p.AssetKind == "derivative");
        var open = result.OpenPositions[0];
        open.InstrumentKey.Should().Be(tradeId);
        open.PurchaseCostFx.Should().Be(115_000m, "Value × ValueCoefficient");
        open.PurchaseDate.Should().Be(new DateOnly(2024, 12, 4));
        open.Currency.Should().Be("USD");
        open.TaxCodeHint.Should().Be("1533");
        open.QuantityRemaining.Should().Be(1m);
    }

    [Fact]
    public async Task Calculate_WhenOutstandingDerivativeOpenedThisYear_EmitsOpenPositionWithCommission()
    {
        var fx = FixedRateService(90m);
        const string tradeId = "F100862IB2025071000050";

        var document = new UltimaBcsReportDocument
        {
            PeriodTo = "31.12.2025",
            Trades =
            [
                new OtcTrade
                {
                    TradeId = tradeId,
                    TradeDate = "07.10.2025",
                    PaymentDate = "07.10.2025",
                    BuySell = "Buy",
                    Kind = "New",
                    Notional = 303_000m,
                    ValueCoefficient = 1m,
                    Commission = 151.5m,
                    Currency = "USD",
                    Venue = "OTC",
                    ProductName = "Protected Phoenix"
                }
            ],
            OutstandingOtcPositions =
            [
                new OutstandingOtcPosition
                {
                    TradeId = tradeId,
                    TradeDate = "07.10.2025",
                    PaymentDate = "07.10.2025",
                    Notional = 303_000m,
                    ValueCoefficient = 1m,
                    Commission = 151.5m,
                    Currency = "USD",
                    Venue = "OTC"
                }
            ]
        };

        var result = await _calculator.CalculateAsync(document, fx);

        result.OpenPositions.Should().ContainSingle(p => p.AssetKind == "derivative");
        var open = result.OpenPositions[0];
        open.InstrumentKey.Should().Be(tradeId);
        open.PurchaseCostFx.Should().Be(303_000m);
        open.CommissionFx.Should().Be(151.5m);
        open.PurchaseDate.Should().Be(new DateOnly(2025, 10, 7));
        open.TaxCodeHint.Should().Be("1533");
        open.QuantityRemaining.Should().Be(1m);
    }

    [Fact]
    public async Task Calculate_WhenOutstandingMatchesPriorDerivative_DoesNotDuplicateOpenLot()
    {
        var fx = FixedRateService(90m);
        const string tradeId = "FPRIOR20240001";

        var priorLots = new List<PriorSecurityLot>
        {
            new()
            {
                LotId = Guid.NewGuid(),
                InstrumentKey = tradeId,
                PurchaseDate = new DateOnly(2024, 1, 15),
                Currency = "USD",
                RemainingQty = 1m,
                UnitCostFx = 100_000m,
                CommissionFxPerUnit = 100m,
                AssetKind = "derivative"
            }
        };

        var document = new UltimaBcsReportDocument
        {
            PeriodTo = "31.12.2025",
            OutstandingOtcPositions =
            [
                new OutstandingOtcPosition
                {
                    TradeId = tradeId,
                    TradeDate = "15.01.2024",
                    PaymentDate = "15.01.2024",
                    Notional = 100_000m,
                    ValueCoefficient = 1m,
                    Currency = "USD"
                }
            ]
        };

        var result = await _calculator.CalculateAsync(document, fx, null, priorLots);

        result.OpenPositions.Should().BeEmpty("prior-лот не дублируем в open positions текущего отчёта");
    }

    private static IFxRateService FixedRateService(decimal rate) => new FixedFx(rate);

    private sealed class FixedFx(decimal rate) : IFxRateService
    {
        public Task EnsureRatesAsync(IEnumerable<(string Currency, DateOnly Date)> requests, CancellationToken ct = default)
            => Task.CompletedTask;

        public decimal? GetRate(string currency, DateOnly date) => rate;

        public Task SyncMissingAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
            => Task.CompletedTask;
    }

    private sealed class MapFx(Dictionary<DateOnly, decimal> rates) : IFxRateService
    {
        public Task EnsureRatesAsync(IEnumerable<(string Currency, DateOnly Date)> requests, CancellationToken ct = default)
            => Task.CompletedTask;

        public decimal? GetRate(string currency, DateOnly date)
            => rates.TryGetValue(date, out var rate) ? rate : rates.Values.FirstOrDefault();

        public Task SyncMissingAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
            => Task.CompletedTask;
    }
}
