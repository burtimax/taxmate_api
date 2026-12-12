using System.Collections.Concurrent;
using TaxMate.Core.Abstractions;
using Microsoft.Extensions.Logging;

namespace TaxMate.Modules.Platform.Infrastructure.Rates;

public sealed class FxRateService : IFxRateService
{
    private static readonly string[] SyncCurrencies = ["USD", "EUR"];

    private readonly IFxRateStore _store;
    private readonly CbrFxRateClient _cbr;
    private readonly ILogger<FxRateService> _logger;
    private readonly ConcurrentDictionary<string, decimal> _cache = new(StringComparer.OrdinalIgnoreCase);

    public FxRateService(IFxRateStore store, CbrFxRateClient cbr, ILogger<FxRateService> logger)
    {
        _store = store;
        _cbr = cbr;
        _logger = logger;
    }

    public decimal? GetRate(string currency, DateOnly date)
    {
        if (string.Equals(currency, "RUB", StringComparison.OrdinalIgnoreCase))
            return 1m;

        var code = currency.ToUpperInvariant();
        if (_cache.TryGetValue(Key(code, date), out var rate))
            return rate;

        for (var back = 1; back <= 14; back++)
        {
            if (_cache.TryGetValue(Key(code, date.AddDays(-back)), out var prev))
            {
                _cache[Key(code, date)] = prev;
                return prev;
            }
        }

        return null;
    }

    public async Task EnsureRatesAsync(
        IEnumerable<(string Currency, DateOnly Date)> requests,
        CancellationToken ct = default)
    {
        var needed = requests
            .Where(r => !string.Equals(r.Currency, "RUB", StringComparison.OrdinalIgnoreCase))
            .Where(r => _cbr.SupportsCurrency(r.Currency))
            .Select(r => (Currency: r.Currency.ToUpperInvariant(), r.Date))
            .Distinct()
            .ToList();

        if (needed.Count == 0) return;

        foreach (var currencyGroup in needed.GroupBy(x => x.Currency))
        {
            var currency = currencyGroup.Key;
            var dates = currencyGroup.Select(x => x.Date).Distinct().OrderBy(x => x).ToList();
            var missing = new List<DateOnly>();

            foreach (var date in dates)
            {
                if (_cache.ContainsKey(Key(currency, date)))
                    continue;

                var fromDb = await _store.GetRateAsync(currency, date, ct);
                if (fromDb is not null)
                {
                    _cache[Key(currency, date)] = fromDb.Value;
                    continue;
                }

                var nearest = await _store.GetNearestRateAsync(currency, date, 14, ct);
                if (nearest is not null)
                {
                    _cache[Key(currency, date)] = nearest.Value;
                    continue;
                }

                missing.Add(date);
            }

            if (missing.Count == 0) continue;

            var from = missing.Min().AddDays(-14);
            var to = missing.Max().AddDays(3);
            await FetchOfficialAndUpsertAsync(currency, from, to, ct);
            await MaterializeCalendarGapsAsync(currency, missing.Min(), missing.Max(), ct);

            foreach (var date in missing)
            {
                if (_cache.ContainsKey(Key(currency, date))) continue;

                for (var back = 0; back <= 14; back++)
                {
                    var prev = date.AddDays(-back);
                    if (_cache.TryGetValue(Key(currency, prev), out var rate))
                    {
                        _cache[Key(currency, date)] = rate;
                        break;
                    }

                    var dbRate = await _store.GetRateAsync(currency, prev, ct);
                    if (dbRate is not null)
                    {
                        _cache[Key(currency, date)] = dbRate.Value;
                        break;
                    }
                }
            }
        }
    }

