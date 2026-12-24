using System.Security.Cryptography;
using Kompanion.Data.Catalog;
using SkiaSharp;

namespace Kompanion.Importer;

public record PictureFolder(IReadOnlyList<StoredPicture> Pictures, IReadOnlyList<string> Problems);

/// <summary>Reads a folder of unit pictures, each named after its unit's id, and makes the two sizes the app shows.</summary>
public static class PictureReader
{
    /// <summary>Longest side in pixels: enough for the widest the app shows each at on a sharp screen.</summary>
    public const int FullSize = 1200;
    public const int ThumbnailSize = 160;

    private static readonly string[] Extensions = [".jpg", ".jpeg", ".png", ".webp"];

    public static PictureFolder Read(string folder, string armyListId, IReadOnlySet<string> unitIds, string credit)
    {
        var pictures = new List<StoredPicture>();
        var problems = new List<string>();
        // Files such as .DS_Store are not meant as pictures.
        var files = Directory.GetFiles(folder).Where(f => !Path.GetFileName(f).StartsWith('.')).Order(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var name = Path.GetFileName(file);
            var unitId = Path.GetFileNameWithoutExtension(file);
            if (!Extensions.Contains(Path.GetExtension(file).ToLowerInvariant()))
            {
                problems.Add($"{name} is not a .jpg, .png or .webp file.");
            }
            else if (!unitIds.Contains(unitId))
            {
                problems.Add($"{name} is not named after a unit in this army list.");
            }
            else if (pictures.Any(p => p.UnitId == unitId))
            {
                problems.Add($"{name} is a second picture for the same unit.");
            }
            else if (Load(file, out var problem) is { } original)
            {
                using (original)
                {
                    var (full, width, height) = Encode(original, FullSize);
                    pictures.Add(new StoredPicture
                    {
                        ArmyListId = armyListId,
                        UnitId = unitId,
                        Full = full,
                        Thumbnail = Encode(original, ThumbnailSize).Bytes,
                        Width = width,
                        Height = height,
                        Version = Convert.ToHexStringLower(SHA256.HashData(full))[..12],
                        Credit = credit,
                    });
                }
            }
            else
            {
                problems.Add($"{name} {problem}");
            }
        }

        return new PictureFolder(pictures, problems);
    }

    private static SKBitmap? Load(string file, out string problem)
    {
        problem = "could not be read as a picture.";
        using var codec = SKCodec.Create(file);
        if (codec is null)
        {
            return null;
        }

        // Phones store a turned picture as a sideways one with a note, and the note is lost when it is saved again.
        if (codec.EncodedOrigin != SKEncodedOrigin.TopLeft)
        {
            problem = "is stored sideways or mirrored. Open it in a picture editor and save it the right way up.";
            return null;
        }

        return SKBitmap.Decode(codec);
    }

    /// <summary>Saves it again no larger than the size given, which also drops anything hidden in the file, such as where a photo was taken.</summary>
    private static (byte[] Bytes, int Width, int Height) Encode(SKBitmap original, int longestSide)
    {
        var scale = Math.Min(1f, (float)longestSide / Math.Max(original.Width, original.Height));
        var info = original.Info.WithSize(Math.Max(1, (int)Math.Round(original.Width * scale)), Math.Max(1, (int)Math.Round(original.Height * scale)));
        using var resized = original.Resize(info, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var data = resized.Encode(SKEncodedImageFormat.Webp, 82);
        return (data.ToArray(), info.Width, info.Height);
    }
}
