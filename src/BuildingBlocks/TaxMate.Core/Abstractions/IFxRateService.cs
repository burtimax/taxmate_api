namespace TaxMate.Core.Abstractions;

/// <summary>
/// Единственная точка доступа к курсам валют для расчётов и стартовой синхронизации.
/// </summary>
public interface IFxRateService
{
    Task EnsureRatesAsync(IEnumerable<(string Currency, DateOnly Date)> requests, CancellationToken ct = default);

    decimal? GetRate(string currency, DateOnly date);

    /// <summary>
    /// Заполнить пропуски USD/EUR в диапазоне [from, to] (официальные курсы ЦБ + перенос на выходные).
    /// </summary>
    Task SyncMissingAsync(DateOnly from, DateOnly to, CancellationToken ct = default);
}
