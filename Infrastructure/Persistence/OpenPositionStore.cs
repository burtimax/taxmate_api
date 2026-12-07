using Application.Abstractions;
using Infrastructure.Db.App;
using Infrastructure.Db.App.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence;

public sealed class OpenPositionStore : IOpenPositionStore
{
    private readonly AppDbContext _db;

    public OpenPositionStore(AppDbContext db) => _db = db;

    public async Task<IReadOnlyList<OpenPositionLotRecord>> GetOpenLotsAsync(
        Guid clientId,
        IEnumerable<string>? instrumentKeys = null,
        CancellationToken ct = default)
    {
        var keys = instrumentKeys?
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().ToUpperInvariant())
            .Distinct()
            .ToList();

        var q = _db.OpenPositionLots.AsNoTracking()
            .Where(x => x.ClientId == clientId && x.QuantityRemaining > 0);

        if (keys is { Count: > 0 })
            q = q.Where(x => keys.Contains(x.InstrumentKey.ToUpper()));

        var list = await q
            .OrderBy(x => x.PurchaseDate)
            .ThenBy(x => x.CreatedAt)
            .ToListAsync(ct);

        return list.Select(Map).ToList();
    }

    public async Task ReplaceClientOpenLotsFromReportAsync(
        Guid clientId,
        Guid sourceReportId,
        int taxYear,
        IReadOnlyList<OpenPositionLotWrite> remainingLots,
        IReadOnlyDictionary<Guid, decimal> consumedByLotId,
        CancellationToken ct = default)
    {
        if (consumedByLotId.Count > 0)
        {
            var ids = consumedByLotId.Keys.ToList();
            var existing = await _db.OpenPositionLots
                .Where(x => x.ClientId == clientId && ids.Contains(x.Id))
                .ToListAsync(ct);

            foreach (var lot in existing)
            {
                if (!consumedByLotId.TryGetValue(lot.Id, out var consumed)) continue;
                lot.QuantityRemaining = Math.Max(0, lot.QuantityRemaining - consumed);
            }
        }

        // Лоты, созданные этим отчётом ранее — пересоздаём по актуальному остатку года
        var priorFromReport = await _db.OpenPositionLots
            .Where(x => x.ClientId == clientId && x.SourceReportId == sourceReportId)
            .ToListAsync(ct);
        foreach (var old in priorFromReport)
            _db.OpenPositionLots.Remove(old);

        foreach (var lot in remainingLots.Where(x => x.QuantityRemaining > 0))
        {
            _db.OpenPositionLots.Add(new OpenPositionLotEntity
            {
                Id = Guid.CreateVersion7(),
                ClientId = clientId,
                OriginTaxYear = taxYear,
                InstrumentKey = lot.InstrumentKey.Trim().ToUpperInvariant(),
                Ticker = lot.Ticker,
                AssetKind = lot.AssetKind,
                QuantityRemaining = lot.QuantityRemaining,
                QuantityOriginal = lot.QuantityOriginal,
                PurchaseDate = lot.PurchaseDate,
                Currency = lot.Currency,
                PurchaseCostFx = lot.PurchaseCostFx,
                PurchaseCostRub = lot.PurchaseCostRub,
                CommissionFx = lot.CommissionFx,
                CommissionRub = lot.CommissionRub,
                TaxCodeHint = lot.TaxCodeHint,
                Venue = lot.Venue,
                SourceReportId = sourceReportId
            });
        }

        await _db.SaveChangesAsync(ct);
    }

    public async Task RestoreConsumptionsAsync(
        IReadOnlyDictionary<Guid, decimal> consumedByLotId,
        CancellationToken ct = default)
    {
        if (consumedByLotId.Count == 0) return;

        var ids = consumedByLotId.Keys.ToList();
        var existing = await _db.OpenPositionLots
            .Where(x => ids.Contains(x.Id))
            .ToListAsync(ct);

        foreach (var lot in existing)
        {
            if (!consumedByLotId.TryGetValue(lot.Id, out var consumed)) continue;
            lot.QuantityRemaining = Math.Min(lot.QuantityOriginal, lot.QuantityRemaining + consumed);
        }

        await _db.SaveChangesAsync(ct);
    }

    private static OpenPositionLotRecord Map(OpenPositionLotEntity e) => new()
    {
        Id = e.Id,
        ClientId = e.ClientId,
        OriginTaxYear = e.OriginTaxYear,
        InstrumentKey = e.InstrumentKey,
        Ticker = e.Ticker,
        AssetKind = e.AssetKind,
        QuantityRemaining = e.QuantityRemaining,
        QuantityOriginal = e.QuantityOriginal,
        PurchaseDate = e.PurchaseDate,
        Currency = e.Currency,
        PurchaseCostFx = e.PurchaseCostFx,
        PurchaseCostRub = e.PurchaseCostRub,
        CommissionFx = e.CommissionFx,
        CommissionRub = e.CommissionRub,
        TaxCodeHint = e.TaxCodeHint,
        Venue = e.Venue,
        SourceReportId = e.SourceReportId
    };
}
