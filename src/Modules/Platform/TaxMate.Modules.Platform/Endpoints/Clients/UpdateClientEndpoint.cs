using FastEndpoints;
using TaxMate.Core.Abstractions;

namespace TaxMate.Modules.Platform.Endpoints.Clients;

public sealed class UpdateClientRequest : ClientUpdateRequest
{
    public Guid Id { get; set; }
}

public sealed class UpdateClientEndpoint : Endpoint<UpdateClientRequest, ClientRecord>
{
    private readonly IClientStore _clients;

    public UpdateClientEndpoint(IClientStore clients) => _clients = clients;

    public override void Configure()
    {
        Put("{Id}");
        Group<ClientsGroupEndpoints>();
        AllowAnonymous();
    }

    public override async Task HandleAsync(UpdateClientRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.FullName))
        {
            AddError("ФИО обязательно");
            await SendErrorsAsync(cancellation: ct);
            return;
        }

        try
        {
            var saved = await _clients.UpdateAsync(req.Id, req, ct);
            await SendAsync(saved, cancellation: ct);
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
