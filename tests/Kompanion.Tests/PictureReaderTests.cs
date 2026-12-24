using Kompanion.Importer;
using SkiaSharp;

namespace Kompanion.Tests;

public sealed class PictureReaderTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("kompanion-pictures").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private void Save(string name, int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Olive);
        using var data = bitmap.Encode(name.EndsWith(".png") ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg, 90);
        File.WriteAllBytes(Path.Combine(folder, name), data.ToArray());
    }

    private PictureFolder Read() => PictureReader.Read(folder, "beasts", new HashSet<string> { "badger", "stoat" }, "By Sam");

    private static (int, int) SizeOf(byte[] picture)
    {
        using var bitmap = SKBitmap.Decode(picture);
        return (bitmap.Width, bitmap.Height);
    }

    [Fact]
    public void Makes_two_sizes_and_never_enlarges()
    {
        Save("badger.jpg", 2400, 1600);
        Save("stoat.png", 100, 50);
        File.WriteAllText(Path.Combine(folder, ".DS_Store"), "");

        var read = Read();

        Assert.Empty(read.Problems);
        Assert.Equal(["badger", "stoat"], read.Pictures.Select(p => p.UnitId));
        var (badger, stoat) = (read.Pictures[0], read.Pictures[1]);
        Assert.Equal((1200, 800), (badger.Width, badger.Height));
        Assert.Equal((1200, 800), SizeOf(badger.Full));
        Assert.Equal((160, 107), SizeOf(badger.Thumbnail));
        Assert.Equal((100, 50), SizeOf(stoat.Full));
        Assert.Equal("By Sam", badger.Credit);
        Assert.NotEqual(badger.Version, stoat.Version);
    }

    [Fact]
    public void Reports_every_file_that_does_not_fit()
    {
        Save("badger.jpg", 10, 10);
        Save("badger.png", 10, 10);
        Save("weasel.jpg", 10, 10);
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "");
        File.WriteAllText(Path.Combine(folder, "stoat.jpg"), "not a picture");

        var read = Read();

        Assert.Equal(["badger"], read.Pictures.Select(p => p.UnitId));
        Assert.Equal(["badger.png", "notes.txt", "stoat.jpg", "weasel.jpg"], read.Problems.Select(p => p.Split(' ')[0]));
    }

    [Fact]
    public void Refuses_a_picture_stored_sideways()
    {
        Save("badger.jpg", 10, 10);
        var path = Path.Combine(folder, "badger.jpg");
        var jpeg = File.ReadAllBytes(path);
        // An Exif block that says only "turn this a quarter".
        byte[] exif =
        [
            0xFF, 0xE1, 0, 34, .. "Exif\0\0"u8, .. "MM"u8, 0, 42, 0, 0, 0, 8,
            0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 6, 0, 0, 0, 0, 0, 0,
        ];
        File.WriteAllBytes(path, [.. jpeg[..2], .. exif, .. jpeg[2..]]);

        Assert.Contains("sideways", Assert.Single(Read().Problems));
    }
}