    public async Task SyncMissingAsync(DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        if (to < from) return;

        foreach (var currency in SyncCurrencies)
        {
            var existing = await _store.GetExistingDatesAsync(currency, from, to, ct);
            DateOnly? missingMin = null;
            DateOnly? missingMax = null;
            var missingCount = 0;
            for (var d = from; d <= to; d = d.AddDays(1))
            {
                if (existing.Contains(d)) continue;
                missingCount++;
                missingMin = missingMin is null || d < missingMin ? d : missingMin;
                missingMax = missingMax is null || d > missingMax ? d : missingMax;
            }

            if (missingCount == 0 || missingMin is null || missingMax is null)
            {
                _logger.LogInformation("Курсы {Currency}: пропусков в {From}-{To} нет", currency, from, to);
                continue;
            }

            _logger.LogInformation(
                "Курсы {Currency}: отсутствует {Count} дат в {From}-{To}, догрузка ЦБ только вокруг пропусков…",
                currency, missingCount, from, to);

            // Не тянем весь архив с 2022: только окно пропусков (+ lookback для переноса на выходные).
            var loadFrom = missingMin.Value.AddDays(-14);
            await FetchOfficialAndUpsertAsync(currency, loadFrom, missingMax.Value, ct);
            await MaterializeCalendarGapsAsync(currency, missingMin.Value, missingMax.Value, ct);
        }
    }

    private async Task FetchOfficialAndUpsertAsync(
        string currency,
        DateOnly from,
        DateOnly to,
        CancellationToken ct)
    {
        var points = await _cbr.LoadRangeAsync(currency, from, to, ct);
        if (points.Count == 0) return;

        var writes = points.Select(p => new FxRateWrite
        {
            Currency = currency,
            RateDate = p.Date,
            Rate = p.Rate,
            IsOfficial = true
        }).ToList();

        foreach (var p in points)
            _cache[Key(currency, p.Date)] = p.Rate;

        await _store.UpsertAsync(writes, ct);
    }

    private async Task MaterializeCalendarGapsAsync(
        string currency,
        DateOnly from,
        DateOnly to,
        CancellationToken ct)
    {
        var existing = await _store.GetExistingDatesAsync(currency, from, to, ct);

        // Якорь до начала диапазона
        decimal? lastRate = await _store.GetNearestRateAsync(currency, from, 30, ct);
        if (lastRate is null && _cache.TryGetValue(Key(currency, from), out var cachedFrom))
            lastRate = cachedFrom;

        var gapWrites = new List<FxRateWrite>();
        for (var d = from; d <= to; d = d.AddDays(1))
        {
            if (existing.Contains(d))
            {
                var dbRate = await _store.GetRateAsync(currency, d, ct);
                if (dbRate is not null)
                {
                    lastRate = dbRate;
                    _cache[Key(currency, d)] = dbRate.Value;
                }
                else if (_cache.TryGetValue(Key(currency, d), out var cached))
                {
                    lastRate = cached;
                }

                continue;
            }

            if (_cache.TryGetValue(Key(currency, d), out var fromCache))
            {
                // Официальный курс уже в кэше после Fetch, но ещё не считался existing
                // (не должно случаться после upsert — на всякий случай)
                lastRate = fromCache;
                gapWrites.Add(new FxRateWrite
                {
                    Currency = currency,
                    RateDate = d,
                    Rate = fromCache,
                    IsOfficial = true
                });
                continue;
            }

            if (lastRate is null)
                continue;

            gapWrites.Add(new FxRateWrite
            {
                Currency = currency,
                RateDate = d,
                Rate = lastRate.Value,
                IsOfficial = false
            });
            _cache[Key(currency, d)] = lastRate.Value;
        }

        if (gapWrites.Count > 0)
        {
            await _store.UpsertAsync(gapWrites, ct);
            _logger.LogInformation(
                "Курсы {Currency}: переносом/дозаписью заполнено {Count} дат",
                currency, gapWrites.Count);
        }
    }

    private static string Key(string currency, DateOnly date)
        => $"{currency.ToUpperInvariant()}|{date:yyyy-MM-dd}";
}
