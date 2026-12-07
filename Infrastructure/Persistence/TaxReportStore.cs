using System.Text.Json;
using Application.Abstractions;
using Domain.Reports.UltimaBcs;
using Domain.Tax;
using Infrastructure.Db.App;
using Infrastructure.Db.App.Entities;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence;

public sealed class TaxReportStore : ITaxReportStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    private readonly AppDbContext _db;

    public TaxReportStore(AppDbContext db) => _db = db;

    public async Task<TaxReportSummary?> FindActiveAsync(
        Guid clientId,
        int taxYear,
        string reportType,
        CancellationToken ct = default)
    {
        var entity = await _db.TaxReports.AsNoTracking()
            .Include(x => x.Client)
            .FirstOrDefaultAsync(x =>
                x.ClientId == clientId &&
                x.TaxYear == taxYear &&
                x.ReportType == reportType, ct);
        return entity is null ? null : MapSummary(entity);
    }

    public async Task<TaxReportSnapshot?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await _db.TaxReports.AsNoTracking()
            .Include(x => x.Client)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        return entity is null ? null : MapSnapshot(entity);
    }

    public async Task<IReadOnlyList<TaxReportSummary>> ListByClientAsync(Guid clientId, CancellationToken ct = default)
    {
        var list = await _db.TaxReports.AsNoTracking()
            .Include(x => x.Client)
            .Where(x => x.ClientId == clientId)
            .OrderByDescending(x => x.TaxYear)
            .ThenByDescending(x => x.UpdatedAt ?? x.CreatedAt)
            .ToListAsync(ct);
        return list.Select(MapSummary).ToList();
    }

    public async Task<IReadOnlyList<TaxReportSummary>> ListAsync(CancellationToken ct = default)
    {
        var list = await _db.TaxReports.AsNoTracking()
            .Include(x => x.Client)
            .OrderByDescending(x => x.TaxYear)
            .ThenBy(x => x.Client!.FullName)
            .ToListAsync(ct);
        return list.Select(MapSummary).ToList();
    }

    public async Task<(TaxReportSnapshot? Saved, TaxReportConflict? Conflict)> SaveAsync(
        TaxReportSaveRequest request,
        CancellationToken ct = default)
    {
        var existing = await _db.TaxReports
            .Include(x => x.Client)
            .FirstOrDefaultAsync(x =>
                x.ClientId == request.ClientId &&
                x.TaxYear == request.TaxYear &&
                x.ReportType == request.ReportType, ct);

        if (existing is not null && !request.OverwriteExisting)
        {
            return (null, new TaxReportConflict
            {
                ExistingReportId = existing.Id,
                Existing = MapSummary(existing)
            });
        }

        TaxReportEntity entity;
        if (existing is not null)
        {
            entity = existing;
        }
        else
        {
            entity = new TaxReportEntity
            {
                Id = Guid.CreateVersion7(),
                ClientId = request.ClientId
            };
            _db.TaxReports.Add(entity);
        }

        entity.TaxYear = request.TaxYear;
        entity.PeriodFrom = request.PeriodFrom;
        entity.PeriodTo = request.PeriodTo;
        entity.ReportType = request.ReportType;
        entity.SourceFileName = request.SourceFileName;
        entity.BrokerName = request.BrokerName;
        entity.Agreement = request.Agreement;
        entity.SessionId = request.SessionId;
        entity.Status = ParseStatus(request.Status);
        entity.DocumentJson = JsonSerializer.Serialize(request.Document, JsonOptions);
        entity.CalculationJson = JsonSerializer.Serialize(request.Calculation, JsonOptions);
        entity.ManualExpensesJson = JsonSerializer.Serialize(request.ManualExpenses, JsonOptions);

        await _db.SaveChangesAsync(ct);

        await _db.Entry(entity).Reference(x => x.Client).LoadAsync(ct);
        return (MapSnapshot(entity), null);
    }

    public async Task UpdateSnapshotAsync(
        Guid reportId,
        TaxCalculationResult calculation,
        IReadOnlyList<ManualExpenseOverride> manualExpenses,
        string? sessionId,
        string? status = null,
        CancellationToken ct = default)
    {
        var entity = await _db.TaxReports.FirstOrDefaultAsync(x => x.Id == reportId, ct)
                     ?? throw new InvalidOperationException("Отчёт не найден");

        entity.CalculationJson = JsonSerializer.Serialize(calculation, JsonOptions);
        entity.ManualExpensesJson = JsonSerializer.Serialize(manualExpenses, JsonOptions);
        if (!string.IsNullOrWhiteSpace(sessionId))
            entity.SessionId = sessionId;
        if (!string.IsNullOrWhiteSpace(status))
            entity.Status = ParseStatus(status);

        await _db.SaveChangesAsync(ct);
    }

    private static TaxReportStatus ParseStatus(string? status) =>
        Enum.TryParse<TaxReportStatus>(status, true, out var value) ? value : TaxReportStatus.Draft;

    private static TaxReportSummary MapSummary(TaxReportEntity e) => new()
    {
        Id = e.Id,
        ClientId = e.ClientId,
        ClientName = e.Client?.FullName,
        TaxYear = e.TaxYear,
        PeriodFrom = e.PeriodFrom,
        PeriodTo = e.PeriodTo,
        ReportType = e.ReportType,
        SourceFileName = e.SourceFileName,
        Agreement = e.Agreement,
        Status = e.Status.ToString(),
        SessionId = e.SessionId,
        CreatedAt = e.CreatedAt,
        UpdatedAt = e.UpdatedAt
    };

    private static TaxReportSnapshot MapSnapshot(TaxReportEntity e)
    {
        return new TaxReportSnapshot
        {
            Summary = MapSummary(e),
            Document = Deserialize<UltimaBcsReportDocument>(e.DocumentJson),
            Calculation = Deserialize<TaxCalculationResult>(e.CalculationJson),
            ManualExpenses = Deserialize<List<ManualExpenseOverride>>(e.ManualExpensesJson) ?? []
        };
    }

    private static T? Deserialize<T>(string? json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        return JsonSerializer.Deserialize<T>(json, JsonOptions);
    }
}
