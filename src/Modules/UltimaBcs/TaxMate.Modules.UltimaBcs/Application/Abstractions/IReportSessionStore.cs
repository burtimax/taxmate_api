using TaxMate.Modules.UltimaBcs.Domain;
using TaxMate.TaxKit.Models;

namespace TaxMate.Modules.UltimaBcs.Application.Abstractions;

public sealed class ReportSession
{
    public string SessionId { get; set; } = "";
    public string ReportTypeId { get; set; } = "";
    public string? FileName { get; set; }
    public Guid? ReportId { get; set; }
    public Guid? ClientId { get; set; }
    public UltimaBcsReportDocument Document { get; set; } = new();
    public TaxCalculationResult Calculation { get; set; } = new();
    public List<ManualAdjustment> ManualExpenses { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public interface IReportSessionStore
{
    void Save(ReportSession session);
    ReportSession? Get(string sessionId);
    void Remove(string sessionId);
}
