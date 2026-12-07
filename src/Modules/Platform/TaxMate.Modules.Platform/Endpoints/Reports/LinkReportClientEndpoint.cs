using FastEndpoints;
using TaxMate.Core.Abstractions;

namespace TaxMate.Modules.Platform.Endpoints.Reports;

public sealed class LinkReportClientRouteRequest : LinkReportClientRequest
{
    public Guid Id { get; set; }
}

public sealed class LinkReportClientEndpoint : Endpoint<LinkReportClientRouteRequest>
{
    private readonly IClientStore _clients;

    public LinkReportClientEndpoint(IClientStore clients) => _clients = clients;

    public override void Configure()
    {
        Post("{Id}/link-client");
        Group<ReportsGroupEndpoints>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(LinkReportClientRouteRequest req, CancellationToken ct)
    {
        try
        {
            await _clients.LinkReportAsync(req.Id, req, ct);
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
