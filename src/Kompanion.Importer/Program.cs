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
//        dotnet run --project src/Kompanion.Importer -- rulebook [--load] [--matches]
//        dotnet run --project src/Kompanion.Importer -- pictures <army list id> [--load --credit "wording"]
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
};

var root = FindRepositoryRoot();
var sources = JsonSerializer.Deserialize<Sources>(File.ReadAllText(Path.Combine(root, "content", "sources.json")), json)!;
if (args.Length > 0 && args[0] == "rulebook")
{
    return await ImportWeaponsAsync();
}

if (args.Length > 0 && args[0] == "pictures")
{
    return await ImportPicturesAsync();
}

var source = args.Length > 0 ? sources.ArmyLists.FirstOrDefault(s => s.Id == args[0]) : null;
if (source is null)
{
    Console.Error.WriteLine($"Name one army list to import, or rulebook, or pictures and an army list: {string.Join(", ", sources.ArmyLists.Select(s => s.Id))}");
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

// The rulebook is not downloaded: put a copy in data/raw.
async Task<int> ImportWeaponsAsync()
{
    if (sources.Rulebook is not { } book)
    {
        Console.Error.WriteLine("content/sources.json does not describe the rulebook.");
        return 2;
    }

    var path = Path.Combine(root, "data", "raw", book.File);
    if (!File.Exists(path))
    {
        Console.Error.WriteLine($"Put the rulebook at {Path.GetRelativePath(root, path)} first.");
        return 2;
    }

    var chartPages = ChartReader.Read(File.ReadAllBytes(path));
    var printing = book.Edition.Split(' ');
    if (!chartPages.Any(p => p.Words.Zip(p.Words.Skip(1)).Any(w => w.First.Text == printing[0] && w.Second.Text == printing[1])))
    {
        Console.Error.WriteLine($"The PDF does not say '{book.Edition}'. Check content/sources.json.");
        return 1;
    }

    // The charts are printed again in the reference pages at the back.
    var charts = WeaponChartParser.Parse(
        chartPages.Where(p => p.Number - book.PageOffset >= book.WeaponPages[0] && p.Number - book.PageOffset <= book.WeaponPages[1]).ToList(), book.PageOffset);
    var written = Path.Combine(root, "data", "extracted", "weapons.json");
    Directory.CreateDirectory(Path.GetDirectoryName(written)!);
    File.WriteAllText(written, JsonSerializer.Serialize(charts.Weapons, json) + "\n");
    Console.WriteLine($"{charts.Weapons.Count} weapons written to {Path.GetRelativePath(root, written)}");
    foreach (var warning in charts.Warnings)
    {
        Console.WriteLine($"warning: {warning}");
    }

    // Not a warning: many lines name things the charts do not have, such as a walker's arms. Read the list for weapons that should have matched.
    foreach (var file in Directory.GetFiles(Path.GetDirectoryName(written)!, "*.json").Where(f => f != written).Order())
    {
        var army = JsonSerializer.Deserialize<ArmyList>(File.ReadAllText(file), json)!;
        var lines = army.Units
            .SelectMany(u => u.StandardWeapons.Where(line => !u.WeaponProfiles.Any(p => line.Contains(p.Weapon, StringComparison.OrdinalIgnoreCase))))
            .Distinct().Order()
            .Select(line => (Line: line, Found: WeaponMatcher.Find(line, charts.Weapons).Select(w => w.Type).Distinct().ToList()))
            .ToList();

        // Options are only listed on request: most are not weapons, so a missing match means nothing.
        if (args.Contains("--matches"))
        {
            foreach (var option in army.Units.SelectMany(u => u.Options.Concat(u.Upgrades)).Select(o => o.Text).Distinct().Order())
            {
                if (WeaponMatcher.Gained(option) is { } gained && WeaponMatcher.Find(gained, charts.Weapons) is { Count: > 0 } bought)
                {
                    Console.WriteLine($"  option: {option} => {string.Join(" + ", bought.Select(w => w.Type).Distinct())}");
                }
            }
        }
        Console.WriteLine($"{Path.GetFileNameWithoutExtension(file)}: {lines.Count(l => l.Found.Count == 0)} of {lines.Count} weapon lines match no chart weapon.");
        foreach (var (line, found) in lines.Where(l => l.Found.Count == 0 || args.Contains("--matches")))
        {
            Console.WriteLine(found.Count == 0 ? $"  no match: {line}" : $"  {line} => {string.Join(" + ", found)}");
        }
    }

    if (charts.Warnings.Count > 0 || !args.Contains("--load"))
    {
        return charts.Warnings.Count > 0 ? 1 : 0;
    }

    return await InDatabaseAsync(async db =>
    {
        var changes = await CatalogLoader.LoadWeaponsAsync(db, charts.Weapons);
        Console.WriteLine($"Loaded into the database: {changes.Added} added, {changes.Updated} updated, {changes.Removed.Count} removed.");
    });
}

// The pictures are not downloaded: put them in data/pictures/<army list id>, each named after its unit's id.
async Task<int> ImportPicturesAsync()
{
    if (args.Length < 2 || sources.ArmyLists.All(s => s.Id != args[1]))
    {
        Console.Error.WriteLine($"Name the army list the pictures are for: {string.Join(", ", sources.ArmyLists.Select(s => s.Id))}");
        return 2;
    }

    var id = args[1];
    var folder = Path.Combine(root, "data", "pictures", id);
    var extracted = Path.Combine(root, "data", "extracted", id + ".json");
    if (!File.Exists(extracted))
    {
        Console.Error.WriteLine($"Import the {id} army list first.");
        return 2;
    }

    if (!Directory.Exists(folder))
    {
        Console.Error.WriteLine($"Put the pictures in {Path.GetRelativePath(root, folder)} first.");
        return 2;
    }

    // The credit is asked for on every load because the pictures need their owner's permission, which comes with wording to show.
    var creditAt = Array.IndexOf(args, "--credit") + 1;
    var credit = creditAt > 0 && creditAt < args.Length && !args[creditAt].StartsWith("--") ? args[creditAt].Trim() : "";
    var units = JsonSerializer.Deserialize<ArmyList>(File.ReadAllText(extracted), json)!.Units;
    var read = PictureReader.Read(folder, id, units.Select(u => u.Id).ToHashSet(), credit);
    Console.WriteLine($"{read.Pictures.Count} of {units.Count} units have a picture.");
    foreach (var unit in units.ExceptBy(read.Pictures.Select(p => p.UnitId), u => u.Id))
    {
        Console.WriteLine($"  no picture: {unit.Id}");
    }

    foreach (var problem in read.Problems)
    {
        Console.WriteLine($"warning: {problem}");
    }

    if (read.Problems.Count > 0 || !args.Contains("--load"))
    {
        return read.Problems.Count > 0 ? 1 : 0;
    }

    if (credit.Length == 0 && read.Pictures.Count > 0)
    {
        Console.Error.WriteLine("Add --credit with the wording the pictures' owner asked for. Only load pictures you have permission to publish.");
        return 2;
    }

    return await InDatabaseAsync(async db =>
    {
        var changes = await CatalogLoader.LoadPicturesAsync(db, id, read.Pictures);
        Console.WriteLine($"Loaded into the database: {changes.Added} added, {changes.Updated} updated, {changes.Removed.Count} removed.");
    });
}

static Task<int> LoadAsync(ArmyList list) => InDatabaseAsync(async db =>
{
    var changes = await CatalogLoader.LoadAsync(db, list, DateTimeOffset.UtcNow);
    Console.WriteLine($"Loaded into the database: {changes.Added} added, {changes.Updated} updated, {changes.Removed.Count} removed.");
    foreach (var id in changes.Removed)
    {
        Console.WriteLine($"removed: {id}");
    }
});

static async Task<int> InDatabaseAsync(Func<KompanionDbContext, Task> load)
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

    await load(db);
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

internal record Sources(IReadOnlyList<ArmyListSource> ArmyLists, RulebookSource? Rulebook = null);

/// <param name="File">Its name in data/raw.</param>
/// <param name="PageOffset">How far the PDF's page numbers run ahead of the printed ones.</param>
/// <param name="WeaponPages">The first and last printed page of the Weapons Charts.</param>
internal record RulebookSource(string Edition, string File, int PageOffset, IReadOnlyList<int> WeaponPages);

internal record ArmyListSource(string Id, string Faction, string Edition, string Url);
