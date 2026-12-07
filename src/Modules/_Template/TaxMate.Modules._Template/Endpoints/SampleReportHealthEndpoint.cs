using FastEndpoints;
using TaxMate.Modules._Template.Domain;

namespace TaxMate.Modules._Template.Endpoints;

public sealed class SampleReportHealthResponse
{
    public string ReportTypeId { get; set; } = "";
}

/// <summary>
/// GET api/reports/sample-report/health — проверка, что модуль подключён.
/// TODO: добавьте рабочие endpoint'ы (parse, load, export ...) по образцу UltimaBcs.
/// </summary>
public sealed class SampleReportHealthEndpoint : EndpointWithoutRequest<SampleReportHealthResponse>
{
    public override void Configure()
    {
        Get("health");
        Group<SampleReportGroupEndpoints>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        await SendAsync(new SampleReportHealthResponse { ReportTypeId = ReportTypeIds.SampleReport }, cancellation: ct);
    }
}
