using FastEndpoints;
using Microsoft.AspNetCore.Http;

namespace TaxMate.Modules.UltimaBcs.Endpoints;

/// <summary>
/// Группа маршрутов модуля Ultima / BCS. Префикс задан полностью (без вложения в группу Platform),
/// чтобы модуль не зависел от типов Platform.
/// </summary>
public sealed class UltimaBcsGroupEndpoints : Group
{
    public const string Prefix = "api/reports/ultima-bcs";

    public UltimaBcsGroupEndpoints()
    {
        Configure(Prefix, c =>
        {
            c.Description(d => d.WithTags("ultima-bcs"));
        });
    }
}
