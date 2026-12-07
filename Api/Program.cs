using System.Text.Json;
using Application.Abstractions;
using Application.Extensions;
using FastEndpoints;
using FastEndpoints.Swagger;
using Infrastructure.Db.App;
using Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Shared.Configs;

var builder = WebApplication.CreateBuilder(args);

var databaseConfig = new DatabaseAppConfiguration
{
    AppDbConnection = builder.Configuration["Database:AppDbConnection"]
        ?? "Host=127.0.0.1;Port=5432;Database=taxmate_db;Username=postgres;Password=postgres;Include Error Detail=true"
};

builder.Services.AddFastEndpoints()
    .SwaggerDocument(o =>
    {
        o.DocumentSettings = s =>
        {
            s.Title = "TaxMate Report Parser API";
            s.Version = "v1";
        };
    });

builder.Services.AddApplication();
builder.Services.AddInfrastructure();
builder.Services.AddDatabase(databaseConfig, builder.Environment);
builder.Services.AddCors();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var sp = scope.ServiceProvider;
    var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
    var db = sp.GetRequiredService<AppDbContext>();
    try
    {
        db.Database.Migrate();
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
        var origins = app.Configuration["AllowedOrigins"]?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                      ?? ["http://localhost:5173"];
        policy.WithOrigins(origins).AllowAnyMethod().AllowAnyHeader();
    }
});

app.UseFastEndpoints(c =>
{
    c.Serializer.Options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    c.Serializer.Options.PropertyNameCaseInsensitive = true;
}).UseSwaggerGen();

app.Run();
