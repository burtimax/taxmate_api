using Microsoft.EntityFrameworkCore;
using TaxMate.Core.Abstractions;
using TaxMate.Modules.Platform.Infrastructure.Persistence.Entities;

namespace TaxMate.Modules.Platform.Infrastructure.Persistence;

public sealed class FxRateStore : IFxRateStore
{
    private readonly PlatformDbContext _db;

    public FxRateStore(PlatformDbContext db) => _db = db;

    public async Task<HashSet<DateOnly>> GetExistingDatesAsync(
        string currency,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default)
    {
        var code = currency.ToUpperInvariant();
        var dates = await _db.FxRates.AsNoTracking()
            .Where(x => x.Currency == code && x.RateDate >= from && x.RateDate <= to)
            .Select(x => x.RateDate)
            .ToListAsync(ct);
        return dates.ToHashSet();
    }

    public async Task<decimal?> GetRateAsync(string currency, DateOnly date, CancellationToken ct = default)
    {
        var code = currency.ToUpperInvariant();
        return await _db.FxRates.AsNoTracking()
            .Where(x => x.Currency == code && x.RateDate == date)
            .Select(x => (decimal?)x.Rate)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<decimal?> GetNearestRateAsync(
        string currency,
        DateOnly date,
        int maxLookbackDays,
        CancellationToken ct = default)
    {
        var code = currency.ToUpperInvariant();
        var minDate = date.AddDays(-maxLookbackDays);
        return await _db.FxRates.AsNoTracking()
            .Where(x => x.Currency == code && x.RateDate <= date && x.RateDate >= minDate)
            .OrderByDescending(x => x.RateDate)
            .Select(x => (decimal?)x.Rate)
            .FirstOrDefaultAsync(ct);
    }

    public async Task UpsertAsync(IReadOnlyList<FxRateWrite> rates, CancellationToken ct = default)
    {
        if (rates.Count == 0) return;

        var byCurrency = rates.GroupBy(x => x.Currency.ToUpperInvariant());
        foreach (var group in byCurrency)
        {
            var currency = group.Key;
            var dates = group.Select(x => x.RateDate).Distinct().ToList();
            var min = dates.Min();
            var max = dates.Max();

            var existing = await _db.FxRates
                .Where(x => x.Currency == currency && x.RateDate >= min && x.RateDate <= max)
                .ToListAsync(ct);
            var map = existing.ToDictionary(x => x.RateDate);

            foreach (var write in group)
            {
                if (map.TryGetValue(write.RateDate, out var entity))
                {
                    entity.Rate = write.Rate;
                    entity.IsOfficial = write.IsOfficial;
                }
                else
                {
                    var created = new FxRateEntity
                    {
                        Id = Guid.CreateVersion7(),
                        Currency = currency,
                        RateDate = write.RateDate,
                        Rate = write.Rate,
                        IsOfficial = write.IsOfficial
                    };
                    _db.FxRates.Add(created);
                    map[write.RateDate] = created;
                }
            }
        }

        await _db.SaveChangesAsync(ct);
    }
}
