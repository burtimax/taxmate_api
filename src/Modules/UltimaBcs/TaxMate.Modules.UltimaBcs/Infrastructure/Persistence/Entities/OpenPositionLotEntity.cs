using Microsoft.EntityFrameworkCore;

namespace TaxMate.Modules.UltimaBcs.Infrastructure.Persistence.Entities;

/// <summary>
/// Открытый лот ЦБ / актива без налоговой базы в периоде покупки.
/// Принадлежит отчёту-источнику; клиент определяется через <see cref="TaxReportEntity.ClientId"/>.
/// </summary>
public class OpenPositionLotEntity : ModuleBaseEntity
{
    [Comment("Год происхождения лота.")]
    public int OriginTaxYear { get; set; }

    [Comment("ISIN / ключ инструмента.")]
    public string InstrumentKey { get; set; } = "";

    [Comment("Trade ID покупки / открытия позиции.")]
    public string? TradeId { get; set; }

    [Comment("Тикер / эмитент.")]
    public string? Ticker { get; set; }

    [Comment("Вид актива: share, bond, other.")]
    public string AssetKind { get; set; } = "share";

    [Comment("Остаток количества.")]
    public decimal QuantityRemaining { get; set; }

    [Comment("Исходное количество.")]
    public decimal QuantityOriginal { get; set; }

    [Comment("Дата покупки.")]
    public DateOnly PurchaseDate { get; set; }

    [Comment("Валюта покупки.")]
    public string Currency { get; set; } = "USD";

    [Comment("Себестоимость покупки в валюте (без комиссии).")]
    public decimal PurchaseCostFx { get; set; }

    [Comment("Себестоимость покупки в рублях.")]
    public decimal? PurchaseCostRub { get; set; }

    [Comment("Комиссия покупки в валюте.")]
    public decimal CommissionFx { get; set; }

    [Comment("Комиссия покупки в рублях.")]
    public decimal? CommissionRub { get; set; }

    [Comment("Подсказка кода дохода 1530/1531.")]
    public string? TaxCodeHint { get; set; }

    [Comment("Площадка (venue).")]
    public string? Venue { get; set; }

    [Comment("Отчёт-источник.")]
    public Guid SourceReportId { get; set; }

    public TaxReportEntity SourceReport { get; set; } = null!;
}
