using System.Globalization;
using System.Text.RegularExpressions;
using Kompanion.Data.Catalog;

namespace Kompanion.Importer;

public record ParseResult(IReadOnlyList<Unit> Units, IReadOnlyList<string> Warnings);

/// <summary>
/// Turns the styled, positioned words of an army list into units. Anything it cannot place is reported as a warning
/// rather than guessed at or dropped.
/// </summary>
public static partial class ArmyListParser
{
    // Distances in points. Table rows are about 15 apart; the cells of one row can sit up to 2 apart.
    private const double SameRow = 3;
    private const double ValueColumn = 150;
    private const double PointsBox = 410;
    private const double PointsBoxHeight = 75;

    private static readonly string[] Qualities = ["Inexperienced", "Regular", "Veteran"];
    private static readonly string[] CostLabels = [.. Qualities, "Guts", "Luck"];

    public static ParseResult Parse(IEnumerable<Page> pages)
    {
        var units = new List<Unit>();
        var warnings = new List<string>();
        var category = "";
        string? group = null;

        foreach (var page in pages)
        {
            var titles = Rows(page.Words.Where(w => w.Style is TextStyle.Category or TextStyle.Heading));
            var unitTypes = page.Words.Where((w, i) =>
                w is { Style: TextStyle.Label, Text: "Type:" } && i > 0 && page.Words[i - 1].Text == "Unit").ToList();
            var claimed = 0;

            for (var i = 0; i < titles.Count; i++)
            {
                var title = titles[i];
                var bottom = i + 1 < titles.Count ? titles[i + 1].Y + 10 : double.MinValue;
                if (title.Words[0].Style == TextStyle.Category)
                {
                    category = title.Text;
                    group = null;
                }
                else if (!unitTypes.Any(w => w.Y < title.Y && w.Y > bottom))
                {
                    group = DisplayName(title.Text);
                }
                else
                {
                    claimed++;
                    var block = page.Words.Where(w => w.Y < title.Y + 8 && w.Y > bottom && w.Style != TextStyle.Other).ToList();
                    units.Add(new UnitParser(DisplayName(title.Text), page.Number, block, warnings).Parse(category, group));
                }
            }

            if (claimed != unitTypes.Count)
            {
                warnings.Add($"Page {page.Number}: found {unitTypes.Count} unit entries but {claimed} unit headings.");
            }
        }

        foreach (var duplicate in units.GroupBy(u => u.Id).Where(g => g.Count() > 1))
        {
            warnings.Add($"{duplicate.Count()} units share the id '{duplicate.Key}'.");
        }

        return new ParseResult(units, warnings);
    }

    private record Row(double Y, IReadOnlyList<Word> Words)
    {
        public string Text => Join(Words);
    }

    private static string Join(IEnumerable<Word> words) => string.Join(' ', words.Select(w => w.Text));

    /// <summary>Groups words into lines, top to bottom, each read left to right.</summary>
    private static List<Row> Rows(IEnumerable<Word> words)
    {
        var rows = new List<List<Word>>();
        foreach (var word in words.OrderByDescending(w => w.Y))
        {
            if (rows.Count > 0 && rows[^1][0].Y - word.Y <= SameRow)
            {
                rows[^1].Add(word);
            }
            else
            {
                rows.Add([word]);
            }
        }

        return rows.Select(r => new Row(r[0].Y, r.OrderBy(w => w.X).ToList())).ToList();
    }

    private static string DisplayName(string heading)
    {
        var name = AllCapsWord().Replace(heading, match =>
            KeptCapitals().IsMatch(match.Value) ? match.Value : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(match.Value.ToLowerInvariant()));
        return name.Replace(" - ", " – ").Replace(" In ", " in ");
    }

    // Model numbers such as M3A4(T) contain digits, so they never match as a whole word of letters.
    [GeneratedRegex(@"(?<![\w(])\p{Lu}{2,}(?!\w)|(?<=\()\p{Lu}{2,}(?!\w)")]
    private static partial Regex AllCapsWord();

