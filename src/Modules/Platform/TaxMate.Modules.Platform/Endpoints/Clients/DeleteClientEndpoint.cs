using FastEndpoints;
using TaxMate.Core.Abstractions;

namespace TaxMate.Modules.Platform.Endpoints.Clients;

public sealed class DeleteClientRequest
{
    public Guid Id { get; set; }
}

public sealed class DeleteClientEndpoint : Endpoint<DeleteClientRequest>
{
    private readonly IClientStore _clients;

    public DeleteClientEndpoint(IClientStore clients) => _clients = clients;

    public override void Configure()
    {
        Delete("{Id}");
        Group<ClientsGroupEndpoints>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(DeleteClientRequest req, CancellationToken ct)
    {
        await _clients.DeleteAsync(req.Id, ct);
        await SendNoContentAsync(ct);
    }
}
