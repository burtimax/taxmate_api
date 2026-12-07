using FastEndpoints;
using Microsoft.AspNetCore.Http;

namespace TaxMate.Modules.Platform.Endpoints.Reports;

public sealed class ReportsGroupEndpoints : Group
{
    public ReportsGroupEndpoints()
    {
        Configure("api/reports", c =>
        {
            c.Description(d => d.WithTags("reports"));
        });
    }
}