    [GeneratedRegex("^(US|MMG|HMG|LMG|SMG|SSF|NCO|II|III|IV)$")]
    private static partial Regex KeptCapitals();

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NotSlug();

    private static string Slug(string name) => NotSlug().Replace(name.ToLowerInvariant(), "-").Trim('-');

    [GeneratedRegex(@"^(\d+ ?x\b|\d+ \p{Lu}|Left\b|Right\b|Forward-facing\b|Team Leader\b|Assistant\b|Paragon\b)")]
    private static partial Regex WeaponStart();

    [GeneratedRegex(@"^(?<points>[+–-]?\d+|Free)(?<each> each)?$")]
    private static partial Regex Cost();

    [GeneratedRegex(@"^(\d+) per (\w+)$")]
    private static partial Regex Limit();

    private sealed class UnitParser(string name, int page, List<Word> words, List<string> warnings)
    {
        private readonly List<Row> sections = Rows(words.Where(w => w.Style == TextStyle.Section))
            .Where(row => row.Words[0].X < 100)
            .Select(row => row with { Words = UpToGap(row.Words) })
            .ToList();

        // Hero statistics start on the same line as the special rules, further right.
        private static List<Word> UpToGap(IReadOnlyList<Word> row) =>
            row.TakeWhile((w, i) => i == 0 || w.X - row[i - 1].Right < 30).ToList();

        private double EndOfStatistics => sections.Count > 0 ? sections[0].Y + SameRow : double.MinValue;

        private void Warn(string message) => warnings.Add($"Page {page}, {name}: {message}");

        public Unit Parse(string category, string? group)
        {
            var (options, upgrades) = (new List<UnitOption>(), new List<UnitOption>());
            var rules = new List<SpecialRule>();
            RiftUnit? rift = null;

            for (var i = 0; i < sections.Count; i++)
            {
                var top = sections[i].Y;
                var bottom = i + 1 < sections.Count ? sections[i + 1].Y + SameRow : double.MinValue;
                var body = words.Where(w => w.Y < top + SameRow && w.Y > bottom && w.Style != TextStyle.Section).ToList();
                switch (sections[i].Text)
                {
                    case var t when t.StartsWith("SPECIAL RULES"):
                        rules = ParseRules(body);
                        break;
                    case var t when t.StartsWith("RIFT UNIT"):
                        rift = ParseRift(t["RIFT UNIT".Length..].Trim(' ', '(', ')'), body);
                        break;
                    case "OPTIONS":
                        options = ParseOptions(body);
                        break;
                    case "SQUAD UPGRADES" or "TEAM UPGRADES":
                        upgrades = ParseOptions(body);
                        break;
                    case var t:
                        Warn($"unknown section '{t}'.");
                        break;
                }
            }

            var unitType = Field("Unit Type:");
            if (unitType is null)
            {
                Warn("no unit type.");
            }

            return new Unit(
                Slug(name), name, page, category, group, unitType ?? "",
                Field("Unit Composition:") ?? Field("Team Composition:"), Field("Base Size:"),
                ParseWeapons(), ParseMovement(), ParseProfiles(), rules, ParseHero(), rift, options, upgrades,
                Field("Transport:"), Field("Tow:"));
        }

        /// <summary>Labels in the left column, with the baseline of each.</summary>
        private List<Row> Labels() =>
            Rows(words.Where(w => w.Style == TextStyle.Label && w.X < ValueColumn && w.Y > EndOfStatistics));

        private string? Field(string label)
        {
            var labels = Labels();
            var index = labels.FindIndex(l => l.Text == label);
            if (index < 0)
            {
                return null;
            }

            var bottom = index + 1 < labels.Count ? labels[index + 1].Y + SameRow : EndOfStatistics;
            return Join(Rows(words.Where(w => IsValue(w) && w.Y < labels[index].Y + SameRow && w.Y > bottom)).SelectMany(r => r.Words));
        }

        private static bool IsValue(Word w) => w.Style is TextStyle.Body or TextStyle.Background && w.X >= ValueColumn;

