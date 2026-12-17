using Kompanion.Api;
using Kompanion.Data;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Railway tells the app which port to listen on.
if (builder.Configuration["PORT"] is { Length: > 0 } port)
{
    builder.WebHost.UseUrls($"http://*:{port}");
}

builder.Services.AddOpenApi();

var healthChecks = builder.Services.AddHealthChecks();
var hasDatabase = builder.Services.AddKompanionData(builder.Configuration);
if (hasDatabase)
{
    healthChecks.AddDbContextCheck<KompanionDbContext>("database");
    builder.AddAccounts();
}

var app = builder.Build();

if (hasDatabase && app.Configuration.GetValue("MigrateOnStartup", true))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<KompanionDbContext>().Database.MigrateAsync();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapHealthChecks("/health");

var api = app.MapGroup("/api");
api.MapStatus();
if (hasDatabase)
{
    app.UseRateLimiter();
    app.UseAuthentication();
    app.UseAuthorization();
    api.MapAccounts();
    api.MapCatalog();
    api.MapGame();
    api.MapForces();
    api.MapLog();
}

// Without this, an unknown API path would fall through to the client's index.html.
api.Map("/{**path}", () => Results.NotFound()).ExcludeFromDescription();

app.MapStaticAssets();
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;
