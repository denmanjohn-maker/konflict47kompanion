using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kompanion.Importer;

// Usage: dotnet run --project src/Kompanion.Importer -- <army list id> [--refresh]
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

return result.Warnings.Count == 0 ? 0 : 1;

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
