using FastEndpoints;
using TaxMate.Core.Abstractions;

namespace TaxMate.Modules.Platform.Endpoints.Clients;

public sealed class CreateClientEndpoint : Endpoint<ClientCreateRequest, ClientRecord>
{
    private readonly IClientStore _clients;

    public CreateClientEndpoint(IClientStore clients) => _clients = clients;

    public override void Configure()
    {
        Post("");
        Group<ClientsGroupEndpoints>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(ClientCreateRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.FullName))
        {
            AddError("ФИО обязательно");
            await SendErrorsAsync(cancellation: ct);
            return;
        }

        try
        {
            var saved = await _clients.CreateAsync(req, ct);
            await SendAsync(saved, statusCode: 201, cancellation: ct);
        }
        catch (InvalidOperationException ex)
        {
            AddError(ex.Message);
            await SendErrorsAsync(statusCode: 409, cancellation: ct);
        }
    }
}
