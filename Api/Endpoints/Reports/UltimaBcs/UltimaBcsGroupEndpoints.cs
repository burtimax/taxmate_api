using FastEndpoints;

namespace Api.Endpoints.Reports.UltimaBcs;

public sealed class UltimaBcsGroupEndpoints : Group
{
    public UltimaBcsGroupEndpoints()
    {
        Configure("ultima-bcs", c =>
        {
            c.Group<ReportsGroupEndpoints>();
            c.Description(d => d.WithTags("ultima-bcs"));
        });
    }
}
