using Application.Abstractions;
using FastEndpoints;

namespace Api.Endpoints.Clients;

public sealed class UpsertClientEndpoint : Endpoint<ClientUpsertRequest, ClientRecord>
{
    private readonly IClientStore _clients;

    public UpsertClientEndpoint(IClientStore clients) => _clients = clients;

    public override void Configure()
    {
        Post("");
        Group<ClientsGroupEndpoints>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(ClientUpsertRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.FullName))
        {
            AddError("ФИО обязательно");
            await SendErrorsAsync(cancellation: ct);
            return;
        }

        var saved = await _clients.UpsertAsync(req, ct);
        await SendAsync(saved, cancellation: ct);
    }
}
