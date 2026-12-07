using FastEndpoints;

namespace Api.Endpoints.Clients;

public sealed class ClientsGroupEndpoints : Group
{
    public ClientsGroupEndpoints()
    {
        Configure("api/clients", c =>
        {
            c.Description(d => d.WithTags("clients"));
        });
    }
}
