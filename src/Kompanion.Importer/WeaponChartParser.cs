using System.Text.RegularExpressions;
using Kompanion.Core.Catalog;
using UglyToad.PdfPig;

namespace Kompanion.Importer;

/// <summary>What a word's typeface says about its role on a Weapons Chart page of the rulebook.</summary>
public enum ChartStyle
{
    Other,

    /// <summary>"Weapons Chart – Small Arms".</summary>
    Title,
    ColumnHead,
    Cell,
}

/// <param name="Y">Baseline, measured up from the bottom of the page.</param>
public record ChartWord(string Text, double X, double Y, ChartStyle Style);

public record ChartPage(int Number, IReadOnlyList<ChartWord> Words);

public record WeaponChartResult(IReadOnlyList<Weapon> Weapons, IReadOnlyList<string> Warnings);

public static class ChartReader
{
    public static IReadOnlyList<ChartPage> Read(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return document.GetPages()
            .Select(page => new ChartPage(page.Number, page.GetWords()
                .Select(word => new ChartWord(
                    word.Text.Replace('”', '"').Replace('“', '"'),
                    word.BoundingBox.Left,
                    word.Letters[0].StartBaseLine.Y,
                    StyleOf(word.FontName ?? "", word.Letters[0].PointSize)))
                .ToList()))
            .ToList();
    }

    private static ChartStyle StyleOf(string font, double size) => font[(font.IndexOf('+') + 1)..] switch
    {
        "RustCore-Stamp" when size < 16 => ChartStyle.Title,
        "AkzidenzGrotesk-Bold" => ChartStyle.ColumnHead,
        "AkzidenzGrotesk-Roman" => ChartStyle.Cell,
        _ => ChartStyle.Other,
    };
}

/// <summary>Reads the Weapons Charts. Anything that does not fit is a warning, never a guess.</summary>
public static partial class WeaponChartParser
{
    private const string TitleStart = "Weapons Chart –";

    /// <param name="pageOffset">How far the PDF's page numbers run ahead of the printed ones.</param>
    public static WeaponChartResult Parse(IReadOnlyList<ChartPage> pages, int pageOffset)
    {
        var weapons = new List<Weapon>();
        var warnings = new List<string>();

        foreach (var page in pages)
        {
            var titles = Lines(page.Words.Where(w => w.Style == ChartStyle.Title))
                .Where(line => Text(line).StartsWith(TitleStart))
                .OrderByDescending(line => line[0].Y)
                .ToList();

            for (var i = 0; i < titles.Count; i++)
            {
                var chart = Text(titles[i])[TitleStart.Length..].Trim();
                var (top, bottom) = (titles[i][0].Y, i + 1 < titles.Count ? titles[i + 1][0].Y : double.MinValue);
                var within = page.Words.Where(w => w.Y < top && w.Y > bottom).ToList();
                ReadChart(chart, page.Number - pageOffset, within, weapons, warnings);
            }
        }

        if (weapons.Count == 0)
        {
            warnings.Add("No Weapons Chart was found.");
        }

        foreach (var repeated in weapons.GroupBy(w => w.Id).Where(g => g.Count() > 1))
        {
            warnings.Add($"More than one row is called {repeated.Key}.");
        }

        return new WeaponChartResult(weapons, warnings);
    }

    private static void ReadChart(string chart, int page, List<ChartWord> words, List<Weapon> weapons, List<string> warnings)
    {
        var heads = words.Where(w => w.Style == ChartStyle.ColumnHead).ToList();
        double? Column(string name) => heads.FirstOrDefault(h => h.Text == name)?.X;
        if (Column("Range") is not { } range || Column("Shots") is not { } shots || Column("Pen") is not { } pen || Column("Special") is not { } special)
        {
            warnings.Add($"{chart}, page {page}: the column headings are not as expected.");
            return;
        }

        // Values are centred under their heading, so a column starts a little to its left.
        double[] starts = [range - 12, shots - 8, pen - 8, special - 8];
        int ColumnOf(ChartWord word) => starts.Count(start => word.X >= start);

        var cells = words.Where(w => w.Style == ChartStyle.Cell && w.Y < heads[0].Y).ToList();
        // Every row has exactly one Shots value, and the rest of the row sits within a line of it.
        var anchors = cells.Where(w => ColumnOf(w) == 2).OrderByDescending(w => w.Y).ToList();
        var rows = anchors.Select(_ => new List<ChartWord>()).ToList();
        foreach (var word in cells)
        {
            var nearest = anchors.Select((a, i) => (Distance: Math.Abs(a.Y - word.Y), i)).OrderBy(a => a.Distance).FirstOrDefault();
            if (anchors.Count == 0 || nearest.Distance > 12)
            {
                warnings.Add($"{chart}, page {page}: '{word.Text}' is not part of any row.");
                continue;
            }

            rows[nearest.i].Add(word);
        }

        string? type = null;
        foreach (var row in rows)
        {
            string Cell(int column) => Text(row.Where(w => ColumnOf(w) == column).OrderByDescending(w => Math.Round(w.Y / 4)).ThenBy(w => w.X).ToList());

            // "Type – Mode" on a weapon's first row, then "– Mode" alone on its others.
            var named = Cell(0).Split('–', 2, StringSplitOptions.TrimEntries);
            type = named[0].Length > 0 ? named[0] : type;
            var mode = named.Length > 1 ? named[1] : null;
            var (reach, rate, punch) = (Cell(1), Cell(2), Cell(3));
            if (type is null || reach.Length == 0 || punch.Length == 0 || !ShotsValue().IsMatch(rate))
            {
                warnings.Add($"{chart}, page {page}: the row '{Text(row.OrderBy(w => w.X).ToList())}' is incomplete.");
                continue;
            }

            var rules = Cell(4);
            weapons.Add(new Weapon(
                Slug(mode is null ? type : $"{type} {mode}"), chart, type, mode, reach, rate.TrimEnd('*'), punch, rules is "–" or "-" ? "" : rules,
                rate.EndsWith('*'), page));
        }
    }

    private static List<List<ChartWord>> Lines(IEnumerable<ChartWord> words) =>
        words.GroupBy(w => Math.Round(w.Y)).Select(line => line.OrderBy(w => w.X).ToList()).ToList();

    private static string Text(IReadOnlyList<ChartWord> words) => string.Join(' ', words.Select(w => w.Text));

    private static string Slug(string name) => NotSlug().Replace(name.ToLowerInvariant(), "-").Trim('-');

    [GeneratedRegex(@"^\d+\*?$")]
    private static partial Regex ShotsValue();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotSlug();
}
