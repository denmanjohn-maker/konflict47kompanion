namespace Kompanion.Core.Catalog;

/// <summary>That a unit has a picture, and what a page needs to show it. The picture itself is fetched separately.</summary>
/// <param name="Version">Changes when the picture does, so that a new one is not hidden by a browser's saved copy.</param>
/// <param name="Credit">The wording its owner asked for, shown with the full-size picture.</param>
/// <param name="Width">Of the full-size picture, in pixels.</param>
public record UnitPicture(string Version, string Credit, int Width, int Height);
