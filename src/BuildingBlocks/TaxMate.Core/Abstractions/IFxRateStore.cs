namespace TaxMate.Core.Abstractions;

public sealed class FxRateRecord
{
    public Guid Id { get; set; }
    public string Currency { get; set; } = "";
    public DateOnly RateDate { get; set; }
    public decimal Rate { get; set; }
    public bool IsOfficial { get; set; }
}

public sealed class FxRateWrite
{
    public string Currency { get; set; } = "";
    public DateOnly RateDate { get; set; }
    public decimal Rate { get; set; }
    public bool IsOfficial { get; set; }
}

/// <summary>
/// Persist-слой курсов. Используется только из Platform FxRateService.
/// </summary>
public interface IFxRateStore
{
    Task<HashSet<DateOnly>> GetExistingDatesAsync(string currency, DateOnly from, DateOnly to, CancellationToken ct = default);

    Task<decimal?> GetRateAsync(string currency, DateOnly date, CancellationToken ct = default);

    Task<decimal?> GetNearestRateAsync(string currency, DateOnly date, int maxLookbackDays, CancellationToken ct = default);

    /// <summary>Вставляет отсутствующие курсы; уже существующие даты не перезаписывает.</summary>
    Task UpsertAsync(IReadOnlyList<FxRateWrite> rates, CancellationToken ct = default);
}
