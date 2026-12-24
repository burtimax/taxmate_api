using System.Globalization;
using System.Text.RegularExpressions;
using TaxMate.Core.Abstractions;
using TaxMate.Modules.UltimaBcs.Domain;
using TaxMate.TaxKit.Common;
using TaxMate.TaxKit.Models;

namespace TaxMate.Modules.UltimaBcs.Application.Tax;

public sealed class UltimaBcsTaxCalculator
{
    private static readonly Regex TradeIdRegex = new(@"№\s*(?<id>F[A-Z0-9]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly HashSet<string> ExchangeVenues = new(StringComparer.OrdinalIgnoreCase)
    {
        "NASDAQ", "NYSE", "AMEX", "LSE", "HKEX", "XETRA", "EURONEXT", "TSX", "ASX"
    };

    public async Task<TaxCalculationResult> CalculateAsync(
        UltimaBcsReportDocument document,
        IFxRateService fx,
        IReadOnlyList<ManualAdjustment>? manualExpenses = null,
        IReadOnlyList<PriorSecurityLot>? priorLots = null,
        CancellationToken ct = default)
    {
        var ops = new List<TaxOperation>();
        var issues = new List<string>();
        var consumptions = new List<LotConsumption>();
        var adjustments = (manualExpenses ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x.OperationId))
            .ToList();
        var manualMap = adjustments
            .GroupBy(x => x.OperationId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);

        BuildCashIncomeOperations(document, ops, issues);
        var openPositions = BuildSecuritySaleOperations(document, ops, issues, manualMap, priorLots, consumptions);

        foreach (var op in ops.Where(o => o.Kind == IncomeKind.DerivativeClose))
            ApplyDerivativeClose(document, op, priorLots, consumptions, issues);

        openPositions.AddRange(BuildDerivativeOpenPositions(document, priorLots));

        foreach (var adj in adjustments.Where(a => a.IsNew))
        {
            if (ops.Any(o => string.Equals(o.Id, adj.OperationId, StringComparison.OrdinalIgnoreCase)))
                continue;
            var created = CreateManualOperation(adj, issues);
            if (created is not null)
                ops.Add(created);
        }

        foreach (var op in ops)
        {
            if (manualMap.TryGetValue(op.Id, out var manual))
                ApplyManualAdjustment(op, manual);
        }

        var rateRequests = CollectRateRequests(ops, manualMap);
        await fx.EnsureRatesAsync(rateRequests, ct);

        ApplyFxAndExpenses(ops, fx, issues);
        AttachPurchaseFxHints(ops, fx);
        AllocateUnallocatedBrokerFees(ops, issues);

        var taxYear = ResolveTaxYear(document);
        var codeSummaries = BuildCodeSummaries(ops);
        var groups = BuildDeclarationGroups(codeSummaries, taxYear);

        return new TaxCalculationResult
        {
            ReportTypeId = ReportTypeIds.UltimaBcs,
            ClientName = document.Client,
            Agreement = document.Agreement,
            BrokerName = document.BrokerName,
            PeriodFrom = document.PeriodFrom,
            PeriodTo = document.PeriodTo,
            TaxYear = taxYear,
            Operations = ops.OrderBy(o => o.IncomeDate).ThenBy(o => o.IncomeCode).ToList(),
            CodeSummaries = codeSummaries,
            DeclarationGroups = groups,
            OpenPositions = openPositions,
            PriorLotConsumptions = consumptions,
            Issues = issues
        };
    }

    private static void BuildCashIncomeOperations(
        UltimaBcsReportDocument document,
        List<TaxOperation> ops,
        List<string> issues)
    {
        var transfers = document.CashTransfers;
        for (var i = 0; i < transfers.Count; i++)
        {
            var t = transfers[i];
            if (!string.Equals(t.Type, "Credit", StringComparison.OrdinalIgnoreCase))
                continue;

            var details = t.Details ?? "";
            var date = DateParsing.ParseRu(t.Date);
            if (date is null || t.Amount is null || string.IsNullOrWhiteSpace(t.Currency))
            {
                issues.Add($"Пропущена строка cash transfer: {t.Date} {details}");
                continue;
            }

            var tradeId = ExtractTradeId(details);
            var currency = t.Currency!;

            if (details.StartsWith("Fixing", StringComparison.OrdinalIgnoreCase))
            {
                ops.Add(CreateOp(
                    id: $"fixing-{i}-{tradeId ?? date.Value.ToString("yyyyMMdd")}",
                    kind: IncomeKind.Fixing,
                    code: "1533",
                    date: date.Value,
                    currency: currency,
                    description: details,
                    tradeId: tradeId,
                    incomeFx: t.Amount.Value));
                continue;
            }

            if (details.Contains("Early termination", StringComparison.OrdinalIgnoreCase) ||
                details.StartsWith("Execution", StringComparison.OrdinalIgnoreCase))
            {
                ops.Add(CreateOp(
                    id: $"deriv-close-{i}-{tradeId ?? date.Value.ToString("yyyyMMdd")}",
                    kind: IncomeKind.DerivativeClose,
                    code: "1533",
                    date: date.Value,
                    currency: currency,
                    description: details,
                    tradeId: tradeId,
                    incomeFx: t.Amount.Value));
                continue;
            }

            if (details.Contains("Dividend Payment", StringComparison.OrdinalIgnoreCase) &&
                !details.Contains("Tax on Dividend", StringComparison.OrdinalIgnoreCase))
            {
                ops.Add(CreateOp(
                    id: $"div-{i}-{date.Value:yyyyMMdd}",
                    kind: IncomeKind.Dividend,
                    code: "1010",
                    date: date.Value,
                    currency: currency,
                    description: details,
                    incomeFx: t.Amount.Value,
                    isin: ExtractIsin(details),
                    ticker: ExtractTicker(details)));
                continue;
            }

            if (details.Contains("coupon", StringComparison.OrdinalIgnoreCase) &&
                !details.Contains("OTC Equity Derivative", StringComparison.OrdinalIgnoreCase) &&
                !details.Contains("Trade settlement", StringComparison.OrdinalIgnoreCase))
            {
                ops.Add(CreateOp(
                    id: $"coupon-{i}-{date.Value:yyyyMMdd}",
                    kind: IncomeKind.Coupon,
                    code: "1530",
                    date: date.Value,
                    currency: currency,
                    description: details,
                    incomeFx: t.Amount.Value));
            }
        }

        AddDividendTaxWithholdingOperations(transfers, ops, issues);
        AddMonthlyMaintenanceFeeOperations(transfers, ops, issues);
    }

