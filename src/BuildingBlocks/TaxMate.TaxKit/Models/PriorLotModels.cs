namespace TaxMate.TaxKit.Models;

/// <summary>
/// Лот из БД для FIFO (открытая позиция прошлых лет).
/// </summary>
public sealed class PriorSecurityLot
{
    public Guid LotId { get; set; }
    public string InstrumentKey { get; set; } = "";
    public string? TradeId { get; set; }
    public DateOnly PurchaseDate { get; set; }
    public string Currency { get; set; } = "USD";
    public decimal RemainingQty { get; set; }
    public decimal UnitCostFx { get; set; }
    public decimal CommissionFxPerUnit { get; set; }
    public string AssetKind { get; set; } = "share";
}

/// <summary>
/// Остаток открытой позиции после расчёта года (без НБ).
/// </summary>
public sealed class OpenPositionCarry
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
    public decimal CommissionFx { get; set; }
    public string? TaxCodeHint { get; set; }
    public string? Venue { get; set; }
}

public sealed class LotConsumption
{
    public Guid LotId { get; set; }
    public decimal QuantityConsumed { get; set; }
}

