using System.Globalization;
using System.Text.RegularExpressions;
using Kompanion.Core.Catalog;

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
    private static readonly string[] CostLabels = [.. Qualities, "Guts", "Luck", "Rift Mastery"];

    public static ParseResult Parse(IEnumerable<Page> pages)
    {
        var units = new List<Unit>();
        var warnings = new List<string>();
        var category = "";
        string? group = null;

        foreach (var page in pages)
        {
            var titles = Rows(page.Words.Where(w => w.Style is TextStyle.Category or TextStyle.Heading))
                // One heading has an accent drawn as a separate dash above it.
                .Where(row => row.Text.Any(char.IsLetter))
                .ToList();
            // Every unit has a points box. Other labels are less reliable: one unit is printed without its type.
            var pointsBoxes = page.Words.Where(w => w is { Style: TextStyle.Section, Text: "REQUISITION" }).ToList();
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
                else if (!pointsBoxes.Any(w => w.Y < title.Y + 8 && w.Y > bottom))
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

            if (claimed != pointsBoxes.Count)
            {
                warnings.Add($"Page {page.Number}: found {pointsBoxes.Count} unit entries but {claimed} unit headings.");
            }

            // A title page without units, such as the special platoons, does not introduce the pages after it.
            if (claimed == 0)
            {
                category = "";
                group = null;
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
        return SmallWords().Replace(name.Replace(" - ", " – "), match => match.Value.ToLowerInvariant());
    }

    // Model numbers such as M3A4(T) contain digits, so they never match as a whole word of letters.
    [GeneratedRegex(@"(?<![\w(])\p{Lu}{2,}(?!\w)|(?<=\()\p{Lu}{2,}(?!\w)")]
    private static partial Regex AllCapsWord();

    [GeneratedRegex("^(US|MMG|HMG|LMG|SMG|SSF|NCO|AT|PIAT|QLT|DM|KV|ZP|GAZ|I{2,3}[A-Z]?|IV|VI{0,3})$")]
    private static partial Regex KeptCapitals();

    [GeneratedRegex("(?<= )(In|Of|The|And|For|With|Mit)(?= )")]
    private static partial Regex SmallWords();

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NotSlug();

    private static string Slug(string name) => NotSlug().Replace(name.ToLowerInvariant(), "-").Trim('-');

    [GeneratedRegex(@"^(\d+ ?x\b|\d+ \p{Lu}|Left\b|Right\b|Twin\b|Forward-facing\b|Team Leader\b|Assistant\b|Paragon\b|[^–(]{1,30} – )")]
    private static partial Regex WeaponStart();

    [GeneratedRegex(@", (?![^(]*\))")]
    private static partial Regex CommaOutsideBrackets();

    [GeneratedRegex(@"^(?<points>[+–-]?\d+|Free)(?<each> each)?$")]
    private static partial Regex Cost();

    [GeneratedRegex(@"^(\d+)(?: per (.+))?$")]
    private static partial Regex Limit();

    private sealed class UnitParser
    {
        private readonly string name;
        private readonly int page;
        private readonly List<string> warnings;
        private readonly List<Word> words;
        private readonly List<WeaponProfile> weaponProfiles = [];
        private readonly List<Row> sections;

        public UnitParser(string name, int page, List<Word> allWords, List<string> warnings)
        {
            (this.name, this.page, this.warnings) = (name, page, warnings);
            words = TakeWeaponTables(allWords);
            sections = Rows(words.Where(w => w.Style == TextStyle.Section))
                .Where(row => row.Words[0].X < 100)
                .Select(row => row with { Words = UpToGap(row.Words) })
                .ToList();
        }

        // Hero statistics start on the same line as the special rules, further right.
        private static List<Word> UpToGap(IReadOnlyList<Word> row) =>
            row.TakeWhile((w, i) => i == 0 || w.X - row[i - 1].Right < 30).ToList();

        /// <summary>
        /// Reads weapon profile tables, which can sit among the statistics or under an option, and returns the other words.
        /// </summary>
        private List<Word> TakeWeaponTables(List<Word> all)
        {
            foreach (var range in all.Where(w => w is { Style: TextStyle.Label, Text: "Range" }).ToList())
            {
                Word? Head(string text) => all.Find(w => w.Style == TextStyle.Label && w.Text == text && Math.Abs(w.Y - range.Y) <= SameRow);
                if (Head("Type") is null || Head("Shots") is not { } shots || Head("Pen") is not { } pen)
                {
                    continue;
                }

                var bottom = all.Where(w => w.Y < range.Y - SameRow
                        && (w.Style is TextStyle.Section or TextStyle.ColumnHead || w is { Style: TextStyle.Label, X: < ValueColumn }))
                    .Select(w => w.Y + SameRow).DefaultIfEmpty(double.MinValue).Max();
                var cells = all.Where(w => w.Y < range.Y - SameRow && w.Y > bottom).ToList();

                static bool Under(Word cell, Word head) => Math.Abs((cell.X + cell.Right - head.X - head.Right) / 2) < 25;
                var rows = cells.Where(w => Under(w, shots)).ToList();
                foreach (var row in rows)
                {
                    var own = cells.Where(w => rows.MinBy(r => Math.Abs(r.Y - w.Y)) == row).ToList();
                    string Cell(Func<Word, bool> isIn) => Join(Rows(own.Where(isIn)).SelectMany(r => r.Words));
                    var profile = new WeaponProfile(
                        Cell(w => w.Right < range.X), Cell(w => Under(w, range)), Cell(w => Under(w, shots)), Cell(w => Under(w, pen)),
                        Cell(w => w.X > pen.Right + 10));
                    weaponProfiles.Add(profile);
                    if (profile.Weapon.Length == 0 || profile.Range.Length == 0 || profile.Pen.Length == 0)
                    {
                        Warn($"incomplete weapon profile '{profile.Weapon}'.");
                    }
                }

                if (rows.Count == 0)
                {
                    Warn("could not read a weapon profile table.");
                }

                all = all.Where(w => Math.Abs(w.Y - range.Y) > SameRow && !cells.Contains(w)).ToList();
            }

            return all;
        }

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
                    case "OPTION" or "OPTIONS":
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

            var composition = Field("Unit Composition:") ?? Field("Team Composition:");
            var unitType = Field("Unit Type:");
            if (unitType is null)
            {
                // The Automated Carrier has its type printed on the composition line, and no type line.
                (unitType, composition) = (composition, null);
            }

            if (category.Length == 0)
            {
                // Heroes do not always have a chapter heading.
                category = unitType?.StartsWith("Hero") == true ? "Heroes" : "";
                if (category.Length == 0)
                {
                    Warn("no category.");
                }
            }

            if (unitType is null)
            {
                Warn("no unit type.");
            }

            return new Unit(
                Slug(name), name, page, category, group, unitType ?? "",
                composition, Field("Base Size:", ", "),
                ParseWeapons(), weaponProfiles, ParseMovement(), ParseProfiles(rules), rules, ParseHero(), rift, options, upgrades,
                Field("Transport:"), Field("Tow:"));
        }

        /// <summary>Labels in the left column, with the baseline of each.</summary>
        private List<Row> Labels() =>
            Rows(words.Where(w => w.Style == TextStyle.Label && w.X < ValueColumn && w.Y > EndOfStatistics));

        private string? Field(string label, string between = " ")
        {
            var labels = Labels();
            var index = labels.FindIndex(l => l.Text == label);
            if (index < 0)
            {
                return null;
            }

            var bottom = index + 1 < labels.Count ? labels[index + 1].Y + SameRow : EndOfStatistics;
            return string.Join(between, Rows(words.Where(w => IsValue(w) && w.Y < labels[index].Y + SameRow && w.Y > bottom)).Select(r => r.Text));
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
                var unfinished = bracketOpen || (weapons.Count > 0 && (weapons[^1].EndsWith(" and") || weapons[^1].EndsWith(" with")));
                if (weapons.Count == 0 || (!unfinished && WeaponStart().IsMatch(row.Text)))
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
            return weapons is ["None"] ? [] : weapons.SelectMany(w => WeaponStart().IsMatch(w) ? [w] : CommaOutsideBrackets().Split(w)).ToList();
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

        private List<Profile> ParseProfiles(List<SpecialRule> rules)
        {
            var labels = Labels();
            List<string> Across(string label, TextStyle style) => labels.Find(l => l.Text == label) is { } row
                ? words.Where(w => w.Style == style && w.X is >= ValueColumn and < PointsBox && Math.Abs(w.Y - row.Y) <= SameRow).OrderBy(w => w.X).Select(w => w.Text).ToList()
                : [];

            var qualities = Across("Quality:", TextStyle.ColumnHead);
            var damage = Across("Damage Value:", TextStyle.Body);
            var morale = Across("Morale Value:", TextStyle.Body);
            // "(Fearless)" beside the morale value is a special rule, which one unit leaves out of its list.
            if (morale.Remove("(Fearless)") && rules.All(rule => rule.Name != "Fearless"))
            {
                rules.Add(new SpecialRule("Fearless", false));
            }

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
                var word = words.Find(w => w.Text == last && w.X >= heading.X - 15 && w.Y < heading.Y);
                var value = word is null ? null : words.Find(w => w.Style == TextStyle.Body && w.X > word.X && Math.Abs(w.Y - word.Y) <= SameRow && int.TryParse(w.Text, out _));
                if (word is not null && value is null)
                {
                    Warn($"could not read hero statistic '{label}'.");
                }

                return value is null ? 0 : int.Parse(value.Text);
            }

            // A statistic the hero does not have is left out of the list, but there is always at least one.
            var hero = new HeroStatistics(Statistic("Guts:"), Statistic("Luck:"), Statistic("Rift Mastery:"));
            if (hero is { Guts: 0, Luck: 0, RiftMastery: 0 })
            {
                Warn("could not read any hero statistics.");
            }

            return hero;
        }

        private List<SpecialRule> ParseRules(List<Word> body)
        {
            var edge = words.Find(w => w is { Style: TextStyle.Section, Text: "HERO" })?.X - 5 ?? double.MaxValue;
            var rows = Rows(body.Where(w => w.X < edge && !IsBullet(w)));
            // Rule names are bold, except in the odd unit where the whole list is plain.
            var nameStyle = rows.Any(row => row.Words[0].Style == TextStyle.Label) ? TextStyle.Label : TextStyle.Body;
            var rules = rows
                .Where(row => row.Words[0].Style == nameStyle && row.Words[0].X < 100)
                .Select(row =>
                {
                    var rule = row.Words.TakeWhile(w => w.Style == nameStyle && w.Text != "–").ToList();
                    return new SpecialRule(Join(rule), rule.Count < row.Words.Count);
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
            static string LeadingWords(Row row, TextStyle style) =>
                Join(row.Words.TakeWhile(w => w.Style == style && w.Text != "–")).TrimEnd('.');
            var active = Value("Active Rift");
            var enhancements = active.Where(r => r.Words[0].Style == TextStyle.ColumnHead).Select(r => LeadingWords(r, TextStyle.ColumnHead)).ToList();
            if (enhancements.Count == 0 && active.Count > 0 && active[0].Words[0].Style == TextStyle.Label)
            {
                enhancements.Add(LeadingWords(active[0], TextStyle.Label));
            }

            if (enhancements.Count == 0 && labels.Any(l => l.Text.StartsWith("Active Rift")))
            {
                Warn("could not read the Rift enhancements.");
            }

            return new RiftUnit(
                condition.Length > 0 ? DisplayName(condition).Replace("Only If Armed", "Only if armed") : null,
                count, note.Length > 0 ? note : null, enhancements, Text("Surging Bonus:"), Text("Exhausted Penalty:"));
        }

        /// <summary>Turns "* +3 if Engineers taken" into "if Engineers taken", or null if it is about another cost.</summary>
        private static string? FootnoteCondition(Row footnote, string cost) =>
            footnote.Text.StartsWith($"* {cost} ") ? footnote.Text[$"* {cost} ".Length..] : null;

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

            var footnote = Rows(body.Where(w => w.Y < headY - SameRow)).Find(row => row.Words[0].Text == "*");
            var cells = JoinRiftMastery(body.Where(w => w.Y < headY - SameRow && !IsBullet(w) && footnote?.Words.Contains(w) != true));

            // Each bullet is centred on its row, so every other word belongs to the nearest one. A cost for each quality
            // takes up several lines, and on tight tables the last can be nearer the next bullet, so those move together.
            var owner = new Dictionary<Word, Word>();
            var labels = new Dictionary<Word, string>();
            foreach (var group in CostGroups(cells, limitEdge))
            {
                var middle = group.Average(g => g.Label.Y);
                var bullet = bullets.MinBy(b => Math.Abs(b.Y - middle))!;
                foreach (var (label, cost) in group)
                {
                    owner[cost] = bullet;
                    labels[cost] = label.Text;
                    cells.Remove(label);
                }
            }

            return cells
                .ToLookup(w => owner.GetValueOrDefault(w) ?? bullets.MinBy(b => Math.Abs(b.Y - w.Y))!)
                .OrderByDescending(g => g.Key.Y)
                .Select(g => ParseOption([.. g], perModel, limitEdge, labels, footnote))
                .ToList();
        }

        private static List<Word> JoinRiftMastery(IEnumerable<Word> source)
        {
            var result = source.ToList();
            foreach (var rift in result.Where(w => w.Text == "Rift").ToList())
            {
                if (result.Find(w => w.Text == "Mastery" && Math.Abs(w.Y - rift.Y) <= 1 && w.X > rift.X && w.X - rift.Right < 6) is { } mastery)
                {
                    result.Remove(mastery);
                    result[result.IndexOf(rift)] = rift with { Text = "Rift Mastery", Right = mastery.Right };
                }
            }

            return result;
        }

        /// <summary>Finds runs of two or more labelled costs, such as one for each quality.</summary>
        private static List<List<(Word Label, Word Cost)>> CostGroups(List<Word> cells, double limitEdge)
        {
            var pairs = new List<(Word Label, Word Cost)>();
            foreach (var label in cells.Where(w => CostLabels.Contains(w.Text)).OrderByDescending(w => w.Y))
            {
                var next = cells.Where(w => w.X > label.X && Math.Abs(w.Y - label.Y) <= SameRow).MinBy(w => w.X);
                if (next is { Style: TextStyle.Body } && next.X < limitEdge && Cost().IsMatch(next.Text))
                {
                    pairs.Add((label, next));
                }
            }

            var groups = new List<List<(Word Label, Word Cost)>>();
            foreach (var pair in pairs)
            {
                if (groups.Count > 0 && Qualities.Contains(pair.Label.Text) == Qualities.Contains(groups[^1][^1].Label.Text)
                    && Array.IndexOf(CostLabels, pair.Label.Text) > Array.IndexOf(CostLabels, groups[^1][^1].Label.Text)
                    && groups[^1][^1].Label.Y - pair.Label.Y < 20)
                {
                    groups[^1].Add(pair);
                }
                else
                {
                    groups.Add([pair]);
                }
            }

            return groups.Where(g => g.Count > 1).ToList();
        }

        private UnitOption ParseOption(List<Word> cell, bool perModel, double limitEdge, Dictionary<Word, string> labels, Row? footnote)
        {
            var numbers = cell.Where(w => w.Style == TextStyle.Body).ToList();
            var limitText = Join(Rows(numbers.Where(w => w.X >= limitEdge)).SelectMany(r => r.Words));
            var costRows = Rows(numbers.Where(w => w.X < limitEdge));

            var text = new List<Word>();
            var note = new List<Word>();
            var noteStarted = false;
            foreach (var line in Rows(cell.Except(numbers)))
            {
                noteStarted |= line.Words[0].Text.StartsWith('–');
                foreach (var word in line.Words)
                {
                    (noteStarted || word.Style == TextStyle.Note ? note : text).Add(word);
                }
            }

            var option = Join(text).TrimEnd(':');
            var costs = new List<OptionCost>();
            foreach (var row in costRows)
            {
                // "+4/+3*" is the usual cost, then the cost when the footnote applies.
                var hasFootnote = row.Text.EndsWith('*') && footnote is not null;
                var parts = hasFootnote ? row.Text.TrimEnd('*').Split('/') : row.Text.Split(" / ");
                var choices = parts.Length > 1 ? option.Split(" or ") : [];
                for (var i = 0; i < parts.Length; i++)
                {
                    var match = Cost().Match(parts[i]);
                    var label = labels.GetValueOrDefault(row.Words[0])
                        ?? (hasFootnote ? (i == 0 ? null : FootnoteCondition(footnote!, parts[i]))
                            : choices.Length == parts.Length ? Regex.Replace(choices[i], "^(Add )?an? ", "") : null);
                    if (!match.Success || (label is null && costRows.Count * parts.Length > 1 && !(hasFootnote && i == 0)))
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
                limit.Success ? new OptionLimit(int.Parse(limit.Groups[1].Value), limit.Groups[2].Success ? limit.Groups[2].Value : null) : null);
        }
    }
}
