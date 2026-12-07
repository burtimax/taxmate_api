using Microsoft.Extensions.DependencyInjection;
using TaxMate.TaxKit.Export;

namespace TaxMate.TaxKit;

public static class TaxKitServiceCollectionExtensions
{
    public static IServiceCollection AddTaxKit(this IServiceCollection services)
    {
        services.AddSingleton<IExplanationExcelExporter, ExplanationExcelExporter>();
        services.AddSingleton<IDeclarationDeExporter, DeclarationDeExporter>();
        return services;
    }
}
