using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Kompanion.Core.Catalog;

/// <summary>Finds the chart weapons named in an army list's free text, such as "1x Forward-facing, Hull-mounted MMG".</summary>
public static partial class WeaponMatcher
{
    /// <summary>What the army lists call a weapon, when the chart's own name does not give it. Names only: the numbers stay out of the repository.</summary>
    private static readonly Dictionary<string, string[]> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Medium Machine Gun (MMG)"] = ["Medium Machine Gun"],
        ["Heavy Machine Gun (HMG)"] = ["Heavy Machine Gun"],
        ["Light Machine Gun (LMG)"] = ["Light Machine Gun"],
        ["Submachine Gun (SMG)"] = ["Submachine Gun"],
        ["Super-heavy AT Gun"] = ["Super Heavy AT Gun"],
    };

    /// <summary>What has been worked out for each chart, because the guide asks again every time the page is drawn.</summary>
    private static readonly ConditionalWeakTable<IReadOnlyList<Weapon>, Known> Remembered = [];

    private sealed class Known(IReadOnlyList<Weapon> chart)
    {
        // A longer name wins, so "Assault Rifle" is not taken for a Rifle. Whole words only, with an optional plural.
        public List<(string Type, Regex Name)> Names { get; } = chart.Select(w => w.Type).Distinct()
            .SelectMany(type => NamesOf(type).Select(name => (Type: type, Name: name)))
            .OrderByDescending(c => c.Name.Length)
            .Select(c => (c.Type, new Regex($@"(?<![\w-]){Regex.Escape(c.Name)}s?(?![\w-])", RegexOptions.IgnoreCase)))
            .ToList();

        public Dictionary<string, IReadOnlyList<Weapon>> Lines { get; } = [];
    }

    /// <summary>The chart rows for every weapon the line names, in the order it names them. A weapon with modes gives a row for each.</summary>
    public static IReadOnlyList<Weapon> Find(string line, IReadOnlyList<Weapon> chart)
    {
        var known = Remembered.GetValue(chart, c => new Known(c));
        lock (known)
        {
            if (!known.Lines.TryGetValue(line, out var rows))
            {
                known.Lines[line] = rows = Search(line, chart, known.Names);
            }

            return rows;
        }
    }

    private static IReadOnlyList<Weapon> Search(string line, IReadOnlyList<Weapon> chart, List<(string Type, Regex Name)> names)
    {
        var found = new List<(int Start, int End, string Type)>();
        foreach (var (type, name) in names)
        {
            foreach (Match match in name.Matches(line))
            {
                // A "Light Schienenkanone" is not the chart's Schienenkanone: a size the name does not have makes it another weapon.
                // So does "(Vehicle)" after a name that is not the chart's vehicle version.
                if (Size().IsMatch(line[..match.Index]) || VehicleVersion().IsMatch(line[(match.Index + match.Length)..]))
                {
                    continue;
                }

                if (!found.Any(f => match.Index < f.End && f.Start < match.Index + match.Length))
                {
                    found.Add((match.Index, match.Index + match.Length, type));
                }
            }
        }

        return found.OrderBy(f => f.Start).Select(f => f.Type).Distinct()
            .SelectMany(type => chart.Where(w => w.Type == type))
            .ToList();
    }

    /// <summary>
    /// The part of a bought option that names what the unit now has: "Replace Rifle with SMG" gives "SMG".
    /// Null when the option is not about a weapon it gains, such as extra soldiers.
    /// </summary>
    public static string? Gained(string option)
    {
        if (Replacement().Match(option) is { Success: true } replaced)
        {
            return replaced.Groups[1].Value;
        }

        if (option.StartsWith("Add ", StringComparison.OrdinalIgnoreCase))
        {
            // "Add Close Combat Blades to MMGs" adds blades, not machine guns.
            return option[4..].Split(" to ")[0];
        }

        // "If armed with a ..." names a weapon it may not have, "Remove ..." one it loses, and "Additional ..." is about models.
        return option.StartsWith("If ", StringComparison.OrdinalIgnoreCase) || option.StartsWith("Remove ", StringComparison.OrdinalIgnoreCase)
            || option.Contains("Additional", StringComparison.OrdinalIgnoreCase)
            ? null
            : option;
    }

    /// <summary>The line says there is more than one of the weapon on the mount, so its Shots are for each.</summary>
    public static bool Several(string line) => Many().IsMatch(line);

    /// <summary>The names a chart type can go by in an army list.</summary>
    public static IReadOnlyList<string> NamesOf(string type)
    {
        var names = new List<string> { type };
        names.AddRange(Aliases.GetValueOrDefault(type, []));

        // "Panzerfaust / RPG-1" is one row for several weapons.
        foreach (var part in type.Split(" / "))
        {
            names.Add(part);
            if (Bracketed().Match(part) is { Success: true } match)
            {
                var (name, inside) = (match.Groups[1].Value, match.Groups[2].Value);
                names.Add(name);
                if (inside.All(char.IsUpper))
                {
                    // "Submachine Gun (SMG)".
                    names.Add(inside);
                }
                else if (inside.All(char.IsLetter))
                {
                    // "Flamethrower (Infantry)" is an Infantry Flamethrower in the lists.
                    names.Add($"{inside} {name}");
                }
            }
        }

        return names.SelectMany(n => new[] { n, Regex.Replace(n, @"\bAT\b", "Anti-tank") }).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    [GeneratedRegex(@"\b(Light|Medium|Heavy|Super-heavy|Dual-barrelled)\s+$", RegexOptions.IgnoreCase)]
    private static partial Regex Size();

    [GeneratedRegex(@"^s?\s*\(Vehicle\)", RegexOptions.IgnoreCase)]
    private static partial Regex VehicleVersion();

    [GeneratedRegex(@"\b(?:replace|upgrade)\b.*?\bwith\b\s+(.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex Replacement();

    [GeneratedRegex(@"\b(Twin|Two)\b|^\s*[2-9]\s*x\b", RegexOptions.IgnoreCase)]
    private static partial Regex Many();

    [GeneratedRegex(@"^(.+?) \((.+)\)$")]
    private static partial Regex Bracketed();
}
