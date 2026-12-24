using FastEndpoints;
using TaxMate.Modules.UltimaBcs.Application.Services;

namespace TaxMate.Modules.UltimaBcs.Endpoints;

public sealed class DeleteUltimaBcsReportRequest
{
    public Guid ReportId { get; set; }
}

public sealed class DeleteUltimaBcsReportEndpoint : Endpoint<DeleteUltimaBcsReportRequest>
{
    private readonly UltimaBcsReportService _service;

    public DeleteUltimaBcsReportEndpoint(UltimaBcsReportService service) => _service = service;

    public override void Configure()
    {
        Delete("{ReportId}");
        Group<UltimaBcsGroupEndpoints>();
    }

    public override async Task HandleAsync(DeleteUltimaBcsReportRequest req, CancellationToken ct)
    {
        var result = await _service.DeleteAsync(req.ReportId, ct);
        if (!result.IsSuccess)
        {
            AddError(result.Error ?? "Отчёт не найден");
            await SendErrorsAsync(cancellation: ct);
            return;
        }

        await SendNoContentAsync(ct);
    }
}
