using Application.Dtos;
using Application.Services;
using FastEndpoints;

namespace Api.Endpoints.Reports.UltimaBcs;

public sealed class LoadUltimaBcsReportRequest
{
    public Guid ReportId { get; set; }
}

public sealed class LoadUltimaBcsReportEndpoint : Endpoint<LoadUltimaBcsReportRequest, ParseReportResponse>
{
    private readonly UltimaBcsReportService _service;

    public LoadUltimaBcsReportEndpoint(UltimaBcsReportService service) => _service = service;

    public override void Configure()
    {
        Get("{ReportId}");
        Group<UltimaBcsGroupEndpoints>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(LoadUltimaBcsReportRequest req, CancellationToken ct)
    {
        var result = await _service.LoadReportAsync(req.ReportId, ct);
        if (!result.IsSuccess || result.Value is null)
        {
            AddError(result.Error ?? "Отчёт не найден");
            await SendErrorsAsync(cancellation: ct);
            return;
        }

        await SendAsync(ReportDtoMapper.FromSession(result.Value), cancellation: ct);
    }
}
