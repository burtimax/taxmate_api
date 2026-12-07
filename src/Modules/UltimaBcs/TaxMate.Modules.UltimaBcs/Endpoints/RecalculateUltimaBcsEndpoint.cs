using FastEndpoints;
using TaxMate.Modules.UltimaBcs.Application.Dtos;
using TaxMate.Modules.UltimaBcs.Application.Services;

namespace TaxMate.Modules.UltimaBcs.Endpoints;

public sealed class RecalculateUltimaBcsEndpoint : Endpoint<RecalculateRequest, ParseReportResponse>
{
    private readonly UltimaBcsReportService _service;

    public RecalculateUltimaBcsEndpoint(UltimaBcsReportService service) => _service = service;

    public override void Configure()
    {
        Post("recalculate");
        Group<UltimaBcsGroupEndpoints>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(RecalculateRequest req, CancellationToken ct)
    {
        var overrides = ReportDtoMapper.ToOverrides(req.ManualExpenses);
        var result = await _service.RecalculateAsync(req.SessionId, overrides, ct);
        if (!result.IsSuccess || result.Value is null)
        {
            AddError(result.Error ?? "Ошибка пересчёта");
            await SendErrorsAsync(cancellation: ct);
            return;
        }

        await SendAsync(ReportDtoMapper.FromSession(result.Value), cancellation: ct);
    }
}
