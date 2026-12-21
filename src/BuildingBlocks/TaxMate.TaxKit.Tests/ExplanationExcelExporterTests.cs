using ClosedXML.Excel;
using FluentAssertions;
using TaxMate.TaxKit.Export;
using TaxMate.TaxKit.Models;
using Xunit;

namespace TaxMate.TaxKit.Tests;

public class ExplanationExcelExporterTests
{
    private readonly ExplanationExcelExporter _exporter = new();

    [Fact]
    public void Export_WhenSaleHasTwoLotsOnDifferentDates_WritesSeparateExpenseParts()
    {
        var sale = Sale(
            tradeId: "SELL25",
            date: new DateOnly(2025, 3, 21),
            quantity: 25m,
            matched: 25m,
            expenseFx: 400m,
            expenseRub: 35_000m,
            legs:
            [
                Leg("BUY10", new DateOnly(2025, 1, 10), 10m, 100m, 80m, 8_000m),
                Leg("BUY15", new DateOnly(2025, 2, 17), 15m, 300m, 90m, 27_000m)
            ]);
        sale.CommissionFx = 20m;
        sale.CommissionAmountRub = 1_750m;
        sale.CommissionLegs =
        [
            new CommissionFxLeg { AmountFx = 5m, Date = new DateOnly(2025, 1, 10), FxRate = 80m, AmountRub = 400m },
            new CommissionFxLeg { AmountFx = 15m, Date = new DateOnly(2025, 3, 21), FxRate = 90m, AmountRub = 1_350m }
        ];

        using var workbook = Open(_exporter.Export(Result(sale)));
        var securities = workbook.Worksheet("1530_ЦБ");
        RowByTradeId(securities, "SELL25", tradeIdColumn: 6).Should().NotBeNull();
        var saleRow = RowByTradeId(securities, "SELL25", 6)!;
        saleRow.Cell(2).GetString().Should().Be("Продажа ЦБ");
        saleRow.Cell(8).GetDouble().Should().Be(25);
        saleRow.Cell(9).GetDouble().Should().Be(25);
        saleRow.Cell(15).GetString().Should().Be("несколько дат");
        saleRow.Cell(16).GetString().Should().Be("по частям");
        saleRow.Cell(17).GetDouble().Should().Be(35000);
        saleRow.Cell(20).GetString().Should().Be("FIFO");
        saleRow.Cell(21).GetString().Should().Be("Рассчитано");

        var parts = workbook.Worksheet("1530_Расход");
        var partRows = FindRows(parts, "SELL25", 2)
            .Where(r => r.Cell(7).GetString() is "FIFO" or "вручную")
            .ToList();
        partRows.Should().HaveCount(2);
        partRows[0].Cell(8).GetString().Should().Be("BUY10");
        partRows[0].Cell(9).GetString().Should().Be("10.01.2025");
        partRows[0].Cell(13).GetDouble().Should().Be(80);
        partRows[0].Cell(14).GetDouble().Should().Be(8000);
        partRows[1].Cell(8).GetString().Should().Be("BUY15");
        partRows[1].Cell(9).GetString().Should().Be("17.02.2025");
        partRows[1].Cell(13).GetDouble().Should().Be(90);
        partRows[1].Cell(14).GetDouble().Should().Be(27000);
        partRows.Sum(r => r.Cell(14).GetDouble()).Should().Be(35000);

        var commissionRows = FindRows(parts, "SELL25", 3)
            .Where(r => r.Cell(5).TryGetValue(out double _))
            .ToList();
        commissionRows.Should().HaveCount(2);
        commissionRows.Sum(r => r.Cell(10).GetDouble()).Should().Be(1750);
    }

