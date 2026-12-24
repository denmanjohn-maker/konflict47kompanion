namespace Kompanion.Data.Catalog;

/// <summary>A unit's picture, in the two sizes the app shows. Both are WebP.</summary>
public class StoredPicture
{
    public const string ContentType = "image/webp";

    public required string ArmyListId { get; init; }

    public required string UnitId { get; init; }

    public required byte[] Full { get; set; }

    public required byte[] Thumbnail { get; set; }

    public required int Width { get; set; }

    public required int Height { get; set; }

    /// <summary>Taken from the contents.</summary>
    public required string Version { get; set; }

    public required string Credit { get; set; }
}
