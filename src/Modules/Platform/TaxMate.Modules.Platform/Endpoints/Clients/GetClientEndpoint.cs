using FastEndpoints;
using TaxMate.Core.Abstractions;

namespace TaxMate.Modules.Platform.Endpoints.Clients;

public sealed class GetClientRequest
{
    public Guid Id { get; set; }
}

public sealed class GetClientEndpoint : Endpoint<GetClientRequest, ClientDetailRecord>
{
    private readonly IClientStore _clients;

    public GetClientEndpoint(IClientStore clients) => _clients = clients;

    public override void Configure()
    {
        Get("{Id}");
        Group<ClientsGroupEndpoints>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(GetClientRequest req, CancellationToken ct)
    {
        var client = await _clients.GetAsync(req.Id, ct);
        if (client is null)
        {
            await SendNotFoundAsync(ct);
            return;
        }

        await SendAsync(client, cancellation: ct);
    }
}