    [Fact]
    public void Export_WhenFifoSupplementedByManualPart_MarksSources()
    {
        var sale = Sale(
            tradeId: "SELL15",
            date: new DateOnly(2025, 3, 21),
            quantity: 15m,
            matched: 15m,
            expenseFx: 250m,
            expenseRub: 22_000m,
            legs:
            [
                Leg("BUY5", new DateOnly(2025, 1, 10), 5m, 50m, 80m, 4_000m),
                Leg("MANUAL10", new DateOnly(2025, 2, 17), 10m, 200m, 90m, 18_000m, manual: true)
            ]);
        sale.ExpenseIsManual = true;
        sale.StatusMessage = "Расход дополнен вручную";

        using var workbook = Open(_exporter.Export(Result(sale)));
        var saleRow = RowByTradeId(workbook.Worksheet("1530_ЦБ"), "SELL15", 6)!;
        saleRow.Cell(20).GetString().Should().Be("FIFO и вручную");
        saleRow.Cell(21).GetString().Should().Be("Расход дополнен вручную");
        saleRow.Cell(22).GetString().Should().Be("да");

        var sources = FindRows(workbook.Worksheet("1530_Расход"), "SELL15", 2)
            .Select(r => r.Cell(7).GetString())
            .Where(x => x is "FIFO" or "вручную")
            .ToList();
        sources.Should().Equal("FIFO", "вручную");
    }

    [Fact]
    public void Export_WhenSaleHasSingleLot_KeepsPurchaseDateAndRate()
    {
        var sale = Sale(
            tradeId: "SELL5",
            date: new DateOnly(2025, 3, 21),
            quantity: 5m,
            matched: 5m,
            expenseFx: 50m,
            expenseRub: 4_000m,
            legs: [Leg("BUY5", new DateOnly(2025, 1, 10), 5m, 50m, 80m, 4_000m)]);
        sale.ExpenseDate = new DateOnly(2025, 1, 10);
        sale.ExpenseFxRate = 80m;

        using var workbook = Open(_exporter.Export(Result(sale)));
        var saleRow = RowByTradeId(workbook.Worksheet("1530_ЦБ"), "SELL5", 6)!;
        saleRow.Cell(15).GetString().Should().Be("10.01.2025");
        saleRow.Cell(16).GetDouble().Should().Be(80);
        saleRow.Cell(17).GetDouble().Should().Be(4000);

        var parts = FindRows(workbook.Worksheet("1530_Расход"), "SELL5", 2)
            .Where(r => r.Cell(7).GetString() == "FIFO")
            .ToList();
        parts.Should().ContainSingle();
        parts[0].Cell(15).GetString().Should().Contain("×");
    }

    [Fact]
    public void Export_WhenSaleIsIncomplete_HighlightsAndShowsFoundQuantity()
    {
        var sale = Sale(
            tradeId: "SELL15",
            date: new DateOnly(2026, 2, 6),
            quantity: 15m,
            matched: 5m,
            expenseFx: 2027.85m,
            expenseRub: 163_712.59m,
            legs: [Leg("7415884GTNA2", new DateOnly(2025, 11, 21), 5m, 2027.85m, 80.7321m, 163_712.59m)]);
        sale.Status = OperationStatus.NeedsManualExpense;
        sale.StatusMessage = "Найдена только часть покупки (5 из 15). Укажите расходы вручную.";

        using var workbook = Open(_exporter.Export(Result(sale)));
        var saleRow = RowByTradeId(workbook.Worksheet("1530_ЦБ"), "SELL15", 6)!;
        saleRow.Cell(8).GetDouble().Should().Be(15);
        saleRow.Cell(9).GetDouble().Should().Be(5);
        saleRow.Cell(21).GetString().Should().Contain("Найдена только часть покупки");
        saleRow.Cell(1).Style.Fill.BackgroundColor.Should().Be(XLColor.FromHtml("#FFF3CD"));
    }

