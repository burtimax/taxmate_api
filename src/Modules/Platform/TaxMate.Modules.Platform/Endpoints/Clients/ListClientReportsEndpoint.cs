using FastEndpoints;
using TaxMate.Core.Abstractions;

namespace TaxMate.Modules.Platform.Endpoints.Clients;

public sealed class ListClientReportsRequest
{
    public Guid ClientId { get; set; }
}

/// <summary>
/// Отчёты клиента из единого каталога (всех модулей).
/// </summary>
public sealed class ListClientReportsEndpoint : Endpoint<ListClientReportsRequest, IReadOnlyList<ReportCatalogEntry>>
{
    private readonly IReportCatalogReader _catalog;

    public ListClientReportsEndpoint(IReportCatalogReader catalog) => _catalog = catalog;

    public override void Configure()
    {
        Get("{ClientId}/reports");
        Group<ClientsGroupEndpoints>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(ListClientReportsRequest req, CancellationToken ct)
    {
        var list = await _catalog.ListByClientAsync(req.ClientId, ct);
        await SendAsync(list, cancellation: ct);
    }
}
