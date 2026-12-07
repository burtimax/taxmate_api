using FastEndpoints;
using Microsoft.AspNetCore.Http;

namespace TaxMate.Modules._Template.Endpoints;

/// <summary>
/// Группа маршрутов модуля. Префикс задан полностью (без вложения в группы Platform).
/// TODO: замените на api/reports/{slug}.
/// </summary>
public sealed class SampleReportGroupEndpoints : Group
{
    public const string Prefix = "api/reports/sample-report";

    public SampleReportGroupEndpoints()
    {
        Configure(Prefix, c =>
        {
            c.Description(d => d.WithTags("sample-report"));
        });
    }
}
