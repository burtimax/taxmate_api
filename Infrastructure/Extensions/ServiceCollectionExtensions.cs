using Application.Abstractions;
using Application.Services.User;
using Infrastructure.Auth;
using Infrastructure.Declaration;
using Infrastructure.Db;
using Infrastructure.Db.App;
using Infrastructure.Excel;
using Infrastructure.Parsing.UltimaBcs;
using Infrastructure.Persistence;
using Infrastructure.Rates;
using Infrastructure.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shared.Configs;

namespace Infrastructure.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddMemoryCache();
        services.AddHttpClient<CbrFxRateClient>(client =>
            {
                client.Timeout = TimeSpan.FromMinutes(2);
            })
            .ConfigurePrimaryHttpMessageHandler(CbrFxRateClient.CreateHandler);
        services.AddScoped<IFxRateStore, FxRateStore>();
        services.AddScoped<IFxRateService, FxRateService>();
        services.AddSingleton<IUltimaBcsReportParser, UltimaBcsReportParser>();
        services.AddSingleton<IReportSessionStore, MemoryReportSessionStore>();
        services.AddSingleton<IExplanationExcelExporter, ExplanationExcelExporter>();
        services.AddSingleton<IDeclarationDeExporter, DeclarationDeExporter>();

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUserAccessor, CurrentUserAccessor>();
        services.AddScoped<SetByUserIdInterceptor>();
        services.AddScoped<IClientStore, ClientStore>();
        services.AddScoped<ITaxReportStore, TaxReportStore>();
        services.AddScoped<IOpenPositionStore, OpenPositionStore>();

        return services;
    }

    public static IServiceCollection AddDatabase(
        this IServiceCollection services,
        DatabaseAppConfiguration config,
        IHostEnvironment environment)
    {
        services.AddDbContext<AppDbContext>((serviceProvider, options) =>
        {
            options.UseNpgsql(config.AppDbConnection);
            options.AddInterceptors(serviceProvider.GetRequiredService<SetByUserIdInterceptor>());
            if (environment.IsDevelopment())
            {
                options.EnableSensitiveDataLogging();
                options.EnableDetailedErrors();
            }
        });

        services.AddAppIdentity();
        return services;
    }
}
