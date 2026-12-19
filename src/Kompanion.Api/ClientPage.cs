using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.StaticAssets.Infrastructure;

namespace Kompanion.Api;

/// <summary>
/// Serves the client's page with every script and stylesheet named by an address that changes when the file does,
/// so a browser or Cloudflare can keep those files for as long as it likes and a new release still shows at once.
/// </summary>
public static partial class ClientPage
{
    /// <summary>Call after <c>MapStaticAssets</c>, which is what serves the fingerprinted addresses.</summary>
    public static void MapClientPage(this WebApplication app)
    {
        var fingerprinted = FingerprintedRoutes(app);
        var page = new Lazy<string>(() => Rewrite(ReadPage(app.Environment), fingerprinted));

        app.MapFallback(context =>
        {
            // The page names the current files, so it is the one thing that must be checked on every visit.
            context.Response.Headers.CacheControl = "no-cache";
            context.Response.ContentType = "text/html; charset=utf-8";
            return context.Response.WriteAsync(page.Value);
        });
    }

    /// <summary>Each script and stylesheet's plain address, with the fingerprinted address of the same file.</summary>
    private static Dictionary<string, string> FingerprintedRoutes(WebApplication app) =>
        StaticAssetsEndpointDataSourceHelper.ResolveStaticAssetDescriptors(app, null)
            .Where(asset => asset.Route.EndsWith(".js", StringComparison.Ordinal) || asset.Route.EndsWith(".css", StringComparison.Ordinal))
            .Select(asset => (Plain: asset.Properties.FirstOrDefault(p => p.Name == "label")?.Value, asset.Route))
            .Where(asset => asset.Plain is not null)
            .DistinctBy(asset => asset.Plain)
            .ToDictionary(asset => asset.Plain!, asset => asset.Route);

    private static string ReadPage(IWebHostEnvironment environment)
    {
        using var reader = new StreamReader(environment.WebRootFileProvider.GetFileInfo("index.html").CreateReadStream());
        return reader.ReadToEnd();
    }

    internal static string Rewrite(string page, IReadOnlyDictionary<string, string> fingerprinted)
    {
        // Blazor's start-up script loads the rest of the runtime by plain name. The import map points those at the current files.
        var imports = fingerprinted
            .Where(route => route.Key.StartsWith("_framework/", StringComparison.Ordinal) && route.Key.EndsWith(".js", StringComparison.Ordinal))
            .OrderBy(route => route.Key, StringComparer.Ordinal)
            .ToDictionary(route => "./" + route.Key, route => "./" + route.Value);
        var importMap = $"<script type=\"importmap\">{JsonSerializer.Serialize(new { imports })}</script>";

        page = Address().Replace(page, match =>
            fingerprinted.TryGetValue(match.Groups[2].Value, out var route) ? $"{match.Groups[1].Value}=\"{route}\"" : match.Value);

        // An import map only counts if it comes before the first script that loads a module.
        var firstScript = page.IndexOf("<script src=", StringComparison.Ordinal);
        return firstScript < 0 ? page : page.Insert(firstScript, importMap + "\n    ");
    }

    [GeneratedRegex("\\b(src|href)=\"([^\"]+)\"")]
    private static partial Regex Address();
}
