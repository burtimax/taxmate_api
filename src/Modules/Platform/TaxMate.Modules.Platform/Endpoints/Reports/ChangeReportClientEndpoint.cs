using FastEndpoints;
using TaxMate.Core.Abstractions;

namespace TaxMate.Modules.Platform.Endpoints.Reports;

public sealed class ChangeReportClientRouteRequest : ChangeReportClientRequest
{
    public Guid Id { get; set; }
}

/// <summary>
/// Смена клиента у отчёта с переносом внешнего идентификатора (если он уже был у другого клиента).
/// </summary>
public sealed class ChangeReportClientEndpoint : Endpoint<ChangeReportClientRouteRequest>
{
    private readonly IClientStore _clients;

    public ChangeReportClientEndpoint(IClientStore clients) => _clients = clients;

    public override void Configure()
    {
        Post("{Id}/change-client");
        Group<ReportsGroupEndpoints>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(ChangeReportClientRouteRequest req, CancellationToken ct)
    {
        try
        {
            await _clients.ChangeReportClientAsync(req.Id, req, ct);
            await SendOkAsync(ct);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("не найден", StringComparison.OrdinalIgnoreCase))
        {
            await SendNotFoundAsync(ct);
        }
        catch (InvalidOperationException ex)
        {
            AddError(ex.Message);
            await SendErrorsAsync(statusCode: 409, cancellation: ct);
        }
    }
}
