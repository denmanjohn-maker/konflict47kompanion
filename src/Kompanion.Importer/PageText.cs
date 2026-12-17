using UglyToad.PdfPig;

namespace Kompanion.Importer;

/// <summary>What a word's typeface says about its role. The army lists use one typeface per role.</summary>
public enum TextStyle
{
    Other,
    Category,
    Heading,
    Section,
    Label,
    ColumnHead,
    Body,
    Note,
    Background,
}

/// <param name="Y">Baseline, measured up from the bottom of the page.</param>
public record Word(string Text, double X, double Right, double Y, TextStyle Style);

public record Page(int Number, IReadOnlyList<Word> Words);

public static class PdfReader
{
    public static IReadOnlyList<Page> Read(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return document.GetPages()
            .Select(page => new Page(page.Number, page.GetWords()
                .Select(word => new Word(
                    Normalise(word.Text),
                    word.BoundingBox.Left,
                    word.BoundingBox.Right,
                    word.Letters[0].StartBaseLine.Y,
                    StyleOf(word.FontName ?? "", word.Letters[0].PointSize)))
                .ToList()))
            .ToList();
    }

    // The lists mix straight and curly inch marks.
    private static string Normalise(string text) => text.Replace('”', '"').Replace('“', '"');

    private static TextStyle StyleOf(string font, double size)
    {
        var name = font[(font.IndexOf('+') + 1)..];
        return name switch
        {
            "RustCore-Stamp" when size >= 30 => TextStyle.Category,
            "RustCore-Clean" when size >= 14 => TextStyle.Heading,
            // A few bullets are set in the heading typeface.
            "RustCore-Clean" when size < 12 => TextStyle.Body,
            "Veneer-TwoRegular" when size < 14 => TextStyle.Section,
            "AlbertanPro-SemiBold" when size < 10 => TextStyle.Label,
            "AlbertanPro-SemiBdIt" => TextStyle.ColumnHead,
            "AlbertanPro" or "AlbertanPro-Light" or "AlbertanPro-Book" when size < 10 => TextStyle.Body,
            "AlbertanPro-MediumIt" => TextStyle.Note,
            "AlbertanPro-Italic" when size is > 8 and < 10 => TextStyle.Background,
            _ => TextStyle.Other,
        };
    }
}
