using Kompanion.Api;
using Kompanion.Data;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Railway tells the app which port to listen on.
if (builder.Configuration["PORT"] is { Length: > 0 } port)
{
    builder.WebHost.UseUrls($"http://*:{port}");
}

builder.Services.AddOpenApi();

var healthChecks = builder.Services.AddHealthChecks();
if (builder.Services.AddKompanionData(builder.Configuration))
{
    healthChecks.AddDbContextCheck<KompanionDbContext>("database");
}

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseWebAssemblyDebugging();
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapHealthChecks("/health");

var api = app.MapGroup("/api");
api.MapStatus();
// Without this, an unknown API path would fall through to the client's index.html.
api.Map("/{**path}", () => Results.NotFound()).ExcludeFromDescription();

app.MapStaticAssets();
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;
