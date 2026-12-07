using FastEndpoints;

namespace Api.Endpoints;

public sealed class HealthGroupEndpoints : Group
{
    public HealthGroupEndpoints()
    {
        Configure("api", c =>
        {
            c.Description(d => d.WithTags("health"));
        });
    }
}
