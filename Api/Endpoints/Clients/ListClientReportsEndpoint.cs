using Application.Abstractions;
using FastEndpoints;

namespace Api.Endpoints.Clients;

public sealed class ListClientReportsRequest
{
    public Guid ClientId { get; set; }
}

public sealed class ListClientReportsEndpoint : Endpoint<ListClientReportsRequest, IReadOnlyList<TaxReportSummary>>
{
    private readonly ITaxReportStore _reports;

    public ListClientReportsEndpoint(ITaxReportStore reports) => _reports = reports;

    public override void Configure()
    {
        Get("{ClientId}/reports");
        Group<ClientsGroupEndpoints>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(ListClientReportsRequest req, CancellationToken ct)
    {
        var list = await _reports.ListByClientAsync(req.ClientId, ct);
        await SendAsync(list, cancellation: ct);
    }
}
