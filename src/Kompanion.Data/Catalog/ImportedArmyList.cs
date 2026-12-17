namespace Kompanion.Data.Catalog;

/// <summary>Which army list, and which edition of it, the units in the database came from.</summary>
public class ImportedArmyList
{
    public required string Id { get; init; }

    public required string Faction { get; set; }

    public required string Edition { get; set; }

    public required string SourceUrl { get; set; }

    public required string SourceSha256 { get; set; }

    public DateTimeOffset ImportedAt { get; set; }
}
