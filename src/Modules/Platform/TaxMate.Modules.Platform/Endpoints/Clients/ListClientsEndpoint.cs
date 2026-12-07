using FastEndpoints;
using TaxMate.Core.Abstractions;

namespace TaxMate.Modules.Platform.Endpoints.Clients;

public sealed class ListClientsEndpoint : EndpointWithoutRequest<IReadOnlyList<ClientRecord>>
{
    private readonly IClientStore _clients;

    public ListClientsEndpoint(IClientStore clients) => _clients = clients;

    public override void Configure()
    {
        Get("");
        Group<ClientsGroupEndpoints>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var list = await _clients.ListAsync(ct);
        await SendAsync(list, cancellation: ct);
    }
}
