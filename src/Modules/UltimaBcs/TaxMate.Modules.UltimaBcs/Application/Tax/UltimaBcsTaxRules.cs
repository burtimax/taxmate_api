namespace TaxMate.Modules.UltimaBcs.Application.Tax;

/// <summary>
/// Статические правила 3‑НДФЛ для подсистемы Ultima / Ultima BCS:
/// коды налоговых баз по годам и прогрессивные ставки 13%/15%.
/// </summary>
public static class UltimaBcsTaxRules
{
    public const decimal Rate13 = 0.13m;
    public const decimal Rate15 = 0.15m;

    /// <summary>Порог перехода на 15% для налоговых резидентов РФ.</summary>
    public static decimal ProgressiveThreshold(int taxYear)
        => taxYear <= 2024 ? 5_000_000m : 2_400_000m;

    /// <summary>
    /// Группы Раздела 2 декларации для года.
    /// ≤2024: 01 / 03; с 2025: 001 / 003 (трёхзначный формат).
    /// ЦБ (1530/1531) и ПФИ (1533) — одна группа.
    /// </summary>
    public static IReadOnlyList<DeclarationGroupRule> DeclarationGroups(int taxYear)
    {
        if (taxYear <= 2024)
        {
            return
            [
                new("01", "Дивиденды", ["1010"]),
                new("03", "Операции с ЦБ и ПФИ", ["1530", "1531", "1533"]),
            ];
        }

        return
        [
            new("001", "Дивиденды", ["1010"]),
            new("003", "Операции с ЦБ и ПФИ", ["1530", "1531", "1533"]),
        ];
    }

    public static (decimal Tax13, decimal Tax15) SplitProgressiveTax(decimal taxBase, int taxYear)
    {
        if (taxBase <= 0) return (0, 0);

        var threshold = ProgressiveThreshold(taxYear);
        var base13 = Math.Min(taxBase, threshold);
        var base15 = Math.Max(0, taxBase - threshold);
        return (base13 * Rate13, base15 * Rate15);
    }
}

public sealed record DeclarationGroupRule(
    string GroupCode,
    string Title,
    string[] IncomeCodes);
