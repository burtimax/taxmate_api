using System.Globalization;
using TaxMate.TaxKit.Common;
using ClosedXML.Excel;
using TaxMate.TaxKit.Models;

namespace TaxMate.TaxKit.Export;

public sealed class ExplanationExcelExporter : IExplanationExcelExporter
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    public byte[] Export(TaxCalculationResult result, string? inn = null)
    {
        using var workbook = new XLWorkbook();
        WriteSummarySheet(workbook, result, inn);
        WriteDerivativesSheet(workbook, result);
        WriteDividendsSheet(workbook, result);
        WriteSecuritiesSheet(workbook, result);
        WriteExpensePartsSheet(workbook, result);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void WriteSummarySheet(XLWorkbook workbook, TaxCalculationResult result, string? inn)
    {
        var ws = workbook.Worksheets.Add("Сводка");
        var r = 1;
        ws.Cell(r++, 1).Value = "ПОЯСНЕНИЕ К 3НДФЛ";
        ws.Cell(r++, 1).Value = $"Налоговый период: {result.TaxYear} год";
        ws.Cell(r++, 1).Value = $"Налогоплательщик: {result.ClientName}";
        ws.Cell(r++, 1).Value = $"ИНН налогоплательщика: {inn}";
        ws.Cell(r++, 1).Value = $"Брокер: {result.BrokerName}";
        ws.Cell(r++, 1).Value = $"Договор: {result.Agreement}";
        ws.Cell(r++, 1).Value = $"Период отчёта: {result.PeriodFrom} — {result.PeriodTo}";
        r++;
        ws.Cell(r++, 1).Value =
            "Расход продажи ЦБ считается по частям: каждая покупка пересчитывается курсом своей даты. Подробности — на листе «1530_Расход».";
        r++;

        ws.Cell(r, 1).Value = $"Расчет налоговой базы за {result.TaxYear} год";
        r++;

        var headers = new[]
        {
            "Описание", "Код вида дохода", "Доход", "Расход", "Комиссии",
            "Финансовый результат", "Удержано налогов", "Налоговая база", "Убыток"
        };
        for (var i = 0; i < headers.Length; i++)
            ws.Cell(r, i + 1).Value = headers[i];
        StyleHeader(ws.Range(r, 1, r, headers.Length));
        r++;

        foreach (var s in result.CodeSummaries)
        {
            ws.Cell(r, 1).Value = s.Description;
            ws.Cell(r, 2).Value = s.IncomeCode;
            ws.Cell(r, 3).Value = s.IncomeRub;
            ws.Cell(r, 4).Value = s.ExpenseRub;
            ws.Cell(r, 5).Value = s.CommissionRub;
            ws.Cell(r, 6).Value = s.FinancialResultRub;
            ws.Cell(r, 7).Value = s.TaxWithheldRub;
            ws.Cell(r, 8).Value = s.TaxBaseRub;
            ws.Cell(r, 9).Value = s.CarryForwardLossRub;
            FormatMoney(ws.Range(r, 3, r, 9));
            r++;
        }

        r += 2;
        ws.Cell(r++, 1).Value = "Данные для декларации. Раздел 2";
        var groupHeaders = new[]
        {
            "Код группы", "Описание", "Сумма доходов", "Сумма расходов",
            "Налоговая база", "Удержано налогов", "Налог 13%", "Налог 15%", "Налог к уплате"
        };
        for (var i = 0; i < groupHeaders.Length; i++)
            ws.Cell(r, i + 1).Value = groupHeaders[i];
        StyleHeader(ws.Range(r, 1, r, groupHeaders.Length));
        r++;

        foreach (var g in result.DeclarationGroups)
        {
            ws.Cell(r, 1).Value = g.GroupCode;
            ws.Cell(r, 2).Value = g.Title;
            ws.Cell(r, 3).Value = g.IncomeRub;
            ws.Cell(r, 4).Value = g.ExpenseRub;
            ws.Cell(r, 5).Value = g.TaxBaseRub;
            ws.Cell(r, 6).Value = g.TaxWithheldRub;
            ws.Cell(r, 7).Value = g.Tax13Rub;
            ws.Cell(r, 8).Value = g.Tax15Rub;
            ws.Cell(r, 9).Value = g.TaxDueRub;
            FormatMoney(ws.Range(r, 3, r, 9));
            r++;
        }

        ws.Columns().AdjustToContents();
    }

    private static void WriteDerivativesSheet(XLWorkbook workbook, TaxCalculationResult result)
    {
        var ops = result.Operations
            .Where(o => o.IncomeCode == "1533")
            .OrderBy(o => o.IncomeDate)
            .ToList();
        var ws = workbook.Worksheets.Add("1533_ПФИ");
        ws.Cell(1, 1).Value = $"{result.ClientName} {result.Agreement}";
        ws.Cell(2, 1).Value = $"Расчёт по операциям за период с {result.PeriodFrom} по {result.PeriodTo}";

        var headers = new[]
        {
            "Дата", "Описание", "Вид операции", "Trade ID", "Объем в валюте", "Валюта",
            "Курс на дату", "Объем, руб.", "Расход FX", "Дата расхода", "Курс расхода",
            "Расход, руб.", "Комиссия, руб.", "Фин. результат", "Пояснение расхода", "Статус"
        };
        for (var i = 0; i < headers.Length; i++)
            ws.Cell(4, i + 1).Value = headers[i];
        StyleHeader(ws.Range(4, 1, 4, headers.Length));

        var row = 5;
        foreach (var o in ops)
        {
            var isFixing = o.Kind == IncomeKind.Fixing;
            ws.Cell(row, 1).Value = DateParsing.FormatRu(o.IncomeDate);
            ws.Cell(row, 2).Value = o.Description;
            ws.Cell(row, 3).Value = KindLabel(o.Kind);
            ws.Cell(row, 4).Value = o.TradeId;
            ws.Cell(row, 5).Value = o.IncomeAmountFx;
            ws.Cell(row, 6).Value = o.Currency;
            ws.Cell(row, 7).Value = o.IncomeFxRate;
            ws.Cell(row, 8).Value = o.IncomeAmountRub;
            if (isFixing)
            {
                ws.Cell(row, 9).Value = "";
                ws.Cell(row, 10).Value = "";
                ws.Cell(row, 11).Value = "";
                ws.Cell(row, 12).Value = 0;
                ws.Cell(row, 15).Value = "Расхода покупки нет: Fixing — денежный результат без списания позиции.";
            }
            else
            {
                ws.Cell(row, 9).Value = o.ExpenseAmountFx;
                ws.Cell(row, 10).Value = o.ExpenseDate is null ? "" : DateParsing.FormatRu(o.ExpenseDate.Value);
                ws.Cell(row, 11).Value = o.ExpenseFxRate;
                ws.Cell(row, 12).Value = o.ExpenseAmountRub;
                ws.Cell(row, 15).Value = DerivativeExpenseNote(o);
            }

            ws.Cell(row, 13).Value = o.CommissionAmountRub;
            ws.Cell(row, 14).Value = o.FinancialResultRub;
            ws.Cell(row, 16).Value = StatusLabel(o);
            FormatMoney(ws.Range(row, 5, row, 5));
            FormatMoney(ws.Range(row, 8, row, 9));
            FormatRate(ws.Cell(row, 7));
            FormatRate(ws.Cell(row, 11));
            FormatMoney(ws.Range(row, 12, row, 14));
            if (o.Status == OperationStatus.NeedsManualExpense)
                ws.Range(row, 1, row, headers.Length).Style.Fill.BackgroundColor = XLColor.FromHtml("#FFF3CD");
            row++;
        }

        row++;
        ws.Cell(row, 1).Value = "Итого доход, руб.";
        ws.Cell(row, 2).Value = ops.Sum(x => x.IncomeAmountRub);
        FormatMoney(ws.Cell(row, 2).AsRange());
        row++;
        ws.Cell(row, 1).Value = "Итого расход, руб.";
        ws.Cell(row, 2).Value = ops.Sum(x => x.ExpenseAmountRub);
        FormatMoney(ws.Cell(row, 2).AsRange());
        row++;
        ws.Cell(row, 1).Value = "Итого фин. результат, руб.";
        ws.Cell(row, 2).Value = ops.Sum(x => x.FinancialResultRub);
        FormatMoney(ws.Cell(row, 2).AsRange());

        ws.Columns().AdjustToContents();
    }

    private static void WriteDividendsSheet(XLWorkbook workbook, TaxCalculationResult result)
    {
        var dividends = result.Operations
            .Where(o => o.Kind == IncomeKind.Dividend)
            .OrderBy(o => o.IncomeDate)
            .ToList();
        var withholdings = result.Operations
            .Where(o => o.Kind == IncomeKind.DividendTaxWithholding)
            .ToList();

        var ws = workbook.Worksheets.Add("1010_Дивиденды");
        var headers = new[]
        {
            "Дата", "Описание", "ISIN", "Выплата в валюте", "Налог в валюте", "Ставка %", "Валюта",
            "Курс", "Дивиденд, руб.", "Налог, руб.", "К доплате (оценка 13%)"
        };
        for (var i = 0; i < headers.Length; i++)
            ws.Cell(1, i + 1).Value = headers[i];
        StyleHeader(ws.Range(1, 1, 1, headers.Length));

        var row = 2;
        foreach (var o in dividends)
        {
            var tax = FindMatchingWithholding(o, withholdings);
            var taxFx = tax?.TaxWithheldFx ?? o.TaxWithheldFx;
            var taxRub = tax?.TaxWithheldRub ?? o.TaxWithheldRub;
            var estimated = Math.Max(0, Math.Round(o.IncomeAmountRub * 0.13m, 0, MidpointRounding.AwayFromZero) - Math.Round(taxRub, 0, MidpointRounding.AwayFromZero));
            ws.Cell(row, 1).Value = DateParsing.FormatRu(o.IncomeDate);
            ws.Cell(row, 2).Value = o.Description;
            ws.Cell(row, 3).Value = o.Isin;
            ws.Cell(row, 4).Value = o.IncomeAmountFx;
            ws.Cell(row, 5).Value = taxFx;
            ws.Cell(row, 6).Value = tax?.TaxRatePercent;
            ws.Cell(row, 7).Value = o.Currency;
            ws.Cell(row, 8).Value = o.IncomeFxRate;
            ws.Cell(row, 9).Value = o.IncomeAmountRub;
            ws.Cell(row, 10).Value = taxRub;
            ws.Cell(row, 11).Value = estimated;
            FormatMoney(ws.Range(row, 4, row, 5));
            FormatRate(ws.Cell(row, 8));
            FormatMoney(ws.Range(row, 9, row, 10));
            row++;
        }

        if (dividends.Count == 0)
        {
            ws.Cell(row, 1).Value = "Дивидендов в отчёте нет.";
            row++;
        }
        else
        {
            ws.Cell(row, 1).Value = "ИТОГО";
            ws.Cell(row, 1).Style.Font.Bold = true;
            ws.Cell(row, 4).Value = dividends.Sum(x => x.IncomeAmountFx);
            ws.Cell(row, 9).Value = dividends.Sum(x => x.IncomeAmountRub);
            var taxRubTotal = dividends.Sum(o =>
            {
                var tax = FindMatchingWithholding(o, withholdings);
                return tax?.TaxWithheldRub ?? o.TaxWithheldRub;
            });
            ws.Cell(row, 10).Value = taxRubTotal;
            FormatMoney(ws.Range(row, 4, row, 11));
            row++;
        }

        row += 2;
        ws.Cell(row, 1).Value = "Открытые позиции ценных бумаг в налоговую базу не входят и приведены на листе «1530_ЦБ».";

        ws.Columns().AdjustToContents();
    }

    private static TaxOperation? FindMatchingWithholding(TaxOperation dividend, List<TaxOperation> withholdings)
    {
        return withholdings.FirstOrDefault(t =>
                   t.IncomeDate == dividend.IncomeDate &&
                   string.Equals(t.Currency, dividend.Currency, StringComparison.OrdinalIgnoreCase) &&
                   !string.IsNullOrWhiteSpace(dividend.Isin) &&
                   string.Equals(t.Isin, dividend.Isin, StringComparison.OrdinalIgnoreCase))
               ?? withholdings.FirstOrDefault(t =>
                   t.IncomeDate == dividend.IncomeDate &&
                   string.Equals(t.Currency, dividend.Currency, StringComparison.OrdinalIgnoreCase));
    }

    private static void WriteSecuritiesSheet(XLWorkbook workbook, TaxCalculationResult result)
    {
        var ops = result.Operations
            .Where(o => o.IncomeCode is "1530" or "1531")
            .OrderBy(o => o.IncomeDate)
            .ToList();
        var ws = workbook.Worksheets.Add("1530_ЦБ");
        ws.Cell(1, 1).Value = "Операции с ценными бумагами. Итог расхода продажи — сумма частей с листа «1530_Расход».";
        ws.Cell(1, 1).Style.Font.Bold = true;

        var headers = new[]
        {
            "Дата", "Вид операции", "Код", "Описание", "ISIN", "Trade ID", "Venue",
            "Продано, шт.", "Найдено, шт.",
            "Доход FX", "Валюта", "Курс дохода", "Доход руб",
            "Расход FX", "Дата покупки", "Курс покупки", "Расход руб",
            "Комиссия руб", "Фин. результат", "Источник расхода", "Статус", "Ручной расход"
        };
        const int headerRow = 3;
        for (var i = 0; i < headers.Length; i++)
            ws.Cell(headerRow, i + 1).Value = headers[i];
        StyleHeader(ws.Range(headerRow, 1, headerRow, headers.Length));

        var row = headerRow + 1;
        foreach (var o in ops)
        {
            ws.Cell(row, 1).Value = DateParsing.FormatRu(o.IncomeDate);
            ws.Cell(row, 2).Value = KindLabel(o.Kind);
            ws.Cell(row, 3).Value = o.IncomeCode;
            ws.Cell(row, 4).Value = o.Description;
            ws.Cell(row, 5).Value = o.Isin;
            ws.Cell(row, 6).Value = o.TradeId;
            ws.Cell(row, 7).Value = o.Venue;
            if (o.Kind == IncomeKind.SecuritySale)
            {
                SetQuantity(ws.Cell(row, 8), o.Quantity);
                SetQuantity(ws.Cell(row, 9), o.MatchedQuantity);
            }

            ws.Cell(row, 10).Value = o.IncomeAmountFx;
            ws.Cell(row, 11).Value = o.Currency;
            ws.Cell(row, 12).Value = o.IncomeFxRate;
            ws.Cell(row, 13).Value = o.IncomeAmountRub;
            ws.Cell(row, 14).Value = o.ExpenseAmountFx;
            ws.Cell(row, 15).Value = PurchaseDateLabel(o);
            var purchaseRate = PurchaseRateLabel(o);
            if (purchaseRate is decimal rate)
                ws.Cell(row, 16).Value = rate;
            else if (purchaseRate is string rateLabel)
                ws.Cell(row, 16).Value = rateLabel;
            ws.Cell(row, 17).Value = o.ExpenseAmountRub;
            ws.Cell(row, 18).Value = o.CommissionAmountRub;
            ws.Cell(row, 19).Value = o.FinancialResultRub;
            ws.Cell(row, 20).Value = ExpenseSourceLabel(o);
            ws.Cell(row, 21).Value = StatusLabel(o);
            ws.Cell(row, 22).Value = o.ExpenseIsManual ? "да" : "";
            FormatMoney(ws.Range(row, 10, row, 10));
            FormatRate(ws.Cell(row, 12));
            FormatMoney(ws.Range(row, 13, row, 14));
            if (o.ExpenseFxRate is not null && !HasMultipleExpenseParts(o))
                FormatRate(ws.Cell(row, 16));
            FormatMoney(ws.Range(row, 17, row, 19));
            if (o.Status == OperationStatus.NeedsManualExpense)
                ws.Range(row, 1, row, headers.Length).Style.Fill.BackgroundColor = XLColor.FromHtml("#FFF3CD");
            row++;
        }

        if (result.OpenPositions.Count > 0)
        {
            row += 2;
            ws.Cell(row, 1).Value = "Открытые позиции (перенос на следующий год, без налоговой базы)";
            ws.Cell(row, 1).Style.Font.Bold = true;
            row++;
            var openHeaders = new[]
            {
                "ISIN", "Trade ID", "Тикер", "Вид", "Остаток, шт.", "Дата покупки", "Валюта",
                "Себестоимость FX", "Комиссия FX", "Код"
            };
            for (var i = 0; i < openHeaders.Length; i++)
                ws.Cell(row, i + 1).Value = openHeaders[i];
            StyleHeader(ws.Range(row, 1, row, openHeaders.Length));
            row++;
            foreach (var p in result.OpenPositions)
            {
                ws.Cell(row, 1).Value = p.InstrumentKey;
                ws.Cell(row, 2).Value = p.TradeId;
                ws.Cell(row, 3).Value = p.Ticker;
                ws.Cell(row, 4).Value = AssetKindLabel(p.AssetKind);
                SetQuantity(ws.Cell(row, 5), p.QuantityRemaining);
                ws.Cell(row, 6).Value = DateParsing.FormatRu(p.PurchaseDate);
                ws.Cell(row, 7).Value = p.Currency;
                ws.Cell(row, 8).Value = p.PurchaseCostFx;
                ws.Cell(row, 9).Value = p.CommissionFx;
                ws.Cell(row, 10).Value = p.TaxCodeHint;
                FormatMoney(ws.Range(row, 8, row, 9));
                row++;
            }
        }

        WriteSecuritiesSheetTotals(ws, ops, ref row);

        ws.Columns().AdjustToContents();
        ws.SheetView.FreezeRows(headerRow);
    }

    private static void WriteExpensePartsSheet(XLWorkbook workbook, TaxCalculationResult result)
    {
        var sales = result.Operations
            .Where(o => o.IncomeCode is "1530" or "1531")
            .OrderBy(o => o.IncomeDate)
            .ThenBy(o => o.TradeId)
            .ToList();
        var ws = workbook.Worksheets.Add("1530_Расход");
        ws.Cell(1, 1).Value =
            "Расходные части продаж ЦБ. Каждая покупка пересчитана курсом своей даты. Итог продажи равен сумме её частей.";
        ws.Cell(1, 1).Style.Font.Bold = true;

        var expenseHeaders = new[]
        {
            "Дата продажи", "Trade ID продажи", "ISIN", "Продано, шт.", "Найдено, шт.",
            "№ части", "Источник", "Trade ID покупки", "Дата покупки", "Количество, шт.",
            "Сумма FX", "Валюта", "Курс ЦБ", "Расход, руб.", "Формула"
        };
        const int expenseHeaderRow = 3;
        for (var i = 0; i < expenseHeaders.Length; i++)
            ws.Cell(expenseHeaderRow, i + 1).Value = expenseHeaders[i];
        StyleHeader(ws.Range(expenseHeaderRow, 1, expenseHeaderRow, expenseHeaders.Length));

        var row = expenseHeaderRow + 1;
        var expenseRubTotal = 0m;
        foreach (var sale in sales.Where(o => o.Kind == IncomeKind.SecuritySale || o.ExpenseLegs.Count > 0))
        {
            if (sale.ExpenseLegs.Count == 0)
            {
                WriteExpensePartRow(ws, row, sale, 0, null);
                if (sale.Status == OperationStatus.NeedsManualExpense)
                    ws.Range(row, 1, row, expenseHeaders.Length).Style.Fill.BackgroundColor = XLColor.FromHtml("#FFF3CD");
                row++;
                continue;
            }

            var partNo = 1;
            foreach (var leg in sale.ExpenseLegs)
            {
                WriteExpensePartRow(ws, row, sale, partNo, leg);
                expenseRubTotal += leg.AmountRub;
                if (sale.Status == OperationStatus.NeedsManualExpense)
                    ws.Range(row, 1, row, expenseHeaders.Length).Style.Fill.BackgroundColor = XLColor.FromHtml("#FFF3CD");
                row++;
                partNo++;
            }
        }

        row++;
        ws.Cell(row, 1).Value = "Итого расходных частей, руб.";
        ws.Cell(row, 1).Style.Font.Bold = true;
        ws.Cell(row, 2).Value = Math.Round(expenseRubTotal, 2, MidpointRounding.AwayFromZero);
        FormatMoney(ws.Cell(row, 2).AsRange());
        row += 2;

        ws.Cell(row, 1).Value =
            "Комиссии. Комиссия покупки берётся на дату покупки, комиссия продажи — на дату продажи. Итог операции равен сумме частей.";
        ws.Cell(row, 1).Style.Font.Bold = true;
        row++;
        var commissionHeaders = new[]
        {
            "Дата операции", "Вид операции", "Trade ID операции", "ISIN",
            "№ части", "Дата курса", "Сумма FX", "Валюта", "Курс ЦБ", "Комиссия, руб.", "Формула"
        };
        for (var i = 0; i < commissionHeaders.Length; i++)
            ws.Cell(row, i + 1).Value = commissionHeaders[i];
        StyleHeader(ws.Range(row, 1, row, commissionHeaders.Length));
        row++;

        var commissionRubTotal = 0m;
        foreach (var op in sales.Where(o => o.CommissionAmountRub != 0 || o.CommissionLegs.Count > 0 || o.CommissionFx is > 0))
        {
            var legs = CommissionParts(op);
            var partNo = 1;
            foreach (var leg in legs)
            {
                ws.Cell(row, 1).Value = DateParsing.FormatRu(op.IncomeDate);
                ws.Cell(row, 2).Value = KindLabel(op.Kind);
                ws.Cell(row, 3).Value = op.TradeId;
                ws.Cell(row, 4).Value = op.Isin;
                ws.Cell(row, 5).Value = partNo;
                ws.Cell(row, 6).Value = DateParsing.FormatRu(leg.Date);
                ws.Cell(row, 7).Value = leg.AmountFx;
                ws.Cell(row, 8).Value = op.Currency;
                if (leg.FxRate is not null)
                {
                    ws.Cell(row, 9).Value = leg.FxRate;
                    FormatRate(ws.Cell(row, 9));
                }
                ws.Cell(row, 10).Value = leg.AmountRub;
                ws.Cell(row, 11).Value = Formula(leg.AmountFx, leg.FxRate, leg.AmountRub);
                FormatFx(ws.Cell(row, 7));
                FormatMoney(ws.Range(row, 10, row, 10));
                commissionRubTotal += leg.AmountRub;
                row++;
                partNo++;
            }
        }

        row++;
        ws.Cell(row, 1).Value = "Итого комиссий по частям, руб.";
        ws.Cell(row, 1).Style.Font.Bold = true;
        ws.Cell(row, 2).Value = Math.Round(commissionRubTotal, 2, MidpointRounding.AwayFromZero);
        FormatMoney(ws.Cell(row, 2).AsRange());

        ws.Columns().AdjustToContents();
        ws.SheetView.FreezeRows(expenseHeaderRow);
    }

    private static void WriteExpensePartRow(IXLWorksheet ws, int row, TaxOperation sale, int partNo, ExpenseFxLeg? leg)
    {
        ws.Cell(row, 1).Value = DateParsing.FormatRu(sale.IncomeDate);
        ws.Cell(row, 2).Value = sale.TradeId;
        ws.Cell(row, 3).Value = sale.Isin;
        SetQuantity(ws.Cell(row, 4), sale.Quantity);
        SetQuantity(ws.Cell(row, 5), sale.MatchedQuantity);
        if (leg is null)
        {
            ws.Cell(row, 6).Value = "";
            ws.Cell(row, 7).Value = "не найден";
            ws.Cell(row, 15).Value = sale.StatusMessage ?? "Покупка не найдена, расход нужно указать вручную.";
            return;
        }

        ws.Cell(row, 6).Value = partNo;
        ws.Cell(row, 7).Value = leg.IsManual ? "вручную" : "FIFO";
        ws.Cell(row, 8).Value = leg.TradeId;
        ws.Cell(row, 9).Value = DateParsing.FormatRu(leg.Date);
        SetQuantity(ws.Cell(row, 10), leg.Quantity);
        ws.Cell(row, 11).Value = leg.AmountFx;
        ws.Cell(row, 12).Value = sale.Currency;
        if (leg.FxRate is not null)
        {
            ws.Cell(row, 13).Value = leg.FxRate;
            FormatRate(ws.Cell(row, 13));
        }
        ws.Cell(row, 14).Value = leg.AmountRub;
        ws.Cell(row, 15).Value = Formula(leg.AmountFx, leg.FxRate, leg.AmountRub);
        FormatFx(ws.Cell(row, 11));
        FormatMoney(ws.Range(row, 14, row, 14));
    }

    private static List<CommissionPart> CommissionParts(TaxOperation op)
    {
        if (op.CommissionLegs.Count > 0)
        {
            var sameDate = op.CommissionLegs.Select(x => x.Date).Distinct().Count() <= 1;
            return op.CommissionLegs
                .Where(x => x.AmountFx > 0)
                .Select(leg =>
                {
                    var rate = leg.FxRate ?? (sameDate ? op.CommissionFxRate : null);
                    var rub = leg.AmountRub;
                    if (rub == 0 && rate is not null)
                        rub = Math.Round(leg.AmountFx * rate.Value, 2, MidpointRounding.AwayFromZero);
                    return new CommissionPart(leg.Date, leg.AmountFx, rate, rub);
                })
                .ToList();
        }

        if (op.CommissionFx is > 0 || op.CommissionAmountRub != 0)
        {
            var date = op.CommissionDate ?? op.IncomeDate;
            return
            [
                new CommissionPart(date, op.CommissionFx ?? 0, op.CommissionFxRate, op.CommissionAmountRub)
            ];
        }

        return [];
    }

    /// <summary>
    /// Итоги листа 1530_ЦБ (как в пояснении): доход, расходы на приобретение, комиссии, финрезультат.
    /// </summary>
    private static void WriteSecuritiesSheetTotals(IXLWorksheet ws, List<TaxOperation> ops, ref int row)
    {
        var income = Math.Round(ops.Sum(o => o.IncomeAmountRub), 2, MidpointRounding.AwayFromZero);
        var expense = Math.Round(ops.Sum(o => o.ExpenseAmountRub), 2, MidpointRounding.AwayFromZero);
        var commission = Math.Round(ops.Sum(o => o.CommissionAmountRub), 2, MidpointRounding.AwayFromZero);
        var financial = Math.Round(income - expense - commission, 2, MidpointRounding.AwayFromZero);

        var codes = ops.Select(o => o.IncomeCode).Distinct().OrderBy(x => x).ToList();
        var codeLabel = codes.Count == 0 ? "1530" : string.Join("/", codes);

        row += 2;
        ws.Cell(row, 1).Value = $"Сводка по листу ЦБ ({codeLabel})";
        ws.Cell(row, 1).Style.Font.Bold = true;
        row++;

        WriteBoldLabelMoney(ws, ref row, $"Сумма дохода по ЦБ ({codeLabel}), руб.", income);
        WriteBoldLabelMoney(ws, ref row, "Расходы на приобретение, руб.(код 201)", -expense);
        WriteBoldLabelMoney(ws, ref row, "Комиссии, руб.", -commission);

        var resultLabel = financial < 0
            ? "Итого УБЫТОК, руб."
            : financial > 0
                ? "Итого ПРИБЫЛЬ, руб."
                : "Итого фин. результат, руб.";
        WriteBoldLabelMoney(ws, ref row, resultLabel, financial);
    }

    private static void WriteBoldLabelMoney(IXLWorksheet ws, ref int row, string label, decimal value)
    {
        ws.Cell(row, 1).Value = label;
        ws.Cell(row, 1).Style.Font.Bold = true;
        ws.Cell(row, 2).Value = value;
        FormatMoney(ws.Cell(row, 2).AsRange());
        row++;
    }

    private static bool HasMultipleExpenseParts(TaxOperation op)
        => op.ExpenseLegs.Count > 1 || op.ExpenseLegs.Select(x => x.Date).Distinct().Skip(1).Any();

    private static string PurchaseDateLabel(TaxOperation op)
    {
        if (HasMultipleExpenseParts(op))
            return "несколько дат";
        if (op.ExpenseLegs.Count == 1)
            return DateParsing.FormatRu(op.ExpenseLegs[0].Date);
        return op.ExpenseDate is null ? "" : DateParsing.FormatRu(op.ExpenseDate.Value);
    }

    private static object? PurchaseRateLabel(TaxOperation op)
    {
        if (HasMultipleExpenseParts(op))
            return "по частям";
        if (op.ExpenseLegs.Count == 1 && op.ExpenseLegs[0].FxRate is not null)
            return op.ExpenseLegs[0].FxRate;
        return op.ExpenseFxRate;
    }

    private static string ExpenseSourceLabel(TaxOperation op)
    {
        if (op.Kind != IncomeKind.SecuritySale && op.ExpenseLegs.Count == 0)
            return op.Kind == IncomeKind.BrokerFee ? "комиссия обслуживания" : "";

        var fifo = op.ExpenseLegs.Count(x => !x.IsManual);
        var manual = op.ExpenseLegs.Count(x => x.IsManual);
        if (fifo > 0 && manual > 0) return "FIFO и вручную";
        if (manual > 0 || op.ExpenseIsManual) return "вручную";
        if (fifo > 0) return "FIFO";
        if (op.Status == OperationStatus.NeedsManualExpense) return "не найден";
        return "";
    }

    private static string DerivativeExpenseNote(TaxOperation op)
    {
        if (op.ExpenseTradeIds.Count > 0)
            return $"Расход открытия: {string.Join(", ", op.ExpenseTradeIds)}.";
        if (op.ExpenseDate is not null)
            return $"Расход на дату открытия {DateParsing.FormatRu(op.ExpenseDate.Value)}.";
        return op.Status == OperationStatus.NeedsManualExpense
            ? "Расход открытия не найден."
            : "";
    }

    private static string StatusLabel(TaxOperation op)
    {
        if (!string.IsNullOrWhiteSpace(op.StatusMessage))
            return TrimQuantityNoise(op.StatusMessage!);
        return op.Status switch
        {
            OperationStatus.Ok => "Рассчитано",
            OperationStatus.NeedsManualExpense => "Нужен ручной расход",
            OperationStatus.Warning => "Предупреждение",
            _ => op.Status.ToString()
        };
    }

    private static string KindLabel(IncomeKind kind) => kind switch
    {
        IncomeKind.Fixing => "Fixing",
        IncomeKind.DerivativeClose => "Закрытие ПФИ",
        IncomeKind.Dividend => "Дивиденд",
        IncomeKind.DividendTaxWithholding => "Удержание налога",
        IncomeKind.Coupon => "Купон",
        IncomeKind.SecuritySale => "Продажа ЦБ",
        IncomeKind.SecurityPurchase => "Покупка ЦБ",
        IncomeKind.BrokerFee => "Комиссия обслуживания",
        _ => kind.ToString()
    };

    private static string AssetKindLabel(string? assetKind)
        => string.Equals(assetKind, "share", StringComparison.OrdinalIgnoreCase) ? "акция" : assetKind ?? "";

    private static string Formula(decimal amountFx, decimal? rate, decimal amountRub)
    {
        if (rate is null)
            return "";
        return $"{amountFx.ToString("#,##0.00######", Ru)} × {rate.Value.ToString("#,##0.######", Ru)} = {amountRub.ToString("#,##0.00", Ru)}";
    }

    private static void SetQuantity(IXLCell cell, decimal? value)
    {
        if (value is null) return;
        cell.Value = value.Value;
        cell.Style.NumberFormat.Format = value.Value == decimal.Truncate(value.Value) ? "0" : "0.########";
    }

    private static string TrimQuantityNoise(string message)
        => System.Text.RegularExpressions.Regex.Replace(message, @"\d+\.\d+", match =>
        {
            if (!decimal.TryParse(match.Value, System.Globalization.NumberStyles.Number, CultureInfo.InvariantCulture, out var value))
                return match.Value;
            return value.ToString("0.########", CultureInfo.InvariantCulture);
        });

    private static void StyleHeader(IXLRange range)
    {
        range.Style.Font.Bold = true;
        range.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8EEF2");
    }

    private static void FormatMoney(IXLRange range)
    {
        range.Style.NumberFormat.Format = "#,##0.00";
    }

    private static void FormatFx(IXLCell cell)
    {
        cell.Style.NumberFormat.Format = "#,##0.00######";
    }

    private static void FormatRate(IXLCell cell)
    {
        cell.Style.NumberFormat.Format = "#,##0.00####";
    }

    private sealed record CommissionPart(DateOnly Date, decimal AmountFx, decimal? FxRate, decimal AmountRub);
}
