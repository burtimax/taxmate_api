using TaxMate.Modules.UltimaBcs.Domain;
using TaxMate.TaxKit.Models;

namespace TaxMate.Modules.UltimaBcs.Application.Abstractions;

public enum TaxReportConflictAction
{
    None = 0,
    OpenExisting = 1,
    Overwrite = 2,
    Cancel = 3
}

public sealed class TaxReportSummary
{
    public Guid Id { get; set; }
    public Guid? ClientId { get; set; }
    public string? ClientName { get; set; }
    public int TaxYear { get; set; }
    public DateOnly PeriodFrom { get; set; }
    public DateOnly PeriodTo { get; set; }
    public string ReportType { get; set; } = "";
    public string? SourceFileName { get; set; }
    public string? Agreement { get; set; }
    public string Status { get; set; } = "";
    public string? SessionId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}

public sealed class TaxReportSnapshot
{
    public TaxReportSummary Summary { get; set; } = new();
    public UltimaBcsReportDocument? Document { get; set; }
    public TaxCalculationResult? Calculation { get; set; }
    public List<ManualAdjustment> ManualExpenses { get; set; } = [];
}

public sealed class TaxReportSaveRequest
{
    public Guid? ClientId { get; set; }
    public int TaxYear { get; set; }
    public DateOnly PeriodFrom { get; set; }
    public DateOnly PeriodTo { get; set; }
    public string ReportType { get; set; } = ReportTypeIds.UltimaBcs;
    public string? SourceFileName { get; set; }
    public string? BrokerName { get; set; }
    public string? Agreement { get; set; }
    public string? SessionId { get; set; }
    public string Status { get; set; } = "Draft";
    public UltimaBcsReportDocument Document { get; set; } = new();
    public TaxCalculationResult Calculation { get; set; } = new();
    public IReadOnlyList<ManualAdjustment> ManualExpenses { get; set; } = [];
    public bool OverwriteExisting { get; set; }
}

public sealed class TaxReportConflict
{
    public Guid ExistingReportId { get; set; }
    public TaxReportSummary Existing { get; set; } = new();
}

public interface ITaxReportStore
{
    Task<TaxReportSummary?> FindActiveAsync(Guid clientId, int taxYear, string reportType, CancellationToken ct = default);
    Task<TaxReportSummary?> FindActiveByAgreementKeyAsync(string agreementKey, int taxYear, string reportType, CancellationToken ct = default);
    Task<TaxReportSnapshot?> GetAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<TaxReportSummary>> ListByClientAsync(Guid clientId, CancellationToken ct = default);
    Task<IReadOnlyList<TaxReportSummary>> ListAsync(CancellationToken ct = default);
    Task<(TaxReportSnapshot? Saved, TaxReportConflict? Conflict)> SaveAsync(TaxReportSaveRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid reportId, CancellationToken ct = default);
    Task SetClientAsync(Guid reportId, Guid? clientId, CancellationToken ct = default);
    Task ClearClientAsync(Guid clientId, CancellationToken ct = default);
    Task UpdateSnapshotAsync(
        Guid reportId,
        TaxCalculationResult calculation,
        IReadOnlyList<ManualAdjustment> manualExpenses,
        string? sessionId,
        string? status = null,
        CancellationToken ct = default);
}
