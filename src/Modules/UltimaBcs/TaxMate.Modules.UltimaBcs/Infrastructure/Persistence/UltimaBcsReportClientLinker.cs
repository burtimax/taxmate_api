using TaxMate.Core.Abstractions;
using TaxMate.Modules.UltimaBcs.Application.Abstractions;
using TaxMate.Modules.UltimaBcs.Domain;

namespace TaxMate.Modules.UltimaBcs.Infrastructure.Persistence;

public sealed class UltimaBcsReportClientLinker : IReportClientLinker
{
    private readonly ITaxReportStore _reports;

    public UltimaBcsReportClientLinker(ITaxReportStore reports) => _reports = reports;

    public string ReportTypeId => ReportTypeIds.UltimaBcs;

    public Task SetClientAsync(Guid moduleReportId, Guid? clientId, CancellationToken ct = default)
        => _reports.SetClientAsync(moduleReportId, clientId, ct);

    public Task ClearClientAsync(Guid clientId, CancellationToken ct = default)
        => _reports.ClearClientAsync(clientId, ct);
}