    private static void AddDividendTaxWithholdingOperations(
        List<CashTransfer> transfers,
        List<TaxOperation> ops,
        List<string> issues)
    {
        for (var i = 0; i < transfers.Count; i++)
        {
            var t = transfers[i];
            if (!string.Equals(t.Type, "Debit", StringComparison.OrdinalIgnoreCase))
                continue;

            var details = t.Details ?? "";
            if (!details.Contains("Tax on Dividend", StringComparison.OrdinalIgnoreCase))
                continue;

            var date = DateParsing.ParseRu(t.Date);
            if (date is null || t.Amount is null || string.IsNullOrWhiteSpace(t.Currency))
            {
                issues.Add($"Пропущено удержание налога: {t.Date} {details}");
                continue;
            }

            var op = CreateOp(
                id: $"div-tax-{i}-{date.Value:yyyyMMdd}",
                kind: IncomeKind.DividendTaxWithholding,
                code: "1010",
                date: date.Value,
                currency: t.Currency!,
                description: details,
                incomeFx: 0,
                taxWithheldFx: t.Amount.Value,
                isin: ExtractIsin(details),
                ticker: ExtractTickerFromTaxDetails(details));
            op.TaxWithheldDate = date.Value;
            op.TaxRatePercent = ExtractTaxRatePercent(details);
            ops.Add(op);
        }
    }

    private static void AddMonthlyMaintenanceFeeOperations(
        List<CashTransfer> transfers,
        List<TaxOperation> ops,
        List<string> issues)
    {
        for (var i = 0; i < transfers.Count; i++)
        {
            var t = transfers[i];
            if (!string.Equals(t.Type, "Debit", StringComparison.OrdinalIgnoreCase))
                continue;

            var details = t.Details ?? "";
            if (!details.Contains("Fee Monthly maintenance of securities portfolio", StringComparison.OrdinalIgnoreCase))
                continue;

            var date = DateParsing.ParseRu(t.Date);
            if (date is null || t.Amount is null || string.IsNullOrWhiteSpace(t.Currency))
            {
                issues.Add($"Пропущена комиссия обслуживания: {t.Date} {details}");
                continue;
            }

            ops.Add(CreateOp(
                id: $"maint-{i}-{date.Value:yyyyMMdd}",
                kind: IncomeKind.BrokerFee,
                code: "",
                date: date.Value,
                currency: t.Currency!,
                description: details,
                incomeFx: 0,
                commissionFx: t.Amount.Value));
        }
    }

