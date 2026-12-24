using TaxMate.TaxKit.Common;
using TaxMate.TaxKit.Models;

namespace TaxMate.TaxKit.Export;

/// <summary>
/// Общий маппинг расчёта в строки CurrencyIncome и блок персональных данных
/// для экспорта .de4/.de5 и .dc3.
/// </summary>
internal static class DeclarationIncomeMapper
{
    public static PersonInfoBlock BuildPersonInfo(TaxCalculationResult result, DeclarationExportOptions options)
    {
        var (sur, name, patronymic) = ResolveName(result.ClientName, options);
        return new PersonInfoBlock
        {
            SurName = sur,
            Name = name,
            Patronymic = patronymic,
            INN = options.Inn ?? "",
            CountryCodId = "643",
            OKTMO = options.Oktmo ?? "",
            BirthDate = new DateTime(1970, 1, 1)
        };
    }

    public static List<CurrencyIncomeItem> BuildCurrencyIncomes(TaxCalculationResult result)
    {
        var withholdings = result.Operations
            .Where(o => o.Kind == IncomeKind.DividendTaxWithholding)
            .ToList();

        var exportable = result.Operations
            .Where(o => o.Kind is IncomeKind.Fixing
                or IncomeKind.DerivativeClose
                or IncomeKind.Dividend
                or IncomeKind.Coupon
                or IncomeKind.SecuritySale)
            .OrderBy(o => o.IncomeDate)
            .ThenBy(o => o.Description)
            .ToList();

        var list = new List<CurrencyIncomeItem>(exportable.Count);
        foreach (var op in exportable)
        {
            list.Add(MapOperation(op, withholdings));
        }

        list.AddRange(BuildCommissionsAggregates(result));

        return list;
    }

    /// <summary>
    /// Комиссии ЦБ (brokerage buy/sell на продажах) и доли monthly maintenance
    /// собираются отдельной строкой на код 1530/1531/1533.
    /// Вычет по продаже без комиссий; комиссии открытия ПФИ остаются в SubtractSum закрытия.
    /// </summary>
    private static List<CurrencyIncomeItem> BuildCommissionsAggregates(TaxCalculationResult result)
    {
        var rows = new List<CurrencyIncomeItem>();
        foreach (var code in new[] { "1530", "1531", "1533" })
        {
            var securityCommissions = code is "1530" or "1531"
                ? result.Operations
                    .Where(o => o.Kind == IncomeKind.SecuritySale &&
                                o.IncomeCode == code &&
                                o.CommissionAmountRub > 0)
                    .ToList()
                : [];
            var maintenanceFees = result.Operations
                .Where(o => o.Kind == IncomeKind.BrokerFee &&
                            o.IncomeCode == code &&
                            o.CommissionAmountRub > 0)
                .OrderBy(o => o.IncomeDate)
                .ToList();

            var subtractSum = Round2(
                securityCommissions.Sum(o => o.CommissionAmountRub) +
                maintenanceFees.Sum(o => o.CommissionAmountRub));
            if (subtractSum <= 0) continue;

            var rateSource = maintenanceFees.Count > 0
                ? maintenanceFees[^1]
                : securityCommissions.OrderBy(o => o.IncomeDate).LastOrDefault();

            var periodTo = DateParsing.ParseRu(result.PeriodTo)
                           ?? (result.TaxYear > 0
                               ? new DateOnly(result.TaxYear, 12, 31)
                               : rateSource?.IncomeDate ?? new DateOnly(DateTime.UtcNow.Year, 12, 31));
            var exchange = Round2((rateSource?.IncomeFxRate ?? 0m) * 100m);

            rows.Add(new CurrencyIncomeItem
            {
                SourseName = "Комиссии",
                CountryCode1 = "784",
                CountryCode2 = "784",
                IncomeGetDate = periodTo.ToDateTime(TimeOnly.MinValue),
                HoldDate = periodTo.ToDateTime(TimeOnly.MinValue),
                CurrencyCode = "840",
                CurrencyName = CurrencyDisplayName("USD"),
                CurrencyExchange = exchange,
                CurrencyUnits = 100,
                CurrencyExchangeHoldDate = exchange,
                CurrencyUnitsHoldDate = 100,
                IncomeRoubleSum = 0,
                TaxCurrencySum = 0,
                TaxRoubleSum = 0,
                IsAutoExchange = false,
                TaxRate = 0,
                KIKIncomeType = 0,
                KIKNum = "",
                TaxKIKHoldRF = 0,
                IncomeCod = code,
                IncomeSum = 0,
                SubtractCod = code == "1533" ? "220" : "201",
                SubtractSum = subtractSum
            });
        }

        return rows;
    }