        private List<string> ParseWeapons()
        {
            var label = Labels().Find(l => l.Text is "Standard Weapon:" or "Standard Weapons:");
            var advance = words.Find(w => w is { Style: TextStyle.ColumnHead, Text: "Advance" });
            if (label is null || advance is null)
            {
                Warn("no standard weapons.");
                return [];
            }

            var weapons = new List<string>();
            // The first line can sit a little above its label when the cell is several lines tall.
            foreach (var row in Rows(words.Where(w => IsValue(w) && w.Y < label.Y + 8 && w.Y > advance.Y + SameRow)))
            {
                var bracketOpen = weapons.Count > 0 && weapons[^1].Count(c => c == '(') > weapons[^1].Count(c => c == ')');
                if (weapons.Count == 0 || (!bracketOpen && WeaponStart().IsMatch(row.Text)))
                {
                    weapons.Add(row.Text);
                }
                else
                {
                    weapons[^1] += " " + row.Text;
                }
            }

            if (weapons.Count == 0)
            {
                Warn("no standard weapons.");
            }

            // Heroes list hand weapons on one line. Mounted weapons use commas for where they are fitted.
            return weapons is ["None"] ? [] : weapons.SelectMany(w => w.Contains('(') || WeaponStart().IsMatch(w) ? [w] : w.Split(", ")).ToList();
        }

        private List<Movement> ParseMovement()
        {
            var advance = words.Find(w => w is { Style: TextStyle.ColumnHead, Text: "Advance" });
            var run = words.Find(w => w is { Style: TextStyle.ColumnHead, Text: "Run" });
            var next = Labels().Find(l => l.Text is "Quality:" or "Damage Value:" && l.Y < advance?.Y);
            if (advance is null || run is null || next is null)
            {
                Warn("no movement rate.");
                return [];
            }

            var area = words.Where(w => w.Style is TextStyle.Body or TextStyle.ColumnHead
                && w.Y < advance.Y - SameRow && w.Y > next.Y + SameRow && w.X < PointsBox).ToList();
            var split = run.X - 12;
            var rates = new List<Movement>();
            foreach (var row in Rows(area))
            {
                var when = Join(row.Words.Where(w => w.Style == TextStyle.ColumnHead)).TrimEnd(':');
                var slow = Join(row.Words.Where(w => w.Style == TextStyle.Body && w.X < split));
                var fast = Join(row.Words.Where(w => w.Style == TextStyle.Body && w.X >= split));
                if (slow.Length == 0 || fast.Length == 0)
                {
                    Warn($"incomplete movement rate '{row.Text}'.");
                }

                rates.Add(new Movement(when.Length > 0 ? when : null, slow, fast));
            }

            if (rates.Count == 0)
            {
                Warn("no movement rate.");
            }

            return rates;
        }

        private List<Profile> ParseProfiles()
        {
            var labels = Labels();
            List<string> Across(string label, TextStyle style) => labels.Find(l => l.Text == label) is { } row
                ? words.Where(w => w.Style == style && w.X >= ValueColumn && Math.Abs(w.Y - row.Y) <= SameRow).OrderBy(w => w.X).Select(w => w.Text).ToList()
                : [];

            var qualities = Across("Quality:", TextStyle.ColumnHead);
            var damage = Across("Damage Value:", TextStyle.Body);
            var morale = Across("Morale Value:", TextStyle.Body);
            if (damage.Count == 1)
            {
                damage = Enumerable.Repeat(damage[0], qualities.Count).ToList();
            }

            var heading = words.Find(w => w is { Style: TextStyle.Section, Text: "REQUISITION" });
            var box = Rows(words.Where(w => heading is not null && w.Style == TextStyle.Label && w.X >= PointsBox
                && w.Y < heading.Y && w.Y > heading.Y - PointsBoxHeight));
            var points = new Dictionary<string, int>();
            foreach (var row in box)
            {
                var quality = row.Words.Count == 2 ? row.Words[0].Text.TrimEnd(':') : qualities is [var only] ? only : null;
                if (quality is null || !int.TryParse(row.Words[^1].Text, out var value) || !points.TryAdd(quality, value))
                {
                    Warn($"could not read points '{row.Text}'.");
                }
            }

            if (qualities.Count == 0 || damage.Count != qualities.Count || morale.Count != qualities.Count
                || !points.Keys.ToHashSet().SetEquals(qualities) || qualities.Except(Qualities).Any()
                || !damage.All(d => d.EndsWith('+')) || !morale.All(m => int.TryParse(m, out _)))
            {
                Warn($"statistics do not line up: quality [{string.Join(", ", qualities)}], points [{string.Join(", ", points)}], "
                    + $"damage [{string.Join(", ", damage)}], morale [{string.Join(", ", morale)}].");
                return [];
            }

            return qualities.Select((q, i) => new Profile(q, points[q], damage[i], int.Parse(morale[i]))).ToList();
        }

