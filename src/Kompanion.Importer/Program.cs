using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kompanion.Core.Catalog;
using Kompanion.Data;
using Kompanion.Data.Catalog;
using Kompanion.Importer;
using Microsoft.EntityFrameworkCore;

// Usage: dotnet run --project src/Kompanion.Importer -- <army list id> [--refresh] [--load]
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
};

var root = FindRepositoryRoot();
var sources = JsonSerializer.Deserialize<Sources>(File.ReadAllText(Path.Combine(root, "content", "sources.json")), json)!;
var source = args.Length > 0 ? sources.ArmyLists.FirstOrDefault(s => s.Id == args[0]) : null;
if (source is null)
{
    Console.Error.WriteLine($"Name one army list to import: {string.Join(", ", sources.ArmyLists.Select(s => s.Id))}");
    return 2;
}

var pdfPath = Path.Combine(root, "data", "raw", Path.GetFileName(new Uri(source.Url).LocalPath));
if (!File.Exists(pdfPath) || args.Contains("--refresh"))
{
    Console.WriteLine($"Downloading {source.Url}");
    using var http = new HttpClient();
    var download = await http.GetByteArrayAsync(source.Url);
    Directory.CreateDirectory(Path.GetDirectoryName(pdfPath)!);
    File.WriteAllBytes(pdfPath, download);
}

var pdf = File.ReadAllBytes(pdfPath);
var pages = PdfReader.Read(pdf);

// The footer carries the edition. A mismatch means the manifest points at a different document than it says.
var edition = source.Edition.Split(' ');
if (!pages.Any(p => p.Words.Zip(p.Words.Skip(1)).Any(w => w.First.Text == edition[0] && w.Second.Text == edition[1])))
{
    Console.Error.WriteLine($"The PDF does not say '{source.Edition}'. Check content/sources.json.");
    return 1;
}

var result = ArmyListParser.Parse(pages);
var list = new ArmyList(
    source.Id, source.Faction,
    new SourceDocument(source.Url, source.Edition, Convert.ToHexStringLower(SHA256.HashData(pdf))),
    result.Units);

var output = Path.Combine(root, "data", "extracted", source.Id + ".json");
Directory.CreateDirectory(Path.GetDirectoryName(output)!);
File.WriteAllText(output, JsonSerializer.Serialize(list, json) + "\n");

Console.WriteLine($"{result.Units.Count} units written to {Path.GetRelativePath(root, output)}");
foreach (var warning in result.Warnings)
{
    Console.WriteLine($"warning: {warning}");
}

if (result.Warnings.Count > 0)
{
    return 1;
}

return args.Contains("--load") ? await LoadAsync(list) : 0;

static async Task<int> LoadAsync(ArmyList list)
{
    if (Environment.GetEnvironmentVariable("DATABASE_URL") is not { Length: > 0 } url)
    {
        Console.Error.WriteLine("Set DATABASE_URL to the database to load into.");
        return 2;
    }

    await using var db = new KompanionDbContext(new DbContextOptionsBuilder<KompanionDbContext>()
        .UseNpgsql(DatabaseUrl.ToNpgsqlConnectionString(url)).Options);

    // The app owns the schema and updates it when it starts.
    if ((await db.Database.GetPendingMigrationsAsync()).Any())
    {
        Console.Error.WriteLine("The database is behind this version. Start this version of the app against it first.");
        return 1;
    }

    var changes = await CatalogLoader.LoadAsync(db, list, DateTimeOffset.UtcNow);
    Console.WriteLine($"Loaded into the database: {changes.Added} added, {changes.Updated} updated, {changes.Removed.Count} removed.");
    foreach (var id in changes.Removed)
    {
        Console.WriteLine($"removed: {id}");
    }

    return 0;
}

static string FindRepositoryRoot()
{
    for (var directory = new DirectoryInfo(Directory.GetCurrentDirectory()); directory is not null; directory = directory.Parent)
    {
        if (File.Exists(Path.Combine(directory.FullName, "Kompanion.slnx")))
        {
            return directory.FullName;
        }
    }

    throw new InvalidOperationException("Run this from inside the repository.");
}

internal record Sources(IReadOnlyList<ArmyListSource> ArmyLists);

internal record ArmyListSource(string Id, string Faction, string Edition, string Url);
