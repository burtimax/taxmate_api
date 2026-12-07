using FastEndpoints;
using Microsoft.AspNetCore.Http;

namespace TaxMate.Modules.Platform.Endpoints;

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