        private HeroStatistics? ParseHero()
        {
            var heading = words.Find(w => w is { Style: TextStyle.Section, Text: "HERO" });
            if (heading is null)
            {
                return null;
            }

            int Statistic(string label)
            {
                var last = label.Split(' ')[^1];
                var word = words.Find(w => w.Style == TextStyle.Label && w.Text == last && w.X >= heading.X - 5 && w.Y < heading.Y);
                var value = word is null ? null : words.Find(w => w.Style == TextStyle.Body && w.X > word.X && Math.Abs(w.Y - word.Y) <= SameRow && int.TryParse(w.Text, out _));
                if (word is not null && value is null)
                {
                    Warn($"could not read hero statistic '{label}'.");
                }

                return value is null ? 0 : int.Parse(value.Text);
            }

            return new HeroStatistics(Statistic("Guts:"), Statistic("Luck:"), Statistic("Rift Mastery:"));
        }

        private List<SpecialRule> ParseRules(List<Word> body)
        {
            var edge = words.Find(w => w is { Style: TextStyle.Section, Text: "HERO" })?.X - 5 ?? double.MaxValue;
            var rules = Rows(body.Where(w => w.X < edge && !IsBullet(w)))
                .Where(row => row.Words[0] is { Style: TextStyle.Label, X: < 100 })
                .Select(row =>
                {
                    var rule = Join(row.Words.TakeWhile(w => w.Style == TextStyle.Label && w.Text != "–"));
                    return new SpecialRule(rule, row.Words.Any(w => w.Text == "–"));
                })
                .ToList();

            var bullets = body.Count(IsBullet);
            if (bullets != rules.Count)
            {
                Warn($"{bullets} special rules listed but {rules.Count} read.");
            }

            return rules;
        }

        private RiftUnit ParseRift(string condition, List<Word> body)
        {
            var labels = Rows(body.Where(w => w.Style == TextStyle.Label && w.X < ValueColumn));
            List<Row> Value(string label)
            {
                var index = labels.FindIndex(l => l.Text.StartsWith(label));
                if (index < 0)
                {
                    return [];
                }

                var next = labels.Skip(index + 1).FirstOrDefault(l => !l.Text.StartsWith("Enhancement"));
                return Rows(body.Where(w => w.X >= ValueColumn && w.Y < labels[index].Y + SameRow && w.Y > (next?.Y + SameRow ?? double.MinValue)));
            }

            string? Text(string label) => Join(Value(label).SelectMany(r => r.Words)).TrimEnd('.') is { Length: > 0 } text and not "None" ? text : null;

            var dice = Value("Rift Dice:").SelectMany(r => r.Words).ToList();
            if (dice.Count == 0 || !int.TryParse(dice[0].Text, out var count))
            {
                Warn("could not read the number of Rift Dice.");
                count = 0;
            }

            var note = Join(dice.Skip(1));
            var enhancements = Value("Active Rift")
                .Where(r => r.Words[0].Style == TextStyle.ColumnHead)
                .Select(r => Join(r.Words.TakeWhile(w => w.Style == TextStyle.ColumnHead)).TrimEnd('.'))
                .ToList();
            if (enhancements.Count == 0 && labels.Any(l => l.Text.StartsWith("Active Rift")))
            {
                Warn("could not read the Rift enhancements.");
            }

            return new RiftUnit(
                condition.Length > 0 ? DisplayName(condition).Replace("Only If Armed With", "Only if armed with") : null,
                count, note.Length > 0 ? note : null, enhancements, Text("Surging Bonus:"), Text("Exhausted Penalty:"));
        }

