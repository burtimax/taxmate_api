using System.Text;
using System.Text.Json;
using FastEndpoints;
using FastEndpoints.Swagger;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using TaxMate.Core.Abstractions;
using TaxMate.Modules.Platform;
using TaxMate.Modules.Platform.Infrastructure.Auth;
using TaxMate.Modules.UltimaBcs;
using TaxMate.TaxKit;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddFastEndpoints(o =>
    {
        o.Assemblies =
        [
            typeof(PlatformModule).Assembly,
            typeof(UltimaBcsModuleExtensions).Assembly
        ];
    })
    .SwaggerDocument(o =>
    {
        o.DocumentSettings = s =>
        {
            s.Title = "TaxMate Report Parser API";
            s.Version = "v1";
        };
    });

builder.Services.AddTaxKit();
builder.Services.AddPlatformModule(builder.Configuration, builder.Environment);
builder.Services.AddUltimaBcsModule(builder.Configuration);
// Новые отчёты: builder.Services.AddXxxModule(builder.Configuration);
// НЕ регистрировать TaxMate.Modules._Template в production Host.

var authOptions = builder.Configuration.GetSection(AuthOptions.SectionName).Get<AuthOptions>() ?? new AuthOptions();
if (string.IsNullOrWhiteSpace(authOptions.JwtKey) || Encoding.UTF8.GetByteCount(authOptions.JwtKey) < 32)
    throw new InvalidOperationException("Auth:JwtKey должен быть задан и содержать не меньше 32 байт.");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(authOptions.JwtKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddCors();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var sp = scope.ServiceProvider;
    var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");

    try
    {
        // Сначала Ultima (создаёт schema + копирует legacy app.tax_reports при необходимости),
        // затем Platform (baseline / report_catalog).
        await UltimaBcsModuleExtensions.MigrateUltimaBcsAsync(sp);
        await PlatformModule.MigrateAsync(sp);
    }
    catch (Exception ex)
    {
        logger.LogCritical(
            ex,
            "Не удалось применить миграции PostgreSQL. Запустите БД: docker compose up -d (см. docker-compose.yml).");
        throw;
    }

    try
    {
        var fx = sp.GetRequiredService<IFxRateService>();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await fx.SyncMissingAsync(new DateOnly(2022, 1, 1), today);
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "Не удалось синхронизировать курсы USD/EUR при старте. Расчёты догрузят курсы точечно при необходимости.");
    }
}

app.UseCors(policy =>
{
    if (app.Environment.IsDevelopment())
    {
        policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader();
    }
    else
    {
        var origins = app.Configuration["AllowedOrigins"]?
                          .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                      ?? ["http://localhost:5173"];
        policy
            .WithOrigins(origins)
            .AllowAnyMethod()
            .AllowAnyHeader()
            .SetPreflightMaxAge(TimeSpan.FromMinutes(10));
    }
});

app.UseAuthentication();
app.UseAuthorization();

app.UseFastEndpoints(c =>
{
    c.Serializer.Options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    c.Serializer.Options.PropertyNameCaseInsensitive = true;
    c.Endpoints.Configurator = ep =>
    {
        var route = ep.Routes.FirstOrDefault() ?? "";
        if (route.Contains("auth/login", StringComparison.OrdinalIgnoreCase) ||
            route.Contains("health", StringComparison.OrdinalIgnoreCase))
        {
            ep.AllowAnonymous();
            return;
        }

        ep.AuthSchemes(JwtBearerDefaults.AuthenticationScheme);
    };
}).UseSwaggerGen();

app.Run();
