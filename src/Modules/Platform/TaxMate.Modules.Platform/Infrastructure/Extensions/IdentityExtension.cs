using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using TaxMate.Modules.Platform.Infrastructure.Persistence;
using TaxMate.Modules.Platform.Infrastructure.Persistence.Entities;

namespace TaxMate.Modules.Platform.Infrastructure.Extensions;

public static class IdentityExtension
{
    public static IServiceCollection AddPlatformIdentity(this IServiceCollection services)
    {
        // Нужен для AddDefaultTokenProviders (DataProtectorTokenProvider).
        services.AddDataProtection();

        services
            .AddIdentityCore<UserEntity>(options =>
            {
                options.User.RequireUniqueEmail = false;
                options.Password.RequiredLength = 6;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<PlatformDbContext>()
            .AddDefaultTokenProviders();

        return services;
    }
}
