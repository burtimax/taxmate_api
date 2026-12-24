namespace TaxMate.Modules.UltimaBcs.Application.Abstractions;

public sealed class OpenPositionLotRecord
{
    public Guid Id { get; set; }
    public int OriginTaxYear { get; set; }
    public string InstrumentKey { get; set; } = "";
    public string? TradeId { get; set; }
    public string? Ticker { get; set; }
    public string AssetKind { get; set; } = "share";
    public decimal QuantityRemaining { get; set; }
    public decimal QuantityOriginal { get; set; }
    public DateOnly PurchaseDate { get; set; }
    public string Currency { get; set; } = "USD";
    public decimal PurchaseCostFx { get; set; }
    public decimal? PurchaseCostRub { get; set; }
    public decimal CommissionFx { get; set; }
    public decimal? CommissionRub { get; set; }
    public string? TaxCodeHint { get; set; }
    public string? Venue { get; set; }
    public Guid SourceReportId { get; set; }

    public decimal UnitCostFx =>
        QuantityOriginal > 0
            ? (PurchaseCostFx + CommissionFx) / QuantityOriginal
            : 0;
}

public sealed class OpenPositionLotWrite
{
    public string InstrumentKey { get; set; } = "";
    public string? TradeId { get; set; }
    public string? Ticker { get; set; }
    public string AssetKind { get; set; } = "share";
    public decimal QuantityRemaining { get; set; }
    public decimal QuantityOriginal { get; set; }
    public DateOnly PurchaseDate { get; set; }
    public string Currency { get; set; } = "USD";
    public decimal PurchaseCostFx { get; set; }
    public decimal? PurchaseCostRub { get; set; }
    public decimal CommissionFx { get; set; }
    public decimal? CommissionRub { get; set; }
    public string? TaxCodeHint { get; set; }
    public string? Venue { get; set; }
}

public interface IOpenPositionStore
{
    /// <summary>
    /// Открытые лоты клиента: через tax_reports.ClientId → SourceReportId.
    /// </summary>
    Task<IReadOnlyList<OpenPositionLotRecord>> GetOpenLotsAsync(
        Guid clientId,
        IEnumerable<string>? instrumentKeys = null,
        CancellationToken ct = default);

    Task ReplaceOpenLotsFromReportAsync(
        Guid sourceReportId,
        int taxYear,
        IReadOnlyList<OpenPositionLotWrite> remainingLots,
        IReadOnlyDictionary<Guid, decimal> consumedByLotId,
        CancellationToken ct = default);

    /// <summary>
    /// Перед перезаписью отчёта вернуть количество, списанное прошлым снимком.
    /// </summary>
    Task RestoreConsumptionsAsync(
        IReadOnlyDictionary<Guid, decimal> consumedByLotId,
        CancellationToken ct = default);

    /// <summary>Мягко удалить лоты, созданные этим отчётом.</summary>
    Task SoftDeleteByReportAsync(Guid sourceReportId, CancellationToken ct = default);
}
