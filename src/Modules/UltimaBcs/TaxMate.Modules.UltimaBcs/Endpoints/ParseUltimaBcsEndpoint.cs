using Microsoft.AspNetCore.Http;
using FastEndpoints;
using TaxMate.Modules.UltimaBcs.Application.Dtos;
using TaxMate.Modules.UltimaBcs.Application.Services;

namespace TaxMate.Modules.UltimaBcs.Endpoints;

public sealed class ParseUltimaBcsRequest
{
    public IFormFile File { get; set; } = null!;
    public bool OverwriteExisting { get; set; }
}

public sealed class ParseUltimaBcsEndpoint : Endpoint<ParseUltimaBcsRequest, ParseReportResponse>
{
    private readonly UltimaBcsReportService _service;

    public ParseUltimaBcsEndpoint(UltimaBcsReportService service) => _service = service;

    public override void Configure()
    {
        Post("parse");
        Group<UltimaBcsGroupEndpoints>();
        AllowAnonymous();
        AllowFileUploads();
    }

    public override async Task HandleAsync(ParseUltimaBcsRequest req, CancellationToken ct)
    {
        if (req.File is null || req.File.Length == 0)
        {
            AddError("Файл PDF не передан");
            await SendErrorsAsync(cancellation: ct);
            return;
        }

        await using var stream = req.File.OpenReadStream();
        var result = await _service.ParseAsync(stream, req.File.FileName, req.OverwriteExisting, ct);
        if (!result.IsSuccess || result.Value is null)
        {
            AddError(result.Error ?? "Ошибка обработки отчёта");
            await SendErrorsAsync(cancellation: ct);
            return;
        }

        if (result.Value.Conflict is not null)
        {
            await SendAsync(ReportDtoMapper.FromConflict(result.Value.Conflict), cancellation: ct);
            return;
        }

        if (result.Value.Session is null)
        {
            AddError("Не удалось создать сессию отчёта");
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
