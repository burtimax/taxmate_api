using Application.Abstractions;
using FastEndpoints;

namespace Api.Endpoints.Reports;

public sealed class ListReportsEndpoint : EndpointWithoutRequest<IReadOnlyList<TaxReportSummary>>
{
    private readonly ITaxReportStore _reports;

    public ListReportsEndpoint(ITaxReportStore reports) => _reports = reports;

    public override void Configure()
    {
        Get("");
        Group<ReportsGroupEndpoints>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var list = await _reports.ListAsync(ct);
        await SendAsync(list, cancellation: ct);
    }
}
