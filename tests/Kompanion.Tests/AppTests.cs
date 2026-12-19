using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Kompanion.Core.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Kompanion.Tests;

public class AppTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private HttpClient CreateClient(string databaseUrl = "") =>
        factory.WithWebHostBuilder(host => host
            .UseSetting("MigrateOnStartup", "false")
            .UseSetting("DATABASE_URL", databaseUrl)
            .UseSetting("ConnectionStrings:Default", "")).CreateClient();

    // Nothing listens on port 1, so the connection is refused at once.
    private const string UnreachableDatabase = "postgresql://u:p@127.0.0.1:1/game";

    [Fact]
    public async Task Health_is_ok_without_a_database()
    {
        var response = await CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Health_fails_when_the_configured_database_is_unreachable() =>
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await CreateClient(UnreachableDatabase).GetAsync("/health")).StatusCode);

    [Theory]
    [InlineData("", DatabaseStatus.NotConfigured)]
    [InlineData(UnreachableDatabase, DatabaseStatus.Unreachable)]
    public async Task Status_reports_the_database(string databaseUrl, DatabaseStatus expected)
    {
        var status = await CreateClient(databaseUrl).GetFromJsonAsync<StatusResponse>("/api/status");

        Assert.Equal(expected, status!.Database);
    }

    [Fact]
    public async Task Unknown_api_path_is_not_found() =>
        Assert.Equal(HttpStatusCode.NotFound, (await CreateClient().GetAsync("/api/nope")).StatusCode);

    [Theory]
    [InlineData("/")]
    [InlineData("/lists")]
    public async Task Client_routes_serve_the_app(string path) =>
        Assert.Contains("<div id=\"app\">", await CreateClient().GetStringAsync(path));

    [Fact]
    public async Task Every_script_and_stylesheet_on_the_page_exists()
    {
        var client = CreateClient();
        var html = await client.GetStringAsync("/");
        var assets = Regex.Matches(html, "<(?:script|link)[^>]*(?:src|href)=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();

        Assert.Contains(assets, asset => asset.StartsWith("_framework/blazor.webassembly"));
        foreach (var asset in assets)
        {
            Assert.True((await client.GetAsync("/" + asset)).IsSuccessStatusCode, $"{asset} is missing");
        }
    }

    [Fact]
    public async Task The_page_is_rechecked_on_every_visit_and_names_files_by_their_fingerprint()
    {
        var response = await CreateClient().GetAsync("/lists");
        var html = await response.Content.ReadAsStringAsync();

        // Otherwise a browser, or Cloudflare, goes on showing the last release after a new one is out.
        Assert.True(response.Headers.CacheControl?.NoCache);
        Assert.Matches("href=\"css/app\\.[a-z0-9]+\\.css\"", html);
        Assert.Matches("src=\"_framework/blazor\\.webassembly\\.[a-z0-9]+\\.js\"", html);

        // Blazor's start-up script asks for the runtime by its plain name, and the import map sends it to the current file.
        Assert.Matches("\"\\./_framework/dotnet\\.js\":\"\\./_framework/dotnet\\.[a-z0-9]+\\.js\"", html);
        Assert.True(html.IndexOf("type=\"importmap\"", StringComparison.Ordinal) < html.IndexOf("<script src=", StringComparison.Ordinal));
    }
}
