namespace TaxMate.Core.Abstractions;

public sealed class ReportCatalogEntry
{
    public Guid Id { get; set; }
    public Guid? ClientId { get; set; }
    public string? ClientName { get; set; }
    public string ReportTypeId { get; set; } = "";
    public Guid ModuleReportId { get; set; }
    public int? TaxYear { get; set; }
    public DateOnly? PeriodFrom { get; set; }
    public DateOnly? PeriodTo { get; set; }
    public string? Title { get; set; }
    public string Status { get; set; } = "Draft";
    public string? SourceFileName { get; set; }
    public string? Agreement { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}

public sealed class ReportCatalogUpsert
{
    public Guid? ClientId { get; set; }
    public string ReportTypeId { get; set; } = "";
    public Guid ModuleReportId { get; set; }
    public int? TaxYear { get; set; }
    public DateOnly? PeriodFrom { get; set; }
    public DateOnly? PeriodTo { get; set; }
    public string? Title { get; set; }
    public string Status { get; set; } = "Draft";
    public string? SourceFileName { get; set; }
    public string? Agreement { get; set; }
}

public interface IReportCatalogWriter
{
    Task UpsertAsync(ReportCatalogUpsert entry, CancellationToken ct = default);
    Task SoftDeleteByModuleReportAsync(string reportTypeId, Guid moduleReportId, CancellationToken ct = default);
    Task SetClientAsync(string reportTypeId, Guid moduleReportId, Guid? clientId, CancellationToken ct = default);
    Task ClearClientAsync(Guid clientId, CancellationToken ct = default);
}

public interface IReportCatalogReader
{
    Task<IReadOnlyList<ReportCatalogEntry>> ListAsync(CancellationToken ct = default);
    Task<IReadOnlyList<ReportCatalogEntry>> ListByClientAsync(Guid clientId, CancellationToken ct = default);
    Task<ReportCatalogEntry?> GetByModuleReportAsync(string reportTypeId, Guid moduleReportId, CancellationToken ct = default);
    Task<ReportCatalogEntry?> GetByModuleReportIdAsync(Guid moduleReportId, CancellationToken ct = default);
    Task<int> CountByClientAsync(Guid clientId, CancellationToken ct = default);
}
