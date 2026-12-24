using FastEndpoints;
using Microsoft.AspNetCore.Http;

namespace TaxMate.Modules.Platform.Endpoints.Auth;

public sealed class AuthGroupEndpoints : Group
{
    public AuthGroupEndpoints()
    {
        Configure("api/auth", c =>
        {
            c.Description(d => d.WithTags("auth"));
        });
    }
}
