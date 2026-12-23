using System.Globalization;
using System.Text.RegularExpressions;
using TaxMate.Modules.UltimaBcs.Application.Abstractions;
using TaxMate.Modules.UltimaBcs.Domain;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace TaxMate.Modules.UltimaBcs.Infrastructure.Parsing;

public sealed class UltimaBcsReportParser : IUltimaBcsReportParser
{
    // Пробел тысяч + точка или запятая дробной части: 2 000 / 7 816.75 / 492,09 / 1 349 752,22
    internal const string ReportNumberPattern = @"\d{1,3}(?: \d{3})*(?:[.,]\d+)?|\d+(?:[.,]\d+)?";
    internal const string ReportDecimalPattern = @"\d+(?:[.,]\d+)?";

    // Иногда между датами есть время сделки: 03.11.2023 15:14:46 03.11.2023
    private static readonly Regex TradeStartRegex =
        new(@"^(?<id>F[A-Z0-9]+)\s+(?<tradeDate>\d{2}\.\d{2}\.\d{4})(?:\s+\d{1,2}:\d{2}(?::\d{2})?)?\s+(?<paymentDate>\d{2}\.\d{2}\.\d{4})$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex AssetLineRegex =
        new(@"^(?<ticker>[A-Z_]{1,20})\s+(?<isin>[A-Z0-9]{10,12})\s+(?<currency>[A-Z]{3})\s+(?<price>" + ReportDecimalPattern + @")$",
            RegexOptions.Compiled);

    private static readonly Regex TransferRegex =
        new(@"^(?<date>\d{2}\.\d{2}\.\d{4})\s+(?<location>.+?)\s+(?<type>Credit|Debit)\s+(?<amount>" + ReportNumberPattern + @")\s+(?<currency>[A-Z]{3})\s+(?<details>.+)$",
            RegexOptions.Compiled);

    private static readonly Regex Section3ValueLineRegex =
        new(@"^(?<notional>" + ReportNumberPattern + @")\s+(?<valueCoefficient>" + ReportDecimalPattern + @")\s+(?<currency>[A-Z]{3})\s+(?<venue>[A-Z]+)$",
            RegexOptions.Compiled);

    // Префикс 2.2; числовые колонки разбираются отдельно, чтобы пробел тысяч
    // не склеивал Quantity с Price (`25 340.10`) и не резал Amount (`7 816.75`).
    private static readonly Regex SecurityTransferPrefixRegex =
        new(@"^(?<tradeDate>\d{2}\.\d{2}\.\d{4})\s+(?<tradeId>\S+)\s+(?<assetType>Shares|Bonds|ADR)\s+(?<isin>[A-Z0-9]{10,12})\s+(?<operation>Sell|Buy|Receipt|Purchase|Delivery)\s+(?<rest>.+)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex IntegerTokenRegex = new(@"^\d+$", RegexOptions.Compiled);
    private static readonly Regex ThousandGroupRegex = new(@"^\d{3}$", RegexOptions.Compiled);
    private static readonly Regex ThousandDecimalGroupRegex = new(@"^\d{3}[.,]\d+$", RegexOptions.Compiled);
    private static readonly Regex NumberTokenRegex = new(@"^\d+(?:[.,]\d+)?$", RegexOptions.Compiled);
    private static readonly Regex CashDatePrefixRegex = new(@"^\d{2}\.\d{2}\.\d{4}\b", RegexOptions.Compiled);

    public bool CanParse(Stream pdfStream)
    {
        try
        {
            var text = ExtractText(pdfStream);
            return text.Contains("Account statement report", StringComparison.OrdinalIgnoreCase)
                   || text.Contains("OTC Equity Derivatives", StringComparison.OrdinalIgnoreCase)
                   || text.Contains("The Ultima World", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
        finally
        {
            if (pdfStream.CanSeek) pdfStream.Position = 0;
        }
    }

    public UltimaBcsReportDocument Parse(Stream pdfStream, string? fileName = null)
    {
        var rawText = ExtractText(pdfStream);
        var lines = NormalizeLines(rawText);
        var text = string.Join("\n", lines);

        var report = new UltimaBcsReportDocument
        {
            SourceFile = fileName
        };

        ParseHeader(text, report);

        var transactionsSection = Between(text, "2. TRANSACTIONS", "3. TRADES / REPO TRADES / FUNDS PLACEMENT");
        if (string.IsNullOrWhiteSpace(transactionsSection))
            transactionsSection = Between(text, "2. TRANSACTIONS", "3. TRADES");

        // Нельзя искать просто "2.2" — совпадает с датой вида 12.02.2024
        var cashSection = BetweenFirst(
            transactionsSection,
            "2.1. Funds transfers",
            "2.2. Securities transfers",
            "2.2. Unsettled fee");
        if (string.IsNullOrWhiteSpace(cashSection))
            cashSection = BetweenFirst(transactionsSection, "Funds transfers", "Securities transfers", "Unsettled fee");
        if (string.IsNullOrWhiteSpace(cashSection))
            cashSection = transactionsSection;

        report.CashTransfers = ParseCashTransfers(cashSection);

        var securitiesSection = Between(transactionsSection, "2.2. Securities transfers", "");
        if (string.IsNullOrWhiteSpace(securitiesSection))
            securitiesSection = Between(transactionsSection, "Securities transfers", "");
        report.SecurityTransfers = ParseSecurityTransfers(securitiesSection);
        EnrichSecuritiesFromCash(report.SecurityTransfers, report.CashTransfers);

        var tradesSection = Between(text, "3. TRADES / REPO TRADES / FUNDS PLACEMENT", "4. OUTSTANDING POSITION");
        if (string.IsNullOrWhiteSpace(tradesSection))
            tradesSection = Between(text, "3.1. OTC Equity Derivatives", "4. OUTSTANDING POSITION");
        report.Trades = ParseTradesSection(tradesSection);

        var outstandingSection = BetweenFirst(
            text,
            "4.1. OTC Equity Derivatives",
            "4.2. OTC Credit Derivatives",
            "4.2. Securities",
            "4.3. Securities",
            "5. OTC EQUITY DERIVATIVES");
        report.OutstandingOtcPositions = ParseOutstandingOtcSection(outstandingSection);

        EnrichDerivativesFromCash(report.Trades, report.OutstandingOtcPositions, report.CashTransfers);

        return report;
    }

    private static string ExtractText(Stream pdfStream)
    {
        if (pdfStream.CanSeek) pdfStream.Position = 0;
        using var doc = PdfDocument.Open(pdfStream);
        var pages = new List<string>();
        foreach (var page in doc.GetPages())
            pages.Add(ContentOrderTextExtractor.GetText(page));
        return string.Join("\n", pages);
    }

    private static List<string> NormalizeLines(string text)
        => text.Replace("\r", "\n")
            .Split('\n', StringSplitOptions.None)
            .Select(NormalizeLine)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Where(x => !IsFooterOrNoise(x))
            .ToList();

    private static string NormalizeLine(string line)
    {
        // NBSP / thin / narrow space и прочие пробельные символы тысяч → обычный пробел
        var chars = line.Select(c => char.IsWhiteSpace(c) ? ' ' : c).ToArray();
        line = new string(chars);
        line = Regex.Replace(line, @" +", " ");
        return line.Trim();
    }

    private static bool IsFooterOrNoise(string line)
    {
        if (Regex.IsMatch(line, @"^_{20,}$")) return true;
        if (line.StartsWith("The Ultima World", StringComparison.OrdinalIgnoreCase)) return true;
        if (line.StartsWith("Unit 1002", StringComparison.OrdinalIgnoreCase)) return true;
        if (line.StartsWith("Tel:", StringComparison.OrdinalIgnoreCase)) return true;
        if (line.StartsWith("Please kindly note", StringComparison.OrdinalIgnoreCase)) return true;
        if (line.StartsWith("Head of Operations", StringComparison.OrdinalIgnoreCase)) return true;
        if (line.StartsWith("Stepanova", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static string Between(string text, string start, string end)
    {
        var startIndex = string.IsNullOrEmpty(start)
            ? 0
            : text.IndexOf(start, StringComparison.OrdinalIgnoreCase);

        if (startIndex < 0) return string.Empty;
        if (!string.IsNullOrEmpty(start)) startIndex += start.Length;

        if (string.IsNullOrEmpty(end))
            return text[startIndex..].Trim();

        var endIndex = text.IndexOf(end, startIndex, StringComparison.OrdinalIgnoreCase);
        if (endIndex < 0) endIndex = text.Length;
        return text[startIndex..endIndex].Trim();
    }

    /// <summary>
    /// Как <see cref="Between"/>, но останавливается на ближайшем из маркеров конца.
    /// Если ни один маркер не найден — возвращает текст до конца документа.
    /// </summary>
    private static string BetweenFirst(string text, string start, params string[] ends)
    {
        var startIndex = string.IsNullOrEmpty(start)
            ? 0
            : text.IndexOf(start, StringComparison.OrdinalIgnoreCase);

        if (startIndex < 0) return string.Empty;
        if (!string.IsNullOrEmpty(start)) startIndex += start.Length;

        var endIndex = text.Length;
        foreach (var end in ends)
        {
            if (string.IsNullOrEmpty(end)) continue;
            var candidate = text.IndexOf(end, startIndex, StringComparison.OrdinalIgnoreCase);
            if (candidate >= 0 && candidate < endIndex)
                endIndex = candidate;
        }

        return text[startIndex..endIndex].Trim();
    }

    private static void ParseHeader(string text, UltimaBcsReportDocument report)
    {
        var period = Regex.Match(text,
            @"Account statement report for the period from (?<from>\d{2}\.\d{2}\.\d{4}) till (?<to>\d{2}\.\d{2}\.\d{4})",
            RegexOptions.IgnoreCase);
        if (period.Success)
        {
            report.PeriodFrom = period.Groups["from"].Value;
            report.PeriodTo = period.Groups["to"].Value;
        }

        var client = Regex.Match(text, @"Client:\s*(?<value>.+)", RegexOptions.IgnoreCase);
        if (client.Success) report.Client = client.Groups["value"].Value.Trim();

        var agreement = Regex.Match(text, @"Agreement:\s*(?<value>.+)", RegexOptions.IgnoreCase);
        if (agreement.Success) report.Agreement = agreement.Groups["value"].Value.Trim();
    }

    private static List<CashTransfer> ParseCashTransfers(string sectionText)
    {
        var list = new List<CashTransfer>();
        string? pending = null;

        foreach (var rawLine in sectionText.Split('\n').Select(NormalizeLine))
        {
            if (string.IsNullOrWhiteSpace(rawLine)) continue;

            var line = rawLine;
            if (pending is not null)
            {
                var joined = $"{pending} {rawLine}";
                pending = null;
                if (TryAddCashTransfer(list, joined))
                    continue;

                // Склейка не собрала операцию: если новая строка сама начинается с даты,
                // разбираем её отдельно; иначе копим перенос дальше.
                if (!CashDatePrefixRegex.IsMatch(rawLine))
                {
                    pending = joined;
                    continue;
                }

                line = rawLine;
            }

            if (TryAddCashTransfer(list, line))
                continue;

            // Location разорван: "… ACCOUNT CASH" / "(USD) Debit 122 176,13 …"
            if (CashDatePrefixRegex.IsMatch(line))
            {
                pending = line;
                continue;
            }

            // Продолжение Details со следующей строки (например "tax rate 10 %")
            if (list.Count > 0 &&
                !line.StartsWith("2.", StringComparison.OrdinalIgnoreCase) &&
                !line.StartsWith("Transaction", StringComparison.OrdinalIgnoreCase) &&
                !line.StartsWith("date ", StringComparison.OrdinalIgnoreCase))
            {
                var last = list[^1];
                last.Details = string.IsNullOrWhiteSpace(last.Details)
                    ? line
                    : $"{last.Details} {line}";
            }
        }

        return list;
    }

    private static bool TryAddCashTransfer(List<CashTransfer> list, string line)
    {
        var m = TransferRegex.Match(line);
        if (!m.Success) return false;

        list.Add(new CashTransfer
        {
            Date = m.Groups["date"].Value,
            Location = m.Groups["location"].Value,
            Type = m.Groups["type"].Value,
            Amount = ParseDecimal(m.Groups["amount"].Value),
            Currency = m.Groups["currency"].Value,
            Details = m.Groups["details"].Value
        });
        return true;
    }

    private static readonly Regex BrokerageFeeTradeIdRegex =
        new(@"Brokerage\s+fee.*?Trade\s+ID\s+(?<id>\S+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex TradeSettlementSecuritiesIdRegex =
        new(@"Trade\s+settlement\s+Securities\s*№?\s*(?<id>\S+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex TradeSettlementOtcIdRegex =
        new(@"Trade\s+settlement\s+OTC\s+Equity\s+Derivative\s*№?\s*(?<id>F[A-Z0-9]+)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex DerivativeFeeTradeIdRegex =
        new(@"(?:Brokerage\s+)?fee.*?(?:№|No\.?|Trade\s+ID)\s*(?<id>F[A-Z0-9]+)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex OutstandingTradeStartRegex =
        new(@"(?<id>F[A-Z0-9]+)\s+(?<tradeDate>\d{2}\.\d{2}\.\d{4})\s+(?<paymentDate>\d{2}\.\d{2}\.\d{4})",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex OutstandingNotionalRegex =
        new(@"OTC\s+(?<notional>" + ReportNumberPattern + @")\s+(?<coeff>" + ReportDecimalPattern + @")\s+(?<currency>[A-Z]{3})",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // Фактический порядок колонок в PDF: notional coeff CCY OTC.
    // Lookbehind не даёт хвосту даты (`2025 303 000`) приклеиться к номиналу.
    private static readonly Regex OutstandingNotionalBeforeVenueRegex =
        new(@"(?<![\d.,])(?<notional>" + ReportNumberPattern + @")\s+(?<coeff>" + ReportDecimalPattern + @")\s+(?<currency>[A-Z]{3})\s+OTC\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex OutstandingValuationRegex =
        new(@"Transaction\s+details\s+section\s+(?<value>" + ReportNumberPattern + @")\s+(?<currency>[A-Z]{3})\s+(?<date>\d{2}\.\d{2}\.\d{4})",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // Старые Phoenix: 39 804,20 USD 31.12.2024 150 000 0,7 USD OTC
    private static readonly Regex OutstandingValuationBeforeNotionalRegex =
        new(@"(?<![\d.,])(?<value>" + ReportNumberPattern + @")\s+(?<currency>[A-Z]{3})\s+(?<date>\d{2}\.\d{2}\.\d{4})\s+" + ReportNumberPattern + @"\s+" + ReportDecimalPattern + @"\s+[A-Z]{3}\s+OTC\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static List<SecurityTransfer> ParseSecurityTransfers(string sectionText)
    {
        var list = new List<SecurityTransfer>();
        foreach (var line in sectionText.Split('\n').Select(NormalizeLine))
        {
            var m = SecurityTransferPrefixRegex.Match(line);
            if (!m.Success) continue;
            if (!TryParseSecurityColumns(m.Groups["rest"].Value, out var columns))
                continue;

            list.Add(new SecurityTransfer
            {
                TradeDate = m.Groups["tradeDate"].Value,
                TradeId = m.Groups["tradeId"].Value,
                AssetType = m.Groups["assetType"].Value,
                Isin = m.Groups["isin"].Value,
                OperationType = m.Groups["operation"].Value,
                Quantity = columns.Quantity,
                Price = columns.Price,
                Amount = columns.Amount,
                Accrual = columns.Accrual,
                Currency = columns.Currency,
                Venue = columns.Venue
            });
        }
        return list;
    }

    /// <summary>
    /// 2.2 после Operation: Quantity Price MarkUp Amount Accrual Currency Venue.
    /// Quantity — целое с группами тысяч; остальные числа могут быть дробными.
    /// Пробел внутри числа не должен забирать соседнюю колонку.
    /// </summary>
    private static bool TryParseSecurityColumns(string rest, out SecurityColumns columns)
    {
        columns = default;
        var tokens = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var i = 0;

        if (!TryReadIntegerQuantity(tokens, ref i, out var quantity)) return false;
        if (!TryReadOptionalNumber(tokens, ref i, out var price)) return false;
        if (!TryReadOptionalNumber(tokens, ref i, out _)) return false; // Mark Up / Mark Down
        if (!TryReadOptionalNumber(tokens, ref i, out var amount)) return false;
        if (!TryReadOptionalNumber(tokens, ref i, out var accrual)) return false;
        if (i >= tokens.Length || !Regex.IsMatch(tokens[i], @"^[A-Z]{3}$")) return false;
        var currency = tokens[i++];
        if (i >= tokens.Length) return false;
        var venue = tokens[i];

        columns = new SecurityColumns(quantity, price, amount, accrual, currency, venue);
        return true;
    }

    private static bool TryReadIntegerQuantity(string[] tokens, ref int index, out decimal quantity)
    {
        quantity = 0;
        if (index >= tokens.Length || !IntegerTokenRegex.IsMatch(tokens[index]))
            return false;

        var assembled = tokens[index++];
        while (index < tokens.Length && ThousandGroupRegex.IsMatch(tokens[index]))
            assembled += tokens[index++];

        quantity = ParseDecimal(assembled);
        return true;
    }

    private static bool TryReadOptionalNumber(string[] tokens, ref int index, out decimal? value)
    {
        value = null;
        if (index >= tokens.Length) return false;

        var token = tokens[index];
        if (token is "-" or "N/A" or "n/a")
        {
            index++;
            return true;
        }

        if (!NumberTokenRegex.IsMatch(token)) return false;

        var assembled = token;
        index++;
        var hasDecimal = assembled.Contains('.') || assembled.Contains(',');
        while (index < tokens.Length && !hasDecimal)
        {
            if (ThousandGroupRegex.IsMatch(tokens[index]))
            {
                assembled += tokens[index++];
                continue;
            }

            if (ThousandDecimalGroupRegex.IsMatch(tokens[index]))
            {
                assembled += tokens[index++];
                break;
            }

            break;
        }

        value = ParseDecimal(assembled);
        return true;
    }

    private readonly record struct SecurityColumns(
        decimal Quantity,
        decimal? Price,
        decimal? Amount,
        decimal? Accrual,
        string Currency,
        string Venue);

    /// <summary>
    /// 2.2 не содержит Payment Date и Brokerage fee — подтягиваем из 2.1 по Trade ID.
    /// Payment Date = дата строки Trade settlement Securities; Commission = Debit Brokerage fee.
    /// </summary>
    private static void EnrichSecuritiesFromCash(
        List<SecurityTransfer> securities,
        List<CashTransfer> cash)
    {
        if (securities.Count == 0 || cash.Count == 0) return;

        var feesByTradeId = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var paymentDateByTradeId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var t in cash)
        {
            var details = t.Details ?? "";
            if (string.IsNullOrWhiteSpace(details)) continue;

            if (string.Equals(t.Type, "Debit", StringComparison.OrdinalIgnoreCase))
            {
                var fee = BrokerageFeeTradeIdRegex.Match(details);
                if (fee.Success && t.Amount is not null)
                {
                    var id = fee.Groups["id"].Value.Trim().TrimEnd(',', '.', ';');
                    if (!string.IsNullOrWhiteSpace(id))
                        feesByTradeId[id] = feesByTradeId.GetValueOrDefault(id) + t.Amount.Value;
                }
            }

            var settlement = TradeSettlementSecuritiesIdRegex.Match(details);
            if (settlement.Success && !string.IsNullOrWhiteSpace(t.Date))
            {
                var id = settlement.Groups["id"].Value.Trim().TrimEnd(',', '.', ';');
                if (!string.IsNullOrWhiteSpace(id))
                    paymentDateByTradeId[id] = t.Date!;
            }
        }

        foreach (var s in securities)
        {
            if (string.IsNullOrWhiteSpace(s.TradeId)) continue;

            if (feesByTradeId.TryGetValue(s.TradeId, out var commission))
                s.Commission = (s.Commission ?? 0m) + commission;

            if (string.IsNullOrWhiteSpace(s.PaymentDate) &&
                paymentDateByTradeId.TryGetValue(s.TradeId, out var paymentDate))
                s.PaymentDate = paymentDate;
        }
    }

    /// <summary>
    /// §4.1 — открытые ПФИ на конец периода. PDF часто склеивает колонки в одну строку;
    /// вытаскиваем TradeId + даты и Notional/valuation по якорям OTC / Transaction details.
    /// </summary>
    private static List<OutstandingOtcPosition> ParseOutstandingOtcSection(string sectionText)
    {
        if (string.IsNullOrWhiteSpace(sectionText)) return [];

        var compact = Regex.Replace(sectionText.Replace('\n', ' '), @"\s+", " ").Trim();
        var starts = OutstandingTradeStartRegex.Matches(compact);
        if (starts.Count == 0) return [];

        var list = new List<OutstandingOtcPosition>();
        var indexByTradeId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < starts.Count; i++)
        {
            var m = starts[i];
            var chunkEnd = i + 1 < starts.Count ? starts[i + 1].Index : compact.Length;
            var chunk = compact[m.Index..chunkEnd];

            var pos = new OutstandingOtcPosition
            {
                TradeId = m.Groups["id"].Value,
                TradeDate = m.Groups["tradeDate"].Value,
                PaymentDate = m.Groups["paymentDate"].Value,
                Venue = chunk.Contains("OTC", StringComparison.OrdinalIgnoreCase) ? "OTC" : null
            };

            if (Regex.IsMatch(chunk, @"\bBuy\b", RegexOptions.IgnoreCase))
                pos.BuySell = "Buy";
            else if (Regex.IsMatch(chunk, @"\bSell\b", RegexOptions.IgnoreCase))
                pos.BuySell = "Sell";

            ApplyOutstandingNotional(pos, chunk);
            ApplyOutstandingValuation(pos, chunk);

            if (!string.IsNullOrWhiteSpace(pos.TradeId) &&
                indexByTradeId.TryGetValue(pos.TradeId, out var existingIndex))
            {
                MergeOutstanding(list[existingIndex], pos);
                continue;
            }

            if (!string.IsNullOrWhiteSpace(pos.TradeId))
                indexByTradeId[pos.TradeId] = list.Count;
            list.Add(pos);
        }

        return list;
    }

    private static void ApplyOutstandingNotional(OutstandingOtcPosition pos, string chunk)
    {
        var notional = OutstandingNotionalRegex.Match(chunk);
        if (!notional.Success)
            notional = OutstandingNotionalBeforeVenueRegex.Match(chunk);
        if (!notional.Success) return;

        pos.Notional = ParseDecimal(notional.Groups["notional"].Value);
        pos.ValueCoefficient = ParseDecimal(notional.Groups["coeff"].Value);
        pos.Currency = notional.Groups["currency"].Value;
    }

    private static void ApplyOutstandingValuation(OutstandingOtcPosition pos, string chunk)
    {
        var valuation = OutstandingValuationRegex.Match(chunk);
        if (!valuation.Success)
            valuation = OutstandingValuationBeforeNotionalRegex.Match(chunk);
        if (!valuation.Success) return;

        pos.MarketValuation = ParseDecimal(valuation.Groups["value"].Value);
        pos.ValuationDate = valuation.Groups["date"].Value;
        pos.Currency ??= valuation.Groups["currency"].Value;
    }

    private static void MergeOutstanding(OutstandingOtcPosition target, OutstandingOtcPosition extra)
    {
        target.BuySell ??= extra.BuySell;
        target.Notional ??= extra.Notional;
        target.ValueCoefficient ??= extra.ValueCoefficient;
        target.Commission ??= extra.Commission;
        target.Currency ??= extra.Currency;
        target.Venue ??= extra.Venue;
        target.MarketValuation ??= extra.MarketValuation;
        target.ValuationDate ??= extra.ValuationDate;
        if (string.IsNullOrWhiteSpace(target.TradeDate)) target.TradeDate = extra.TradeDate;
        if (string.IsNullOrWhiteSpace(target.PaymentDate)) target.PaymentDate = extra.PaymentDate;
    }

    /// <summary>
    /// Комиссия открытия ПФИ и Payment Date из 2.1 по Trade ID.
    /// Fee: Debit с "fee"/"commission" (не monthly maintenance) и ID дериватива.
    /// Settlement: Trade settlement OTC Equity Derivative → PaymentDate (+ fallback Notional).
    /// </summary>
    private static void EnrichDerivativesFromCash(
        List<OtcTrade> trades,
        List<OutstandingOtcPosition> outstanding,
        List<CashTransfer> cash)
    {
        if (cash.Count == 0) return;

        var feesByTradeId = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var paymentDateByTradeId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var settlementAmountByTradeId = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

        foreach (var t in cash)
        {
            var details = t.Details ?? "";
            if (string.IsNullOrWhiteSpace(details)) continue;

            if (string.Equals(t.Type, "Debit", StringComparison.OrdinalIgnoreCase))
            {
                if (!details.Contains("Monthly maintenance", StringComparison.OrdinalIgnoreCase) &&
                    (details.Contains("fee", StringComparison.OrdinalIgnoreCase) ||
                     details.Contains("commission", StringComparison.OrdinalIgnoreCase) ||
                     details.Contains("комис", StringComparison.OrdinalIgnoreCase)))
                {
                    var fee = DerivativeFeeTradeIdRegex.Match(details);
                    if (!fee.Success)
                        fee = Regex.Match(details, @"(?<id>F[A-Z0-9]+)", RegexOptions.IgnoreCase);
                    if (fee.Success && t.Amount is not null)
                    {
                        var id = fee.Groups["id"].Value.Trim().TrimEnd(',', '.', ';');
                        if (!string.IsNullOrWhiteSpace(id))
                            feesByTradeId[id] = feesByTradeId.GetValueOrDefault(id) + t.Amount.Value;
                    }
                }

                var settlement = TradeSettlementOtcIdRegex.Match(details);
                if (settlement.Success)
                {
                    var id = settlement.Groups["id"].Value.Trim().TrimEnd(',', '.', ';');
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        if (!string.IsNullOrWhiteSpace(t.Date))
                            paymentDateByTradeId[id] = t.Date!;
                        if (t.Amount is not null)
                            settlementAmountByTradeId[id] = t.Amount.Value;
                    }
                }
            }
        }

        foreach (var trade in trades)
        {
            if (string.IsNullOrWhiteSpace(trade.TradeId)) continue;

            if (feesByTradeId.TryGetValue(trade.TradeId, out var commission))
                trade.Commission = (trade.Commission ?? 0m) + commission;

            if (paymentDateByTradeId.TryGetValue(trade.TradeId, out var paymentDate))
                trade.PaymentDate = paymentDate;

            if (trade.Notional is null &&
                settlementAmountByTradeId.TryGetValue(trade.TradeId, out var settlementAmount))
                trade.Notional = settlementAmount;
        }

        foreach (var pos in outstanding)
        {
            if (string.IsNullOrWhiteSpace(pos.TradeId)) continue;

            if (feesByTradeId.TryGetValue(pos.TradeId, out var commission))
                pos.Commission = (pos.Commission ?? 0m) + commission;

            if (paymentDateByTradeId.TryGetValue(pos.TradeId, out var paymentDate))
                pos.PaymentDate = paymentDate;

            if (pos.Notional is null &&
                settlementAmountByTradeId.TryGetValue(pos.TradeId, out var settlementAmount))
                pos.Notional = settlementAmount;
        }
    }

    private static List<OtcTrade> ParseTradesSection(string sectionText)
    {
        var lines = sectionText
            .Split('\n')
            .Select(NormalizeLine)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Where(x => !x.StartsWith("3.1. OTC Equity Derivatives", StringComparison.OrdinalIgnoreCase))
            .Where(x => !x.StartsWith("Trade ID", StringComparison.OrdinalIgnoreCase))
            .Where(x => !x.StartsWith("Date", StringComparison.OrdinalIgnoreCase))
            .Where(x => !x.StartsWith("Product", StringComparison.OrdinalIgnoreCase))
            .Where(x => !x.StartsWith("Maturity", StringComparison.OrdinalIgnoreCase))
            .Where(x => !x.StartsWith("Underlying or credit risk assets", StringComparison.OrdinalIgnoreCase))
            .Where(x => !x.StartsWith("Venue", StringComparison.OrdinalIgnoreCase))
            .ToList();

        return SplitByTrade(lines)
            .Select(ParseTradeBlock)
            .Where(x => x is not null)
            .Cast<OtcTrade>()
            .ToList();
    }

    private static OtcTrade? ParseTradeBlock(List<string> lines)
    {
        if (lines.Count == 0) return null;
        var first = TradeStartRegex.Match(lines[0]);
        if (!first.Success) return null;

        var trade = new OtcTrade
        {
            TradeId = first.Groups["id"].Value,
            TradeDate = first.Groups["tradeDate"].Value,
            PaymentDate = first.Groups["paymentDate"].Value
        };

        var i = 1;
        var productTypeLines = new List<string>();
        while (i < lines.Count && !lines[i].StartsWith("USD ", StringComparison.OrdinalIgnoreCase))
        {
            productTypeLines.Add(lines[i]);
            i++;
        }

        var productNameLines = new List<string>();
        while (i < lines.Count && !Regex.IsMatch(lines[i], @"^(Informed|Advanced)$", RegexOptions.IgnoreCase))
        {
            productNameLines.Add(lines[i]);
            i++;
        }

        trade.ProductType = Join(productTypeLines);
        trade.ProductName = Join(productNameLines);

        if (i < lines.Count && Regex.IsMatch(lines[i], @"^(Informed|Advanced)$", RegexOptions.IgnoreCase))
            i++;

        if (i < lines.Count)
        {
            var meta = Regex.Match(lines[i], @"^(?<maturity>\d{2}\.\d{2}\.\d{4})\s+(?<buySell>Buy|Sell)(?:\s+(?<kind>.+))?$");
            if (meta.Success)
            {
                trade.BuySell = meta.Groups["buySell"].Value;
                trade.Kind = NullIfEmpty(meta.Groups["kind"].Value);
                i++;
            }
        }

        for (; i < lines.Count; i++)
        {
            var line = lines[i];
            var asset = AssetLineRegex.Match(line);
            if (asset.Success)
            {
                trade.Underlyings.Add(new UnderlyingAsset
                {
                    Ticker = asset.Groups["ticker"].Value,
                    Isin = asset.Groups["isin"].Value,
                    Currency = asset.Groups["currency"].Value,
                    InitialPrice = ParseDecimal(asset.Groups["price"].Value)
                });
                continue;
            }

            var valueLine = Section3ValueLineRegex.Match(line);
            if (valueLine.Success)
            {
                trade.Notional = ParseDecimal(valueLine.Groups["notional"].Value);
                trade.ValueCoefficient = ParseDecimal(valueLine.Groups["valueCoefficient"].Value);
                trade.Currency = valueLine.Groups["currency"].Value;
                trade.Venue = valueLine.Groups["venue"].Value;
            }
        }

        return trade;
    }

    private static List<List<string>> SplitByTrade(List<string> lines)
    {
        var blocks = new List<List<string>>();
        List<string>? current = null;
        foreach (var line in lines)
        {
            if (TradeStartRegex.IsMatch(line))
            {
                if (current is { Count: > 0 }) blocks.Add(current);
                current = [line];
                continue;
            }
            current?.Add(line);
        }
        if (current is { Count: > 0 }) blocks.Add(current);
        return blocks;
    }

    /// <summary>
    /// Читает сумму отчёта: пробел тысяч, десятичная точка или запятая.
    /// Запятую нельзя отдавать в InvariantCulture как есть — она там разделитель тысяч.
    /// </summary>
    internal static decimal ParseDecimal(string value)
    {
        value = new string(value.Where(c => !char.IsWhiteSpace(c)).ToArray());
        var lastComma = value.LastIndexOf(',');
        var lastDot = value.LastIndexOf('.');

        if (lastComma >= 0 && lastComma > lastDot)
        {
            var integer = value[..lastComma].Replace(".", "").Replace(",", "");
            var fraction = value[(lastComma + 1)..];
            value = integer + "." + fraction;
        }
        else if (lastComma >= 0)
        {
            value = value.Replace(",", "");
        }

        return decimal.Parse(value, NumberStyles.Number, CultureInfo.InvariantCulture);
    }

    private static string? NullIfEmpty(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string Join(IEnumerable<string> lines)
        => string.Join(" ", lines.Select(NormalizeLine).Where(x => !string.IsNullOrWhiteSpace(x)));
}
