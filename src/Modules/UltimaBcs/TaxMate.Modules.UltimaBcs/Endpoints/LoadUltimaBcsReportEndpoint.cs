using FastEndpoints;
using TaxMate.Modules.UltimaBcs.Application.Dtos;
using TaxMate.Modules.UltimaBcs.Application.Services;

namespace TaxMate.Modules.UltimaBcs.Endpoints;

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
        var result = await _service.LoadReportWithClientAsync(req.ReportId, ct);
        if (!result.IsSuccess || result.Value is null)
        {
            AddError(result.Error ?? "Отчёт не найден");
            await SendErrorsAsync(cancellation: ct);
            return;
        }

        await SendAsync(
            ReportDtoMapper.FromSession(
                result.Value.Session,
                result.Value.Client,
                result.Value.UnmatchedIdentifier),
            cancellation: ct);
    }
}