    private static List<OpenPositionCarry> BuildSecuritySaleOperations(
        UltimaBcsReportDocument document,
        List<TaxOperation> ops,
        List<string> issues,
        Dictionary<string, ManualAdjustment> manualMap,
        IReadOnlyList<PriorSecurityLot>? priorLots,
        List<LotConsumption> consumptions)
    {
        var yearBuys = document.SecurityTransfers
            .Where(x => string.Equals(x.OperationType, "Buy", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(x.OperationType, "Purchase", StringComparison.OrdinalIgnoreCase))
            .Select(x => new WorkingLot(x, fromDb: false))
            .Where(x => x.RemainingQty > 0 && !string.IsNullOrWhiteSpace(x.Isin))
            .OrderBy(x => x.Date)
            .ToList();

        var dbLots = (priorLots ?? [])
            .Where(x => x.RemainingQty > 0 &&
                        !string.IsNullOrWhiteSpace(x.InstrumentKey) &&
                        !string.Equals(x.AssetKind, "derivative", StringComparison.OrdinalIgnoreCase))
            .Select(x => new WorkingLot(x))
            .OrderBy(x => x.Date)
            .ToList();

        // FIFO по дате покупки: лоты года и открытые из БД в общем пуле
        var fifoPool = yearBuys.Concat(dbLots).OrderBy(x => x.Date).ToList();

        var sells = document.SecurityTransfers
            .Where(x => string.Equals(x.OperationType, "Sell", StringComparison.OrdinalIgnoreCase))
            .ToList();

        for (var i = 0; i < sells.Count; i++)
        {
            var sell = sells[i];
            var tradeDate = DateParsing.ParseRu(sell.TradeDate);
            var paymentDate = DateParsing.ParseRu(sell.PaymentDate) ?? tradeDate;
            if (paymentDate is null || sell.Amount is null || string.IsNullOrWhiteSpace(sell.Currency))
            {
                issues.Add($"Пропущена продажа ЦБ: {sell.TradeDate} {sell.Isin}");
                continue;
            }

            var code = ResolveSecurityIncomeCode(sell.Venue);
            var id = $"sell-{i}-{sell.Isin}-{paymentDate.Value:yyyyMMdd}";
            var qty = sell.Quantity ?? 0m;
            decimal matchedQty = 0;
            decimal expenseFx = 0;
            decimal commissionFromLots = 0;
            DateOnly? expenseDate = null;
            string? expenseCurrency = null;
            var matched = false;
            var expenseTradeIds = new List<string>();
            var expenseLegs = new List<ExpenseFxLeg>();
            var commissionLegs = new List<CommissionFxLeg>();

            if (qty > 0 && !string.IsNullOrWhiteSpace(sell.Isin))
            {
                foreach (var lot in fifoPool.Where(b =>
                             string.Equals(b.Isin, sell.Isin, StringComparison.OrdinalIgnoreCase) &&
                             b.RemainingQty > 0 &&
                             b.Date <= paymentDate.Value))
                {
                    var take = Math.Min(lot.RemainingQty, qty - matchedQty);
                    if (take <= 0) break;

                    var lotExpenseFx = lot.UnitCost * take;
                    expenseFx += lotExpenseFx;
                    var lotCommission = lot.CommissionPerUnit * take;
                    commissionFromLots += lotCommission;
                    if (lotCommission > 0)
                        commissionLegs.Add(new CommissionFxLeg { AmountFx = lotCommission, Date = lot.Date });
                    lot.RemainingQty -= take;
                    matchedQty += take;
                    expenseDate ??= lot.Date;
                    expenseCurrency ??= lot.Currency;
                    matched = true;
                    expenseLegs.Add(new ExpenseFxLeg
                    {
                        TradeId = lot.TradeId,
                        Date = lot.Date,
                        Quantity = take,
                        AmountFx = lotExpenseFx
                    });
                    if (!string.IsNullOrWhiteSpace(lot.TradeId) &&
                        !expenseTradeIds.Contains(lot.TradeId, StringComparer.OrdinalIgnoreCase))
                        expenseTradeIds.Add(lot.TradeId);

                    if (lot.FromDb && lot.LotId is Guid lotId)
                    {
                        var existing = consumptions.FirstOrDefault(c => c.LotId == lotId);
                        if (existing is null)
                            consumptions.Add(new LotConsumption { LotId = lotId, QuantityConsumed = take });
                        else
                            existing.QuantityConsumed += take;
                    }

                    if (matchedQty >= qty) break;
                }
            }

            var sellCommission = sell.Commission ?? 0m;
            if (sellCommission > 0)
                commissionLegs.Add(new CommissionFxLeg { AmountFx = sellCommission, Date = paymentDate.Value });

            var needsManual = !matched || matchedQty < qty;

            var op = CreateOp(
                id: id,
                kind: IncomeKind.SecuritySale,
                code: code,
                date: paymentDate.Value,
                currency: sell.Currency!,
                description: $"{sell.AssetType} Sell {sell.Issuer ?? sell.Isin} qty={sell.Quantity}",
                tradeId: sell.TradeId,
                incomeFx: sell.Amount.Value,
                isin: sell.Isin,
                ticker: sell.Issuer,
                venue: sell.Venue,
                quantity: sell.Quantity,
                commissionFx: sellCommission + commissionFromLots);

            op.CommissionLegs = commissionLegs;
            op.ExpenseLegs = expenseLegs;
            if (matchedQty > 0)
                op.MatchedQuantity = matchedQty;

            if (matched && expenseFx > 0)
            {
                op.ExpenseAmountFx = expenseFx;
                op.ExpenseDate = expenseDate;
                op.ExpenseTradeIds = expenseTradeIds;
                if (!string.IsNullOrWhiteSpace(expenseCurrency))
                    op.Currency = sell.Currency!;
            }

            if (needsManual && matchedQty > 0 && qty > 0 && matchedQty / qty >= 0.999m)
            {
                needsManual = false;
                op.StatusMessage = null;
            }

            if (needsManual)
            {
                op.Status = OperationStatus.NeedsManualExpense;
                op.StatusMessage = matchedQty > 0
                    ? $"Найдена только часть покупки ({matchedQty} из {qty}). Укажите расходы вручную."
                    : "Покупка не найдена в отчёте и в открытых позициях. Укажите расходы вручную.";
            }

            ops.Add(op);
        }

        // Открытые позиции = остатки покупок текущего года (без НБ)
        var open = new List<OpenPositionCarry>();
        foreach (var lot in yearBuys.Where(x => x.RemainingQty > 0.0000001m))
        {
            var fraction = lot.OriginalQty > 0 ? lot.RemainingQty / lot.OriginalQty : 0;
            open.Add(new OpenPositionCarry
            {
                InstrumentKey = lot.Isin!,
                TradeId = lot.TradeId,
                Ticker = lot.Ticker,
                AssetKind = lot.AssetKind,
                QuantityRemaining = lot.RemainingQty,
                QuantityOriginal = lot.OriginalQty,
                PurchaseDate = lot.Date,
                Currency = lot.Currency,
                PurchaseCostFx = Round8(lot.PurchaseCostFx * fraction),
                CommissionFx = Round8(lot.CommissionFx * fraction),
                TaxCodeHint = lot.TaxCodeHint,
                Venue = lot.Venue
            });
        }

        return open;
    }

    private static IEnumerable<(string Currency, DateOnly Date)> CollectRateRequests(
        List<TaxOperation> ops,
        Dictionary<string, ManualAdjustment> manualMap)
    {
        foreach (var op in ops)
        {
            yield return (op.Currency, op.IncomeDate);
            if (op.ExpenseDate is not null)
                yield return (op.Currency, op.ExpenseDate.Value);
            if (op.CommissionDate is not null)
                yield return (op.Currency, op.CommissionDate.Value);

            foreach (var leg in op.CommissionLegs)
                yield return (op.Currency, leg.Date);
            foreach (var leg in op.ExpenseLegs)
                yield return (op.Currency, leg.Date);
        }

        foreach (var m in manualMap.Values)
        {
            var cur = string.IsNullOrWhiteSpace(m.Currency) ? "USD" : m.Currency!;
            if (m.IncomeDate is not null)
                yield return (cur, m.IncomeDate.Value);
            if (m.ExpenseDate is not null)
                yield return (cur, m.ExpenseDate.Value);
            foreach (var part in m.ResolveExpenseParts())
            {
                if (part.Date is not null)
                    yield return (cur, part.Date.Value);
            }
            if (m.CommissionDate is not null)
                yield return (cur, m.CommissionDate.Value);
        }
    }

    private static void ApplyFxAndExpenses(
        List<TaxOperation> ops,
        IFxRateService fx,
        List<string> issues)
    {
        foreach (var op in ops)
        {
            var incomeRate = op.IncomeFxRate ?? fx.GetRate(op.Currency, op.IncomeDate);
            if (incomeRate is null)
            {
                op.Status = op.Status == OperationStatus.NeedsManualExpense ? op.Status : OperationStatus.Warning;
                op.StatusMessage = AppendMessage(op.StatusMessage, $"Нет курса {op.Currency} на {DateParsing.FormatRu(op.IncomeDate)}");
                issues.Add(op.StatusMessage!);
            }
            else
            {
                op.IncomeFxRate = incomeRate;
                if (op.Kind == IncomeKind.DividendTaxWithholding)
                {
                    op.IncomeAmountRub = 0;
                    if (op.TaxWithheldFx is not null)
                        op.TaxWithheldRub = Round2(op.TaxWithheldFx.Value * incomeRate.Value);
                }
                else
                {
                    op.IncomeAmountRub = Round2(op.IncomeAmountFx * incomeRate.Value);
                    if (op.TaxWithheldFx is not null)
                        op.TaxWithheldRub = Round2(op.TaxWithheldFx.Value * incomeRate.Value);
                    ApplyCommissionRub(op, fx, incomeRate.Value, issues);
                }
            }

            if (op.ExpenseAmountFx is not null && op.ExpenseAmountFx > 0)
            {
                if (op.ExpenseLegs.Count > 0)
                    ApplyExpenseLegsRub(op, fx, issues);
                else
                {
                    var expenseDate = op.ExpenseDate ?? op.IncomeDate;
                    var expenseRate = op.ExpenseFxRate ?? fx.GetRate(op.Currency, expenseDate);
                    if (expenseRate is null)
                    {
                        op.Status = OperationStatus.Warning;
                        op.StatusMessage = AppendMessage(op.StatusMessage, $"Нет курса для расхода на {DateParsing.FormatRu(expenseDate)}");
                    }
                    else
                    {
                        op.ExpenseFxRate = expenseRate;
                        op.ExpenseDate = expenseDate;
                        op.ExpenseAmountRub = Round2(op.ExpenseAmountFx.Value * expenseRate.Value);
                    }
                }
            }

            if (op.Kind == IncomeKind.DividendTaxWithholding)
                op.FinancialResultRub = 0;
            else
                op.FinancialResultRub = Round2(op.IncomeAmountRub - op.ExpenseAmountRub - op.CommissionAmountRub);

            if (op.Status == OperationStatus.NeedsManualExpense)
                continue;

            if (op.Status != OperationStatus.Warning)
                op.Status = OperationStatus.Ok;
        }
    }

    private static void ApplyExpenseLegsRub(TaxOperation op, IFxRateService fx, List<string> issues)
    {
        decimal sum = 0;
        decimal? singleRate = null;
        var distinctRates = new HashSet<decimal>();
        var missingRate = false;

        foreach (var leg in op.ExpenseLegs)
        {
            if (leg.AmountFx <= 0 && leg.Quantity <= 0) continue;
            var rate = leg.FxRate ?? fx.GetRate(op.Currency, leg.Date);
            if (rate is null)
            {
                missingRate = true;
                op.Status = OperationStatus.Warning;
                op.StatusMessage = AppendMessage(
                    op.StatusMessage,
                    $"Нет курса для расхода на {DateParsing.FormatRu(leg.Date)}");
                issues.Add(op.StatusMessage!);
                continue;
            }

            leg.FxRate = rate;
            leg.AmountRub = Round2(leg.AmountFx * rate.Value);
            sum += leg.AmountRub;
            distinctRates.Add(rate.Value);
            singleRate = rate;
        }

        op.ExpenseAmountRub = sum;
        op.ExpenseDate ??= op.ExpenseLegs[0].Date;
        op.ExpenseFxRate = !missingRate && distinctRates.Count == 1 ? singleRate : null;
    }

    private static void ApplyCommissionRub(
        TaxOperation op,
        IFxRateService fx,
        decimal incomeRate,
        List<string> issues)
    {
        if (op.CommissionLegs.Count > 0)
        {
            decimal sum = 0;
            decimal? singleRate = null;
            DateOnly? singleDate = null;
            var distinctDates = new HashSet<DateOnly>();

            foreach (var leg in op.CommissionLegs)
            {
                if (leg.AmountFx <= 0) continue;
                distinctDates.Add(leg.Date);
                var rate = op.CommissionFxRate
                           ?? fx.GetRate(op.Currency, leg.Date)
                           ?? (leg.Date == op.IncomeDate ? incomeRate : null);
                if (rate is null)
                {
                    op.Status = OperationStatus.Warning;
                    op.StatusMessage = AppendMessage(
                        op.StatusMessage,
                        $"Нет курса для комиссии на {DateParsing.FormatRu(leg.Date)}");
                    issues.Add(op.StatusMessage!);
                    continue;
                }

                singleRate = rate;
                singleDate ??= leg.Date;
                leg.FxRate = rate;
                leg.AmountRub = Round2(leg.AmountFx * rate.Value);
                sum += leg.AmountRub;
            }

            op.CommissionAmountRub = Round2(sum);
            if (distinctDates.Count == 1)
            {
                op.CommissionDate = distinctDates.First();
                op.CommissionFxRate = singleRate;
            }
            else if (distinctDates.Count > 1)
            {
                op.CommissionDate = singleDate;
                if (op.CommissionFx is > 0)
                    op.CommissionFxRate = Round8(op.CommissionAmountRub / op.CommissionFx.Value);
            }

            return;
        }

        if (op.CommissionFx is not null)
        {
            var commissionDate = op.CommissionDate ?? op.IncomeDate;
            var rate = op.CommissionFxRate ?? fx.GetRate(op.Currency, commissionDate) ?? incomeRate;
            op.CommissionDate = commissionDate;
            op.CommissionFxRate = rate;
            op.CommissionAmountRub = Round2(op.CommissionFx.Value * rate);
        }
    }

    private static void AttachPurchaseFxHints(List<TaxOperation> ops, IFxRateService fx)
    {
        foreach (var op in ops.Where(o => o.ExpenseDate is not null && o.ExpenseFxRate is null))
        {
            if (op.ExpenseLegs.Select(x => x.Date).Distinct().Skip(1).Any())
                continue;
            var rate = fx.GetRate(op.Currency, op.ExpenseDate!.Value);
            if (rate is not null)
                op.ExpenseFxRate = rate;
        }
    }

    /// <summary>
    /// Закрытие ПФИ: расход = Notional×Coeff на Payment Date открытия;
    /// комиссия открытия — CommissionLegs с датой открытия (как у ЦБ).
    /// Порядок: Buy/New → prior lot → любой Buy из §3.1 (в т.ч. Execution прошлого года).
    /// </summary>
    private static void ApplyDerivativeClose(
        UltimaBcsReportDocument document,
        TaxOperation op,
        IReadOnlyList<PriorSecurityLot>? priorLots,
        List<LotConsumption> consumptions,
        List<string> issues)
    {
        if (string.IsNullOrWhiteSpace(op.TradeId))
        {
            op.Status = OperationStatus.Warning;
            op.StatusMessage = "Не найден Trade ID для сопоставления покупки ПФИ";
            issues.Add($"{op.Description}: нет Trade ID");
            return;
        }

        var purchase = FindDerivativePurchase(document, op.TradeId);
        if (purchase?.Notional is not null)
        {
            ApplyExpenseFromOtcTrade(op, purchase);
            return;
        }

        var prior = (priorLots ?? [])
            .Where(x => string.Equals(x.InstrumentKey, op.TradeId, StringComparison.OrdinalIgnoreCase) &&
                        x.RemainingQty > 0 &&
                        (string.Equals(x.AssetKind, "derivative", StringComparison.OrdinalIgnoreCase) ||
                         x.InstrumentKey.StartsWith('F')))
            .OrderBy(x => x.PurchaseDate)
            .FirstOrDefault();

        if (prior is not null)
        {
            op.ExpenseAmountFx = prior.UnitCostFx * prior.RemainingQty;
            op.ExpenseDate = prior.PurchaseDate;
            op.ExpenseTradeIds = [op.TradeId];

            var priorCommission = prior.CommissionFxPerUnit * prior.RemainingQty;
            if (priorCommission > 0)
            {
                op.CommissionFx = (op.CommissionFx ?? 0) + priorCommission;
                op.CommissionLegs.Add(new CommissionFxLeg
                {
                    AmountFx = priorCommission,
                    Date = prior.PurchaseDate
                });
            }

            var existing = consumptions.FirstOrDefault(c => c.LotId == prior.LotId);
            if (existing is null)
                consumptions.Add(new LotConsumption { LotId = prior.LotId, QuantityConsumed = prior.RemainingQty });
            else
                existing.QuantityConsumed += prior.RemainingQty;
            return;
        }

        // Fallback: в отчёте закрытия часто есть Buy+Execution с датой прошлого года и Notional.
        var anyBuy = FindAnyDerivativeBuy(document, op.TradeId);
        if (anyBuy?.Notional is not null)
        {
            ApplyExpenseFromOtcTrade(op, anyBuy);
            return;
        }

        op.Status = OperationStatus.Warning;
        op.StatusMessage = $"Не найдена покупка ПФИ в секции 3.1 / открытых позициях для {op.TradeId}";
        issues.Add(op.StatusMessage);
    }

    private static void ApplyExpenseFromOtcTrade(TaxOperation op, OtcTrade purchase)
    {
        var coefficient = purchase.ValueCoefficient ?? 1m;
        op.ExpenseAmountFx = purchase.Notional!.Value * coefficient;
        op.ExpenseDate = DateParsing.ParseRu(purchase.PaymentDate)
                         ?? DateParsing.ParseRu(purchase.TradeDate);
        op.ExpenseTradeIds = [op.TradeId!];

        var commission = purchase.Commission ?? 0m;
        if (commission > 0 && op.ExpenseDate is not null)
        {
            op.CommissionFx = (op.CommissionFx ?? 0) + commission;
            op.CommissionLegs.Add(new CommissionFxLeg
            {
                AmountFx = commission,
                Date = op.ExpenseDate.Value
            });
        }
    }

    private static OtcTrade? FindDerivativePurchase(UltimaBcsReportDocument document, string tradeId)
    {
        // Только открытие (New). Execution / Early termination — сначала ищем prior (комиссия),
        // и только потом любой Buy (FindAnyDerivativeBuy).
        return document.Trades
            .Where(t => string.Equals(t.TradeId, tradeId, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(t.BuySell, "Buy", StringComparison.OrdinalIgnoreCase) &&
                        (string.Equals(t.Kind, "New", StringComparison.OrdinalIgnoreCase) ||
                         string.IsNullOrWhiteSpace(t.Kind)))
            .OrderBy(t => DateParsing.ParseRu(t.PaymentDate) ?? DateParsing.ParseRu(t.TradeDate) ?? DateOnly.MaxValue)
            .FirstOrDefault();
    }

    /// <summary>
    /// Любая Buy в §3.1 с Notional (включая Kind=Execution) — fallback, если нет New и prior.
    /// </summary>
    private static OtcTrade? FindAnyDerivativeBuy(UltimaBcsReportDocument document, string tradeId)
    {
        return document.Trades
            .Where(t => string.Equals(t.TradeId, tradeId, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(t.BuySell, "Buy", StringComparison.OrdinalIgnoreCase) &&
                        t.Notional is not null)
            .OrderBy(t => DateParsing.ParseRu(t.PaymentDate) ?? DateParsing.ParseRu(t.TradeDate) ?? DateOnly.MaxValue)
            .FirstOrDefault();
    }

    /// <summary>
    /// Открытые ПФИ = §4.1, открытые в текущем году (есть Buy/New или settlement),
    /// с комиссией открытия. Prior-лоты прошлых лет не дублируем.
    /// </summary>
    private static List<OpenPositionCarry> BuildDerivativeOpenPositions(
        UltimaBcsReportDocument document,
        IReadOnlyList<PriorSecurityLot>? priorLots)
    {
        var priorKeys = new HashSet<string>(
            (priorLots ?? [])
                .Where(x => x.RemainingQty > 0 &&
                            (string.Equals(x.AssetKind, "derivative", StringComparison.OrdinalIgnoreCase) ||
                             x.InstrumentKey.StartsWith('F')))
                .Select(x => x.InstrumentKey),
            StringComparer.OrdinalIgnoreCase);

        var open = new List<OpenPositionCarry>();
        foreach (var pos in document.OutstandingOtcPositions)
        {
            if (string.IsNullOrWhiteSpace(pos.TradeId)) continue;
            if (priorKeys.Contains(pos.TradeId)) continue;

            var purchase = FindDerivativePurchase(document, pos.TradeId);
            var costFx = (purchase?.Notional ?? pos.Notional);
            if (costFx is null) continue;

            var coeff = purchase?.ValueCoefficient ?? pos.ValueCoefficient ?? 1m;
            var purchaseDate = DateParsing.ParseRu(purchase?.PaymentDate)
                               ?? DateParsing.ParseRu(pos.PaymentDate)
                               ?? DateParsing.ParseRu(purchase?.TradeDate)
                               ?? DateParsing.ParseRu(pos.TradeDate);
            if (purchaseDate is null) continue;

            var commission = purchase?.Commission ?? pos.Commission ?? 0m;
            var currency = purchase?.Currency ?? pos.Currency ?? "USD";
            var venue = purchase?.Venue ?? pos.Venue;

            open.Add(new OpenPositionCarry
            {
                InstrumentKey = pos.TradeId,
                TradeId = pos.TradeId,
                Ticker = purchase?.ProductName ?? purchase?.ProductType,
                AssetKind = "derivative",
                QuantityRemaining = 1m,
                QuantityOriginal = 1m,
                PurchaseDate = purchaseDate.Value,
                Currency = currency,
                PurchaseCostFx = Round8(costFx.Value * coeff),
                CommissionFx = Round8(commission),
                TaxCodeHint = "1533",
                Venue = venue
            });
        }

        return open;
    }

    private static bool HasExpenseOverride(ManualAdjustment? manual)
        => manual is not null && manual.ResolveExpenseParts().Count > 0;

    private static void ApplyManualAdjustment(TaxOperation op, ManualAdjustment manual)
    {
        if (!string.IsNullOrWhiteSpace(manual.Currency))
            op.Currency = manual.Currency!;

        if (manual.IncomeAmountFx is not null)
        {
            op.IncomeAmountFx = manual.IncomeAmountFx.Value;
            op.IncomeIsManual = true;
        }

        if (manual.IncomeDate is not null)
        {
            op.IncomeDate = manual.IncomeDate.Value;
            op.IncomeIsManual = true;
        }

        if (manual.IncomeFxRateOverride is not null)
        {
            op.IncomeFxRate = manual.IncomeFxRateOverride;
            op.IncomeIsManual = true;
        }

        if (HasExpenseOverride(manual))
            ApplyManualExpenseParts(op, manual);

        if (manual.CommissionFx is not null)
        {
            op.CommissionFx = manual.CommissionFx;
            op.CommissionDate = manual.CommissionDate ?? op.ExpenseDate ?? op.IncomeDate;
            op.CommissionLegs =
            [
                new CommissionFxLeg
                {
                    AmountFx = manual.CommissionFx.Value,
                    Date = op.CommissionDate!.Value
                }
            ];
            if (manual.CommissionFxRateOverride is not null)
                op.CommissionFxRate = manual.CommissionFxRateOverride;
            op.CommissionIsManual = true;
        }
        else if (manual.CommissionDate is not null || manual.CommissionFxRateOverride is not null)
        {
            if (manual.CommissionDate is not null)
                op.CommissionDate = manual.CommissionDate;
            if (manual.CommissionFxRateOverride is not null)
                op.CommissionFxRate = manual.CommissionFxRateOverride;
            op.CommissionIsManual = true;
        }

        if (!string.IsNullOrWhiteSpace(manual.Note))
            op.StatusMessage = manual.Note;
        else if (op.Status == OperationStatus.NeedsManualExpense)
        {
            // Сообщение о неполном покрытии уже выставлено при применении частей.
        }
        else if (op.ExpenseIsManual && string.IsNullOrWhiteSpace(op.StatusMessage))
            op.StatusMessage = op.ExpenseLegs.Any(x => !x.IsManual)
                ? "Расход дополнен вручную"
                : "Расход указан вручную";
        else if (op.IncomeIsManual || op.CommissionIsManual)
            op.StatusMessage ??= "Изменено вручную";
    }

    private static void ApplyManualExpenseParts(TaxOperation op, ManualAdjustment manual)
    {
        var parts = manual.ResolveExpenseParts();
        var legacy = manual.UsesLegacySingleExpense;
        var supplement = !legacy
            && op.Status == OperationStatus.NeedsManualExpense
            && op.ExpenseLegs.Any(x => !x.IsManual);

        if (!supplement)
        {
            op.ExpenseLegs = [];
            op.MatchedQuantity = null;
            op.ExpenseTradeIds = [];
            op.ExpenseFxRate = null;
        }

        foreach (var part in parts)
        {
            var tradeId = string.IsNullOrWhiteSpace(part.TradeId) ? null : part.TradeId.Trim();
            op.ExpenseLegs.Add(new ExpenseFxLeg
            {
                TradeId = tradeId,
                Date = part.Date!.Value,
                Quantity = part.Quantity ?? 0m,
                AmountFx = part.AmountFx!.Value,
                FxRate = legacy ? manual.ExpenseFxRateOverride : null,
                IsManual = true
            });
            if (tradeId is not null &&
                !op.ExpenseTradeIds.Contains(tradeId, StringComparer.OrdinalIgnoreCase))
                op.ExpenseTradeIds.Add(tradeId);
        }

        op.ExpenseAmountFx = op.ExpenseLegs.Sum(x => x.AmountFx);
        op.ExpenseDate = op.ExpenseLegs[0].Date;
        op.ExpenseIsManual = true;

        var manualQty = parts.Sum(x => x.Quantity ?? 0m);
        if (supplement)
            op.MatchedQuantity = (op.MatchedQuantity ?? 0m) + manualQty;
        else if (manualQty > 0m)
            op.MatchedQuantity = manualQty;
        else if (legacy && op.Quantity is not null)
            op.MatchedQuantity = op.Quantity;

        if (legacy)
        {
            op.Status = OperationStatus.Ok;
            return;
        }

        if (op.Kind == IncomeKind.SecuritySale && op.Quantity is decimal saleQty && saleQty > 0m)
        {
            var matched = op.MatchedQuantity ?? 0m;
            if (matched / saleQty >= 0.999m)
            {
                op.Status = OperationStatus.Ok;
                op.StatusMessage = null;
            }
            else
            {
                op.Status = OperationStatus.NeedsManualExpense;
                op.StatusMessage = matched > 0m
                    ? $"Найдена только часть покупки ({matched} из {saleQty}). Укажите расходы вручную."
                    : "Покупка не найдена в отчёте и в открытых позициях. Укажите расходы вручную.";
            }

            return;
        }

        op.Status = OperationStatus.Ok;
        op.StatusMessage = null;
    }

    private static TaxOperation? CreateManualOperation(ManualAdjustment manual, List<string> issues)
    {
        if (manual.IncomeDate is null || manual.IncomeAmountFx is null)
        {
            issues.Add($"Ручная операция {manual.OperationId}: нужны дата и сумма дохода");
            return null;
        }

        var currency = string.IsNullOrWhiteSpace(manual.Currency) ? "USD" : manual.Currency!;
        var kind = ResolveManualKind(manual.Kind, manual.IncomeCode);
        var code = string.IsNullOrWhiteSpace(manual.IncomeCode)
            ? DefaultIncomeCode(kind)
            : manual.IncomeCode!;
        var description = string.IsNullOrWhiteSpace(manual.Description)
            ? (string.IsNullOrWhiteSpace(manual.Note) ? "Добавлено вручную" : manual.Note!)
            : manual.Description!;

        var op = CreateOp(
            id: manual.OperationId,
            kind: kind,
            code: code,
            date: manual.IncomeDate.Value,
            currency: currency,
            description: description,
            incomeFx: manual.IncomeAmountFx.Value);

        op.IsManualOperation = true;
        op.IncomeIsManual = true;
        return op;
    }

    private static IncomeKind ResolveManualKind(string? kind, string? incomeCode)
    {
        if (!string.IsNullOrWhiteSpace(kind) &&
            Enum.TryParse<IncomeKind>(kind, ignoreCase: true, out var parsed))
            return parsed;

        return (incomeCode ?? "").Trim() switch
        {
            "1010" => IncomeKind.Dividend,
            "1533" => IncomeKind.DerivativeClose,
            "1531" => IncomeKind.SecuritySale,
            "1530" => IncomeKind.SecuritySale,
            _ => IncomeKind.SecuritySale
        };
    }

    private static string DefaultIncomeCode(IncomeKind kind) => kind switch
    {
        IncomeKind.Dividend => "1010",
        IncomeKind.DerivativeClose or IncomeKind.Fixing => "1533",
        IncomeKind.SecuritySale => "1530",
        IncomeKind.Coupon => "1530",
        IncomeKind.BrokerFee => "",
        _ => "1530"
    };

    /// <summary>
    /// Общие комиссии обслуживания без привязки к сделке делятся между 1530/1531/1533
    /// пропорционально рублёвому доходу этих кодов. Дивиденды 1010 не участвуют.
    /// </summary>
    private static void AllocateUnallocatedBrokerFees(List<TaxOperation> ops, List<string> issues)
    {
        var fees = ops.Where(o => o.Kind == IncomeKind.BrokerFee).ToList();
        if (fees.Count == 0) return;

        var allocationCodes = new[] { "1530", "1531", "1533" };
        var incomeOps = ops
            .Where(o => o.Kind is IncomeKind.SecuritySale or IncomeKind.Coupon
                or IncomeKind.Fixing or IncomeKind.DerivativeClose)
            .Where(o => allocationCodes.Contains(o.IncomeCode))
            .ToList();

        var participating = allocationCodes
            .Where(code => incomeOps.Any(o => o.IncomeCode == code))
            .ToList();

        if (participating.Count == 0)
        {
            foreach (var fee in fees)
            {
                fee.IncomeCode = "";
                fee.Status = OperationStatus.Warning;
                fee.StatusMessage = AppendMessage(
                    fee.StatusMessage,
                    "Комиссия обслуживания не распределена: нет операций 1530/1531/1533");
                issues.Add($"{fee.Description}: {fee.StatusMessage}");
            }

            return;
        }

        var incomeByCode = participating.ToDictionary(
            code => code,
            code => incomeOps.Where(o => o.IncomeCode == code).Sum(o => o.IncomeAmountRub));
        var totalIncome = incomeByCode.Values.Sum();
        var weights = participating.ToDictionary(
            code => code,
            code => totalIncome > 0 ? incomeByCode[code] / totalIncome : 1m / participating.Count);

        var allocated = new List<TaxOperation>();
        foreach (var fee in fees)
        {
            ops.Remove(fee);
            var shares = participating.Where(code => weights[code] > 0).ToList();
            if (shares.Count == 0)
            {
                fee.IncomeCode = "";
                fee.Status = OperationStatus.Warning;
                fee.StatusMessage = AppendMessage(
                    fee.StatusMessage,
                    "Комиссия обслуживания не распределена: нет дохода по кодам 1530/1531/1533");
                issues.Add($"{fee.Description}: {fee.StatusMessage}");
                allocated.Add(fee);
                continue;
            }

            var originalFx = fee.CommissionFx ?? 0m;
            var originalRub = fee.CommissionAmountRub;
            decimal usedFx = 0;
            decimal usedRub = 0;

            for (var i = 0; i < shares.Count; i++)
            {
                var code = shares[i];
                var last = i == shares.Count - 1;
                var fxPart = last ? originalFx - usedFx : Round2(originalFx * weights[code]);
                var rubPart = last ? originalRub - usedRub : Round2(originalRub * weights[code]);
                usedFx += fxPart;
                usedRub += rubPart;

                allocated.Add(CloneBrokerFeeShare(fee, code, shares.Count == 1, fxPart, rubPart, weights[code]));
            }
        }

        ops.AddRange(allocated);
    }

    private static TaxOperation CloneBrokerFeeShare(
        TaxOperation fee,
        string code,
        bool singleShare,
        decimal commissionFx,
        decimal commissionRub,
        decimal share)
    {
        var percent = Round2(share * 100m);
        return new TaxOperation
        {
            Id = singleShare ? fee.Id : $"{fee.Id}-{code}",
            Kind = IncomeKind.BrokerFee,
            IncomeCode = code,
            IncomeDate = fee.IncomeDate,
            TaxWithheldDate = fee.TaxWithheldDate,
            Currency = fee.Currency,
            CurrencyNumericCode = fee.CurrencyNumericCode,
            Description = singleShare
                ? $"{fee.Description} → код {code}"
                : $"{fee.Description} → код {code}, доля {percent}%",
            IncomeAmountFx = 0,
            CommissionFx = commissionFx,
            IncomeFxRate = fee.IncomeFxRate,
            CommissionDate = fee.CommissionDate ?? fee.IncomeDate,
            CommissionFxRate = fee.CommissionFxRate ?? fee.IncomeFxRate,
            IncomeAmountRub = 0,
            ExpenseAmountRub = 0,
            CommissionAmountRub = commissionRub,
            FinancialResultRub = Round2(-commissionRub),
            Status = fee.Status,
            StatusMessage = fee.StatusMessage,
            CommissionIsManual = fee.CommissionIsManual,
            IsManualOperation = fee.IsManualOperation
        };
    }

    private static List<TaxCodeSummary> BuildCodeSummaries(List<TaxOperation> ops)
    {
        var incomeKinds = new HashSet<IncomeKind>
        {
            IncomeKind.Fixing,
            IncomeKind.DerivativeClose,
            IncomeKind.Dividend,
            IncomeKind.Coupon,
            IncomeKind.SecuritySale,
            IncomeKind.BrokerFee
        };

        var codes = ops
            .Where(o => incomeKinds.Contains(o.Kind) || o.Kind == IncomeKind.DividendTaxWithholding)
            .Select(o => o.IncomeCode)
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Distinct()
            .OrderBy(x => x);

        var result = new List<TaxCodeSummary>();
        foreach (var code in codes)
        {
            var incomeOps = ops.Where(o => o.IncomeCode == code && incomeKinds.Contains(o.Kind)).ToList();
            var withholdingOps = ops.Where(o => o.IncomeCode == code && o.Kind == IncomeKind.DividendTaxWithholding).ToList();
            if (incomeOps.Count == 0 && withholdingOps.Count == 0) continue;

            var income = Round2(incomeOps.Sum(x => x.IncomeAmountRub));
            var expense = Round2(incomeOps.Sum(x => x.ExpenseAmountRub));
            var commission = Round2(incomeOps.Sum(x => x.CommissionAmountRub));
            var financial = Round2(income - expense - commission);
            var withheld = Round2(
                withholdingOps.Sum(x => x.TaxWithheldRub) +
                incomeOps.Sum(x => x.TaxWithheldRub));
            // Для 1530 комиссии идут в «Удержано» (расход↑) — уже учтены в commission/financial
            var taxBase = financial > 0 ? financial : 0;
            var loss = financial < 0 ? Math.Abs(financial) : 0;

            result.Add(new TaxCodeSummary
            {
                IncomeCode = code,
                Description = DescribeCode(code),
                IncomeRub = income,
                ExpenseRub = expense,
                CommissionRub = commission,
                FinancialResultRub = financial,
                TaxWithheldRub = withheld,
                TaxBaseRub = taxBase,
                CarryForwardLossRub = loss
            });
        }

        return result;
    }

    private static List<DeclarationGroupSummary> BuildDeclarationGroups(List<TaxCodeSummary> codes, int taxYear)
    {
        var result = new List<DeclarationGroupSummary>();
        foreach (var g in UltimaBcsTaxRules.DeclarationGroups(taxYear))
        {
            var subset = codes.Where(c => g.IncomeCodes.Contains(c.IncomeCode)).ToList();
            if (subset.Count == 0) continue;

            var income = Round2(subset.Sum(x => x.IncomeRub));
            var expense = Round2(subset.Sum(x => x.ExpenseRub + x.CommissionRub));
            var taxBase = Round2(subset.Sum(x => x.TaxBaseRub));
            var withheld = Round2(subset.Sum(x => x.TaxWithheldRub));
            var (tax13, tax15) = UltimaBcsTaxRules.SplitProgressiveTax(taxBase, taxYear);
            var due = Math.Max(0, Round0(tax13 + tax15) - Round0(withheld));

            result.Add(new DeclarationGroupSummary
            {
                GroupCode = g.GroupCode,
                Title = g.Title,
                IncomeCodes = g.IncomeCodes,
                IncomeRub = income,
                ExpenseRub = expense,
                TaxBaseRub = taxBase,
                TaxWithheldRub = withheld,
                Tax13Rub = Round0(tax13),
                Tax15Rub = Round0(tax15),
                TaxDueRub = due
            });
        }

        return result;
    }

    private static TaxOperation CreateOp(
        string id,
        IncomeKind kind,
        string code,
        DateOnly date,
        string currency,
        string description,
        decimal incomeFx,
        string? tradeId = null,
        decimal? taxWithheldFx = null,
        string? isin = null,
        string? ticker = null,
        string? venue = null,
        decimal? quantity = null,
        decimal? commissionFx = null)
        => new()
        {
            Id = id,
            Kind = kind,
            IncomeCode = code,
            IncomeDate = date,
            TaxWithheldDate = date,
            Currency = currency,
            CurrencyNumericCode = CurrencyCodes.ToNumeric(currency),
            Description = description,
            TradeId = tradeId,
            Isin = isin,
            Ticker = ticker,
            Venue = venue,
            Quantity = quantity,
            IncomeAmountFx = incomeFx,
            TaxWithheldFx = taxWithheldFx,
            CommissionFx = commissionFx
        };

    private static string ResolveSecurityIncomeCode(string? venue)
    {
        if (string.IsNullOrWhiteSpace(venue)) return "1530";
        if (venue.Equals("OTC", StringComparison.OrdinalIgnoreCase) ||
            venue.Equals("ОТС", StringComparison.OrdinalIgnoreCase))
            return "1531";
        if (ExchangeVenues.Contains(venue)) return "1530";
        return venue.Contains("OTC", StringComparison.OrdinalIgnoreCase) ? "1531" : "1530";
    }

    private static string? ExtractTradeId(string details)
    {
        var m = TradeIdRegex.Match(details);
        return m.Success ? m.Groups["id"].Value : null;
    }

    private static string? ExtractIsin(string details)
    {
        var m = Regex.Match(details, @"\b([A-Z]{2}[A-Z0-9]{9}\d)\b");
        return m.Success ? m.Groups[1].Value : null;
    }

    private static string? ExtractTicker(string details)
    {
        var m = Regex.Match(details, @"Dividend Payment\s+\d[\d ]*\s+([A-Z0-9._]+)\s+[A-Z]{2}[A-Z0-9]{9}\d", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }

    private static string? ExtractTickerFromTaxDetails(string details)
    {
        var m = Regex.Match(details, @"Tax on Dividend Payment\s+\d[\d ]*\s+([A-Z0-9._]+)\s+[A-Z]{2}[A-Z0-9]{9}\d", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : ExtractTicker(details);
    }

    private static decimal? ExtractTaxRatePercent(string details)
    {
        var m = Regex.Match(details, @"tax\s*rate\s*(?<rate>\d+(?:[.,]\d+)?)\s*%", RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        var raw = m.Groups["rate"].Value.Replace(',', '.');
        return decimal.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var rate) ? rate : null;
    }

    private static int ResolveTaxYear(UltimaBcsReportDocument document)
    {
        var to = DateParsing.ParseRu(document.PeriodTo);
        if (to is not null) return to.Value.Year;
        var from = DateParsing.ParseRu(document.PeriodFrom);
        return from?.Year ?? DateTime.UtcNow.Year;
    }

    private static string DescribeCode(string code) => code switch
    {
        "1010" => "Дивиденды",
        "1530" => "ЦБ обращающиеся / купоны",
        "1531" => "ЦБ необращающиеся (OTC)",
        "1533" => "ПФИ / OTC Equity Derivatives",
        _ => $"Код {code}"
    };

    private static string AppendMessage(string? existing, string next)
        => string.IsNullOrWhiteSpace(existing) ? next : $"{existing}; {next}";

    private static decimal Round2(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
    private static decimal Round0(decimal value) => Math.Round(value, 0, MidpointRounding.AwayFromZero);
    private static decimal Round8(decimal value) => Math.Round(value, 8, MidpointRounding.AwayFromZero);

    private sealed class WorkingLot
    {
        public WorkingLot(SecurityTransfer transfer, bool fromDb)
        {
            FromDb = fromDb;
            // Для курса расхода и FIFO — Payment Date (дата расчёта), иначе Trade Date
            Date = DateParsing.ParseRu(transfer.PaymentDate)
                   ?? DateParsing.ParseRu(transfer.TradeDate)
                   ?? DateOnly.MinValue;
            Isin = transfer.Isin;
            Ticker = transfer.Issuer;
            TradeId = transfer.TradeId;
            Currency = transfer.Currency ?? "USD";
            OriginalQty = transfer.Quantity ?? 0;
            RemainingQty = OriginalQty;
            PurchaseCostFx = transfer.Amount ?? ((transfer.Price ?? 0) * OriginalQty);
            CommissionFx = transfer.Commission ?? 0;
            AssetKind = string.Equals(transfer.AssetType, "Bonds", StringComparison.OrdinalIgnoreCase) ? "bond" : "share";
            TaxCodeHint = ResolveSecurityIncomeCode(transfer.Venue);
            Venue = transfer.Venue;
            UnitCost = OriginalQty > 0 ? PurchaseCostFx / OriginalQty : 0;
            CommissionPerUnit = OriginalQty > 0 ? CommissionFx / OriginalQty : 0;
        }

        public WorkingLot(PriorSecurityLot prior)
        {
            FromDb = true;
            LotId = prior.LotId;
            Date = prior.PurchaseDate;
            Isin = prior.InstrumentKey;
            TradeId = prior.TradeId;
            Currency = prior.Currency;
            OriginalQty = prior.RemainingQty;
            RemainingQty = prior.RemainingQty;
            UnitCost = prior.UnitCostFx;
            CommissionPerUnit = prior.CommissionFxPerUnit;
            PurchaseCostFx = prior.UnitCostFx * prior.RemainingQty;
            CommissionFx = prior.CommissionFxPerUnit * prior.RemainingQty;
            AssetKind = string.IsNullOrWhiteSpace(prior.AssetKind) ? "share" : prior.AssetKind;
        }

        public bool FromDb { get; }
        public Guid? LotId { get; }
        public DateOnly Date { get; }
        public string? Isin { get; }
        public string? Ticker { get; }
        public string? TradeId { get; }
        public string Currency { get; }
        public decimal RemainingQty { get; set; }
        public decimal OriginalQty { get; }
        public decimal UnitCost { get; }
        public decimal CommissionPerUnit { get; }
        public decimal PurchaseCostFx { get; }
        public decimal CommissionFx { get; }
        public string AssetKind { get; }
        public string? TaxCodeHint { get; }
        public string? Venue { get; }
    }
}
