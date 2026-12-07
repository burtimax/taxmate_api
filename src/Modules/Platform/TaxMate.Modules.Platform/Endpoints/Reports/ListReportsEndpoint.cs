using FastEndpoints;
using TaxMate.Core.Abstractions;

namespace TaxMate.Modules.Platform.Endpoints.Reports;

/// <summary>
/// Общий список отчётов всех модулей (из каталога).
/// </summary>
public sealed class ListReportsEndpoint : EndpointWithoutRequest<IReadOnlyList<ReportCatalogEntry>>
{
    private readonly IReportCatalogReader _catalog;

    public ListReportsEndpoint(IReportCatalogReader catalog) => _catalog = catalog;

    public override void Configure()
    {
        Get("");
        Group<ReportsGroupEndpoints>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var list = await _catalog.ListAsync(ct);
        await SendAsync(list, cancellation: ct);
    }
}
