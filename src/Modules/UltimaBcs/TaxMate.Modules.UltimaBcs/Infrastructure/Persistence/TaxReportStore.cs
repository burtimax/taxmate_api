using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TaxMate.Modules.UltimaBcs.Application.Abstractions;
using TaxMate.Modules.UltimaBcs.Domain;
using TaxMate.Modules.UltimaBcs.Infrastructure.Persistence.Entities;
using TaxMate.TaxKit.Models;

namespace TaxMate.Modules.UltimaBcs.Infrastructure.Persistence;

public sealed class TaxReportStore : ITaxReportStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    private readonly UltimaBcsDbContext _db;

    public TaxReportStore(UltimaBcsDbContext db) => _db = db;

    public async Task<TaxReportSummary?> FindActiveAsync(
        Guid clientId,
        int taxYear,
        string reportType,
        CancellationToken ct = default)
    {
        var entity = await _db.TaxReports.AsNoTracking()
            .FirstOrDefaultAsync(x =>
                x.ClientId == clientId &&
                x.TaxYear == taxYear &&
                x.ReportType == reportType, ct);
        return entity is null ? null : MapSummary(entity);
    }

    public async Task<TaxReportSummary?> FindActiveByAgreementKeyAsync(
        string agreementKey,
        int taxYear,
        string reportType,
        CancellationToken ct = default)
    {
        var key = agreementKey.Trim();
        if (string.IsNullOrEmpty(key)) return null;

        var candidates = await _db.TaxReports.AsNoTracking()
            .Where(x => x.TaxYear == taxYear && x.ReportType == reportType && x.Agreement != null)
            .ToListAsync(ct);

        var entity = candidates.FirstOrDefault(x =>
            string.Equals(ExtractAgreementKey(x.Agreement), key, StringComparison.OrdinalIgnoreCase));
        return entity is null ? null : MapSummary(entity);
    }

    public async Task<TaxReportSnapshot?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await _db.TaxReports.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        return entity is null ? null : MapSnapshot(entity);
    }

    public async Task<IReadOnlyList<TaxReportSummary>> ListByClientAsync(Guid clientId, CancellationToken ct = default)
    {
        var list = await _db.TaxReports.AsNoTracking()
            .Where(x => x.ClientId == clientId)
            .OrderByDescending(x => x.TaxYear)
            .ThenByDescending(x => x.UpdatedAt ?? x.CreatedAt)
            .ToListAsync(ct);
        return list.Select(MapSummary).ToList();
    }

    public async Task<IReadOnlyList<TaxReportSummary>> ListAsync(CancellationToken ct = default)
    {
        var list = await _db.TaxReports.AsNoTracking()
            .OrderByDescending(x => x.TaxYear)
            .ThenByDescending(x => x.UpdatedAt ?? x.CreatedAt)
            .ToListAsync(ct);
        return list.Select(MapSummary).ToList();
    }

    public async Task<(TaxReportSnapshot? Saved, TaxReportConflict? Conflict)> SaveAsync(
        TaxReportSaveRequest request,
        CancellationToken ct = default)
    {
        TaxReportEntity? existing = null;
        if (request.ClientId is Guid clientId)
        {
            existing = await _db.TaxReports
                .FirstOrDefaultAsync(x =>
                    x.ClientId == clientId &&
                    x.TaxYear == request.TaxYear &&
                    x.ReportType == request.ReportType, ct);
        }
        else
        {
            var key = ExtractAgreementKey(request.Agreement);
            if (!string.IsNullOrEmpty(key))
            {
                var candidates = await _db.TaxReports
                    .Where(x =>
                        x.ClientId == null &&
                        x.TaxYear == request.TaxYear &&
                        x.ReportType == request.ReportType &&
                        x.Agreement != null)
                    .ToListAsync(ct);
                existing = candidates.FirstOrDefault(x =>
                    string.Equals(ExtractAgreementKey(x.Agreement), key, StringComparison.OrdinalIgnoreCase));
            }
        }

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
                Id = Guid.CreateVersion7()
            };
            _db.TaxReports.Add(entity);
        }

        entity.ClientId = request.ClientId;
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

        return (MapSnapshot(entity), null);
    }

    public async Task DeleteAsync(Guid reportId, CancellationToken ct = default)
    {
        var entity = await _db.TaxReports.FirstOrDefaultAsync(x => x.Id == reportId, ct);
        if (entity is null) return;

        _db.TaxReports.Remove(entity);
        await _db.SaveChangesAsync(ct);
    }

    public async Task SetClientAsync(Guid reportId, Guid? clientId, CancellationToken ct = default)
    {
        var entity = await _db.TaxReports.FirstOrDefaultAsync(x => x.Id == reportId, ct);
        if (entity is null) return;

        entity.ClientId = clientId;
        await _db.SaveChangesAsync(ct);
    }

    public async Task ClearClientAsync(Guid clientId, CancellationToken ct = default)
    {
        var reports = await _db.TaxReports.Where(x => x.ClientId == clientId).ToListAsync(ct);
        foreach (var report in reports)
            report.ClientId = null;

        if (reports.Count > 0)
            await _db.SaveChangesAsync(ct);
    }

    public async Task UpdateSnapshotAsync(
        Guid reportId,
        TaxCalculationResult calculation,
        IReadOnlyList<ManualAdjustment> manualExpenses,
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

    private static string? ExtractAgreementKey(string? agreement)
    {
        if (string.IsNullOrWhiteSpace(agreement)) return null;
        return agreement.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
    }

    private static TaxReportSummary MapSummary(TaxReportEntity e) => new()
    {
        Id = e.Id,
        ClientId = e.ClientId,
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
            ManualExpenses = Deserialize<List<ManualAdjustment>>(e.ManualExpensesJson) ?? []
        };
    }

    private static T? Deserialize<T>(string? json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        return JsonSerializer.Deserialize<T>(json, JsonOptions);
    }
}