        private static bool IsBullet(Word w) => w.Text == "•";

        private List<UnitOption> ParseOptions(List<Word> body)
        {
            var heads = body.Where(w => w.Text is "Points" or "per" or "model" or "Limit" && w.Style == TextStyle.ColumnHead).ToList();
            var perModel = heads.Any(w => w.Text == "model");
            var limitEdge = heads.Find(w => w.Text == "Limit")?.X - 18 ?? double.MaxValue;
            var headY = heads.Count > 0 ? heads.Min(w => w.Y) : double.MaxValue;

            var bullets = body.Where(w => IsBullet(w) && w.Y < headY).OrderByDescending(w => w.Y).ToList();
            if (heads.Count == 0 || bullets.Count == 0)
            {
                Warn("could not read an options table.");
                return [];
            }

            // Each bullet is centred on its row, so every other word belongs to the nearest one.
            return body.Where(w => w.Y < headY - SameRow && !IsBullet(w))
                .ToLookup(w => bullets.MinBy(b => Math.Abs(b.Y - w.Y))!)
                .OrderByDescending(g => g.Key.Y)
                .Select(g => ParseOption([.. g], perModel, limitEdge))
                .ToList();
        }

        private UnitOption ParseOption(List<Word> cell, bool perModel, double limitEdge)
        {
            var numbers = cell.Where(w => w.Style == TextStyle.Body).ToList();
            var limitText = Join(Rows(numbers.Where(w => w.X >= limitEdge)).SelectMany(r => r.Words));
            var costRows = Rows(numbers.Where(w => w.X < limitEdge));

            var labels = costRows.Count > 1
                ? cell.Where(w => w.Style is TextStyle.Label or TextStyle.ColumnHead && w.X > 265 && CostLabels.Contains(w.Text)).ToList()
                : [];
            var lines = Rows(cell.Except(numbers).Except(labels));
            var text = new List<Word>();
            var note = new List<Word>();
            foreach (var line in lines)
            {
                var isNote = line.Words[0].Text == "–";
                foreach (var word in line.Words)
                {
                    (isNote || word.Style == TextStyle.Note ? note : text).Add(word);
                }
            }

            var option = Join(text).TrimEnd(':');
            var costs = new List<OptionCost>();
            foreach (var row in costRows)
            {
                var parts = row.Text.Split(" / ");
                var choices = parts.Length > 1 ? option.Split(" or ") : [];
                for (var i = 0; i < parts.Length; i++)
                {
                    var match = Cost().Match(parts[i]);
                    var label = labels.Find(l => Math.Abs(l.Y - row.Y) <= SameRow)?.Text
                        ?? (choices.Length == parts.Length ? Regex.Replace(choices[i], "^(Add )?an? ", "") : null);
                    if (!match.Success || (label is null && costRows.Count * parts.Length > 1))
                    {
                        Warn($"could not read the cost '{row.Text}' of option '{option}'.");
                        continue;
                    }

                    var value = match.Groups["points"].Value;
                    costs.Add(new OptionCost(label, value == "Free" ? 0 : int.Parse(value.Replace('–', '-').TrimStart('+')), match.Groups["each"].Success));
                }
            }

            var limit = Limit().Match(limitText);
            if (option.Length == 0 || costs.Count == 0 || (limitText.Length > 0 && !limit.Success) || (limitText.Length == 0 && limitEdge < double.MaxValue))
            {
                Warn($"incomplete option '{option}' (limit '{limitText}').");
            }

            var noteText = Join(note).TrimStart('–', ' ').Trim();
            if (noteText.StartsWith('(') && noteText.EndsWith(')'))
            {
                noteText = noteText[1..^1];
            }

            return new UnitOption(option, noteText.Length > 0 ? noteText : null, costs, perModel,
                limit.Success ? new OptionLimit(int.Parse(limit.Groups[1].Value), limit.Groups[2].Value) : null);
        }
    }
}