    [Fact]
    public void Export_WritesHumanReadableSheetsForOtherOperations()
    {
        var result = new TaxCalculationResult
        {
            TaxYear = 2026,
            ClientName = "Тест",
            PeriodFrom = "01.01.2026",
            PeriodTo = "31.12.2026",
            Operations =
            [
                new TaxOperation
                {
                    Id = "fix-1",
                    Kind = IncomeKind.Fixing,
                    IncomeCode = "1533",
                    IncomeDate = new DateOnly(2026, 1, 30),
                    Description = "Fixing OTC",
                    IncomeAmountFx = 100m,
                    IncomeAmountRub = 8_000m,
                    Currency = "USD"
                },
                new TaxOperation
                {
                    Id = "fee-1",
                    Kind = IncomeKind.BrokerFee,
                    IncomeCode = "1530",
                    IncomeDate = new DateOnly(2026, 1, 19),
                    Description = "Fee Monthly maintenance",
                    CommissionFx = 16.14m,
                    CommissionFxRate = 80m,
                    CommissionAmountRub = 1_291.20m,
                    CommissionDate = new DateOnly(2026, 1, 19),
                    Currency = "USD"
                }
            ],
            OpenPositions =
            [
                new OpenPositionCarry
                {
                    InstrumentKey = "NL0009805522",
                    TradeId = "OPEN1",
                    AssetKind = "share",
                    QuantityRemaining = 11m,
                    PurchaseDate = new DateOnly(2026, 7, 17),
                    Currency = "USD",
                    PurchaseCostFx = 1981.10m,
                    TaxCodeHint = "1530"
                }
            ]
        };

        using var workbook = Open(_exporter.Export(result));
        var derivatives = workbook.Worksheet("1533_ПФИ");
        derivatives.Cell(5, 3).GetString().Should().Be("Fixing");
        derivatives.Cell(5, 15).GetString().Should().Contain("Расхода покупки нет");

        var securities = workbook.Worksheet("1530_ЦБ");
        FindRows(securities, "Комиссия обслуживания", 2).Should().ContainSingle();
        securities.CellsUsed().Select(c => c.GetString()).Should().Contain("OPEN1");
        securities.CellsUsed().Select(c => c.GetString()).Should().Contain("акция");

        var dividends = workbook.Worksheet("1010_Дивиденды");
        dividends.CellsUsed().Select(c => c.GetFormattedString()).Should()
            .Contain(x => x.Contains("Открытые позиции ценных бумаг"));
        dividends.CellsUsed().Select(c => c.GetString()).Should()
            .NotContain("Открытые позиции (перенос, без НБ)");
    }

    private static XLWorkbook Open(byte[] bytes) => new(new MemoryStream(bytes));

    private static TaxCalculationResult Result(TaxOperation sale) => new()
    {
        TaxYear = 2025,
        ClientName = "Тест",
        Operations = [sale]
    };

    private static TaxOperation Sale(
        string tradeId,
        DateOnly date,
        decimal quantity,
        decimal matched,
        decimal expenseFx,
        decimal expenseRub,
        List<ExpenseFxLeg> legs) => new()
    {
        Id = tradeId,
        Kind = IncomeKind.SecuritySale,
        IncomeCode = "1530",
        IncomeDate = date,
        TradeId = tradeId,
        Isin = "US0378331005",
        Quantity = quantity,
        MatchedQuantity = matched,
        Currency = "USD",
        IncomeAmountFx = 500m,
        IncomeAmountRub = 50_000m,
        ExpenseAmountFx = expenseFx,
        ExpenseAmountRub = expenseRub,
        ExpenseLegs = legs,
        ExpenseTradeIds = legs.Select(x => x.TradeId!).Where(x => x is not null).ToList(),
        FinancialResultRub = 50_000m - expenseRub,
        Status = OperationStatus.Ok
    };

    private static ExpenseFxLeg Leg(
        string tradeId,
        DateOnly date,
        decimal quantity,
        decimal amountFx,
        decimal rate,
        decimal amountRub,
        bool manual = false) => new()
    {
        TradeId = tradeId,
        Date = date,
        Quantity = quantity,
        AmountFx = amountFx,
        FxRate = rate,
        AmountRub = amountRub,
        IsManual = manual
    };

    private static IXLRow? RowByTradeId(IXLWorksheet ws, string tradeId, int tradeIdColumn)
        => FindRows(ws, tradeId, tradeIdColumn).FirstOrDefault();

    private static List<IXLRow> FindRows(IXLWorksheet ws, string value, int column)
    {
        var last = ws.LastRowUsed()?.RowNumber() ?? 0;
        var rows = new List<IXLRow>();
        for (var r = 1; r <= last; r++)
        {
            if (ws.Cell(r, column).GetString() == value)
                rows.Add(ws.Row(r));
        }

        return rows;
    }
}