    private static CurrencyIncomeItem MapOperation(TaxOperation op, List<TaxOperation> withholdings)
    {
        var rate = op.IncomeFxRate ?? 0m;
        var exchange = Round2(rate * 100m);
        var (country1, country2) = ResolveCountries(op);
        var (subtractCod, subtractSum) = ResolveSubtract(op);
        var (taxFx, taxRub) = ResolveTax(op, withholdings);

        return new CurrencyIncomeItem
        {
            SourseName = ResolveSourceName(op),
            CountryCode1 = country1,
            CountryCode2 = country2,
            IncomeGetDate = op.IncomeDate.ToDateTime(TimeOnly.MinValue),
            HoldDate = (op.TaxWithheldDate ?? op.IncomeDate).ToDateTime(TimeOnly.MinValue),
            CurrencyCode = string.IsNullOrWhiteSpace(op.CurrencyNumericCode) ? "840" : op.CurrencyNumericCode,
            CurrencyName = CurrencyDisplayName(op.Currency),
            CurrencyExchange = exchange,
            CurrencyUnits = 100,
            CurrencyExchangeHoldDate = exchange,
            CurrencyUnitsHoldDate = 100,
            IncomeRoubleSum = Round2(op.IncomeAmountRub),
            TaxCurrencySum = Round2(taxFx),
            TaxRoubleSum = Round2(taxRub),
            IsAutoExchange = false,
            TaxRate = 0,
            KIKIncomeType = 0,
            KIKNum = "",
            TaxKIKHoldRF = 0,
            IncomeCod = string.IsNullOrWhiteSpace(op.IncomeCode) ? DefaultIncomeCode(op.Kind) : op.IncomeCode,
            IncomeSum = Round2(op.IncomeAmountFx),
            SubtractCod = subtractCod,
            SubtractSum = Round2(subtractSum)
        };
    }

    private static string ResolveSourceName(TaxOperation op)
    {
        if (op.Kind == IncomeKind.SecuritySale && !string.IsNullOrWhiteSpace(op.Isin))
        {
            var title = !string.IsNullOrWhiteSpace(op.Ticker) ? op.Ticker! : op.Isin!;
            return $"Trade settlement Securities {title}\t{op.Isin}";
        }

        return op.Description;
    }

    private static (string Code1, string Code2) ResolveCountries(TaxOperation op) =>
        op.Kind switch
        {
            IncomeKind.Fixing or IncomeKind.DerivativeClose => ("784", "784"),
            _ => ("840", "784")
        };

    private static (string Cod, decimal Sum) ResolveSubtract(TaxOperation op) =>
        op.Kind switch
        {
            IncomeKind.Fixing => ("220", 0m),
            // ПФИ: вычет = расход покупки + комиссия открытия.
            IncomeKind.DerivativeClose => ("220", op.ExpenseAmountRub + op.CommissionAmountRub),
            // ЦБ: в строке продажи только себестоимость; комиссии — в агрегате «Комиссии».
            IncomeKind.SecuritySale or IncomeKind.Coupon => ("201", op.ExpenseAmountRub),
            _ => ("", 0m)
        };

    private static (decimal TaxFx, decimal TaxRub) ResolveTax(TaxOperation op, List<TaxOperation> withholdings)
    {
        if (op.Kind != IncomeKind.Dividend)
            return (op.TaxWithheldFx ?? 0m, op.TaxWithheldRub);

        var tax = FindMatchingWithholding(op, withholdings);
        return (tax?.TaxWithheldFx ?? op.TaxWithheldFx ?? 0m, tax?.TaxWithheldRub ?? op.TaxWithheldRub);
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
                   string.Equals(t.Currency, dividend.Currency, StringComparison.OrdinalIgnoreCase) &&
                   !string.IsNullOrWhiteSpace(dividend.Ticker) &&
                   string.Equals(t.Ticker, dividend.Ticker, StringComparison.OrdinalIgnoreCase))
               ?? withholdings.FirstOrDefault(t =>
                   t.IncomeDate == dividend.IncomeDate &&
                   string.Equals(t.Currency, dividend.Currency, StringComparison.OrdinalIgnoreCase));
    }

    private static string DefaultIncomeCode(IncomeKind kind) => kind switch
    {
        IncomeKind.Fixing or IncomeKind.DerivativeClose => "1533",
        IncomeKind.Dividend => "1010",
        IncomeKind.SecuritySale or IncomeKind.Coupon => "1530",
        _ => ""
    };

    internal static string CurrencyDisplayName(string? currency) =>
        (currency ?? "USD").ToUpperInvariant() switch
        {
            "USD" => "Доллар США",
            "EUR" => "Евро",
            "GBP" => "Фунт стерлингов",
            "CHF" => "Швейцарский франк",
            "CNY" => "Юань",
            "HKD" => "Гонконгский доллар",
            "JPY" => "Иена",
            "RUB" or "RUR" => "Российский рубль",
            _ => currency ?? "Доллар США"
        };

    private static (string Sur, string Name, string Patronymic) ResolveName(
        string? clientName,
        DeclarationExportOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.SurName) ||
            !string.IsNullOrWhiteSpace(options.Name) ||
            !string.IsNullOrWhiteSpace(options.Patronymic))
        {
            return (options.SurName ?? "", options.Name ?? "", options.Patronymic ?? "");
        }

        if (string.IsNullOrWhiteSpace(clientName))
            return ("", "", "");

        var parts = clientName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length switch
        {
            >= 3 => (parts[0], parts[1], string.Join(' ', parts.Skip(2))),
            2 => (parts[0], parts[1], ""),
            1 => (parts[0], "", ""),
            _ => ("", "", "")
        };
    }

    private static decimal Round2(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
