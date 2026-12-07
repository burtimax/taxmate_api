using Application.Abstractions;
using FastEndpoints;

namespace Api.Endpoints.Clients;

public sealed class ListClientsRequest
{
    public string? Query { get; set; }
}

public sealed class ListClientsEndpoint : Endpoint<ListClientsRequest, IReadOnlyList<ClientRecord>>
{
    private readonly IClientStore _clients;

    public ListClientsEndpoint(IClientStore clients) => _clients = clients;

    public override void Configure()
    {
        Get("");
        Group<ClientsGroupEndpoints>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(ListClientsRequest req, CancellationToken ct)
    {
        var list = await _clients.ListAsync(req.Query, ct);
        await SendAsync(list, cancellation: ct);
    }
}
