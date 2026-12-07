using Microsoft.EntityFrameworkCore;
using TaxMate.Core.Abstractions;
using TaxMate.Modules.Platform.Infrastructure.Persistence.Entities;

namespace TaxMate.Modules.Platform.Infrastructure.Persistence;

/// <summary>
/// Единый каталог отчётов: модули пишут витринные поля через <see cref="IReportCatalogWriter"/>,
/// Platform-эндпоинты читают через <see cref="IReportCatalogReader"/>.
/// </summary>
public sealed class ReportCatalogStore : IReportCatalogWriter, IReportCatalogReader
{
    private readonly PlatformDbContext _db;

    public ReportCatalogStore(PlatformDbContext db) => _db = db;

    // ---- Writer ----

    /// <summary>
    /// Идемпотентный upsert по паре (ReportTypeId, ModuleReportId).
    /// </summary>
    public async Task UpsertAsync(ReportCatalogUpsert entry, CancellationToken ct = default)
    {
        var typeId = entry.ReportTypeId.Trim();
        var existing = await _db.ReportCatalogEntries
            .FirstOrDefaultAsync(x => x.ReportTypeId == typeId && x.ModuleReportId == entry.ModuleReportId, ct);

        if (existing is null)
        {
            existing = new ReportCatalogEntity
            {
                Id = Guid.CreateVersion7(),
                ReportTypeId = typeId,
                ModuleReportId = entry.ModuleReportId
            };
            _db.ReportCatalogEntries.Add(existing);
        }

        existing.ClientId = entry.ClientId;
        existing.TaxYear = entry.TaxYear;
        existing.PeriodFrom = entry.PeriodFrom;
        existing.PeriodTo = entry.PeriodTo;
        existing.Title = entry.Title;
        existing.Status = string.IsNullOrWhiteSpace(entry.Status) ? "Draft" : entry.Status;
        existing.SourceFileName = entry.SourceFileName;
        existing.Agreement = entry.Agreement;

        await _db.SaveChangesAsync(ct);
    }

    public async Task SoftDeleteByModuleReportAsync(
        string reportTypeId,
        Guid moduleReportId,
        CancellationToken ct = default)
    {
        var rows = await _db.ReportCatalogEntries
            .Where(x => x.ReportTypeId == reportTypeId && x.ModuleReportId == moduleReportId)
            .ToListAsync(ct);
        if (rows.Count == 0) return;

        // SetByUserIdInterceptor превращает Delete в soft-delete.
        _db.ReportCatalogEntries.RemoveRange(rows);
        await _db.SaveChangesAsync(ct);
    }

    public async Task SetClientAsync(
        string reportTypeId,
        Guid moduleReportId,
        Guid? clientId,
        CancellationToken ct = default)
    {
        var entry = await _db.ReportCatalogEntries
            .FirstOrDefaultAsync(x => x.ReportTypeId == reportTypeId && x.ModuleReportId == moduleReportId, ct);
        if (entry is null) return;

        entry.ClientId = clientId;
        await _db.SaveChangesAsync(ct);
    }

    public async Task ClearClientAsync(Guid clientId, CancellationToken ct = default)
    {
        var rows = await _db.ReportCatalogEntries
            .Where(x => x.ClientId == clientId)
            .ToListAsync(ct);
        if (rows.Count == 0) return;

        foreach (var row in rows)
            row.ClientId = null;

        await _db.SaveChangesAsync(ct);
    }

    // ---- Reader ----

    public async Task<IReadOnlyList<ReportCatalogEntry>> ListAsync(CancellationToken ct = default)
    {
        return await QueryWithClient(_db.ReportCatalogEntries.AsNoTracking())
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ReportCatalogEntry>> ListByClientAsync(
        Guid clientId,
        CancellationToken ct = default)
    {
        return await QueryWithClient(_db.ReportCatalogEntries.AsNoTracking().Where(x => x.ClientId == clientId))
            .ToListAsync(ct);
    }

    public async Task<ReportCatalogEntry?> GetByModuleReportAsync(
        string reportTypeId,
        Guid moduleReportId,
        CancellationToken ct = default)
    {
        return await QueryWithClient(_db.ReportCatalogEntries.AsNoTracking()
                .Where(x => x.ReportTypeId == reportTypeId && x.ModuleReportId == moduleReportId))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<ReportCatalogEntry?> GetByModuleReportIdAsync(
        Guid moduleReportId,
        CancellationToken ct = default)
    {
        return await QueryWithClient(_db.ReportCatalogEntries.AsNoTracking()
                .Where(x => x.ModuleReportId == moduleReportId))
            .FirstOrDefaultAsync(ct);
    }

    public Task<int> CountByClientAsync(Guid clientId, CancellationToken ct = default)
        => _db.ReportCatalogEntries.AsNoTracking().CountAsync(x => x.ClientId == clientId, ct);

    /// <summary>
    /// Left join с клиентами (имя клиента для списка) + проекция в контракт Core. Новые записи — первыми.
    /// </summary>
    private IQueryable<ReportCatalogEntry> QueryWithClient(IQueryable<ReportCatalogEntity> source)
    {
        return
            from e in source
            join c in _db.Clients.AsNoTracking() on e.ClientId equals c.Id into clientGroup
            from c in clientGroup.DefaultIfEmpty()
            orderby (e.UpdatedAt ?? e.CreatedAt) descending
            select new ReportCatalogEntry
            {
                Id = e.Id,
                ClientId = e.ClientId,
                ClientName = c != null ? c.FullName : null,
                ReportTypeId = e.ReportTypeId,
                ModuleReportId = e.ModuleReportId,
                TaxYear = e.TaxYear,
                PeriodFrom = e.PeriodFrom,
                PeriodTo = e.PeriodTo,
                Title = e.Title,
                Status = e.Status,
                SourceFileName = e.SourceFileName,
                Agreement = e.Agreement,
                CreatedAt = e.CreatedAt,
                UpdatedAt = e.UpdatedAt
            };
    }
}
