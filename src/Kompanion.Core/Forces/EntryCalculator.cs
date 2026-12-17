using System.Text.RegularExpressions;
using Kompanion.Core.Catalog;

namespace Kompanion.Core.Forces;

/// <param name="Models">How many models are in the unit, or 1 for a vehicle.</param>
/// <param name="Options">Every option of the unit, chosen or not.</param>
public record EntryResult(int Points, int Models, IReadOnlyList<OptionResult> Options, IReadOnlyList<string> Problems);

/// <param name="WholeUnit">It applies to every model or to none.</param>
/// <param name="Max">The most that can be taken as the unit stands. 1 means it is simply taken or not.</param>
/// <param name="Cost">For one, or for the whole unit if it applies to that. Null until a variant is picked.</param>
/// <param name="Variants">The alternatives to pick from, if it has any, with their costs.</param>
/// <param name="Unavailable">Why it cannot be taken now.</param>
public record OptionResult(
    UnitOption Option, bool WholeUnit, int Count, int Max, int? Cost, IReadOnlyList<OptionCost> Variants, string? Variant, string? Unavailable);

/// <summary>
/// Works out what a unit costs with its options, and what is wrong with it. The conditions come from the wording of the
/// army lists, which is regular; a condition it does not recognise is still shown to the player in the option's own text.
/// </summary>
public static partial class EntryCalculator
{
    private static readonly string[] Qualities = ["Inexperienced", "Regular", "Veteran"];

    public static EntryResult Calculate(Unit unit, ForceEntry entry)
    {
        var problems = new List<string>();
        var starting = StartingModels(unit);
        var added = unit.Options.Where(AddsModels).Sum(o => entry.CountOf(o.Text));
        var reduced = unit.Options.Where(o => entry.CountOf(o.Text) > 0).Select(o => ReduceTo().Match(o.Text)).FirstOrDefault(m => m.Success);
        var models = reduced is null ? starting + added : int.Parse(reduced.Groups[1].Value);

        var options = unit.Options.Select(o => Evaluate(unit, entry, o, false, starting, models))
            .Concat(unit.Upgrades.Select(o => Evaluate(unit, entry, o, true, starting, models)))
            .ToList();

        var profile = unit.Profiles.FirstOrDefault(p => p.Quality == entry.Quality);
        if (profile is null)
        {
            problems.Add($"It cannot be {entry.Quality}.");
        }

        foreach (var option in options.Where(o => o.Count > 0))
        {
            if (option.Unavailable is not null)
            {
                problems.Add($"{option.Option.Text}: {LowerFirst(option.Unavailable)}");
            }
            else if (option.Count > option.Max)
            {
                problems.Add($"{option.Option.Text}: {option.Max} at most.");
            }
            else if (option.Cost is null)
            {
                problems.Add($"{option.Option.Text}: choose which.");
            }
        }

        foreach (var missing in entry.Choices.Where(c => options.All(o => o.Option.Text != c.Option)))
        {
            problems.Add($"{missing.Option}: no longer in the army list.");
        }

        problems.AddRange(TooManySwaps(options, models));

        return new EntryResult((profile?.Points ?? 0) + options.Sum(o => o.Count * (o.Cost ?? 0)), models, options, problems);
    }

    private static OptionResult Evaluate(Unit unit, ForceEntry entry, UnitOption option, bool isUpgrade, int starting, int models)
    {
        var choice = entry.Choices.FirstOrDefault(c => c.Option == option.Text);
        var wholeUnit = isUpgrade && option.PerModel;

        string? unavailable = null;
        if (AllowedQualities(option) is { } allowed && !allowed.Contains(entry.Quality))
        {
            unavailable = $"Only for {string.Join(" or ", allowed)}.";
        }
        else if (option.Note is not null && OnlyIfOption().Match(option.Note) is { Success: true } needed && entry.CountOf(needed.Groups[1].Value) == 0)
        {
            unavailable = $"Needs {needed.Groups[1].Value}.";
        }

        OptionCost? cost;
        IReadOnlyList<OptionCost> variants = [];
        if (option.Costs.Any(c => Qualities.Contains(c.For)))
        {
            cost = option.Costs.FirstOrDefault(c => c.For == entry.Quality);
            if (cost is null)
            {
                unavailable ??= $"Not for {entry.Quality}.";
            }
        }
        else if (option.Costs.FirstOrDefault(c => c.For is not null && IfUpgrade().IsMatch(c.For)) is { } conditional)
        {
            cost = entry.CountOf(IfUpgrade().Match(conditional.For!).Groups[1].Value) > 0 ? conditional : option.Costs.First(c => c.For is null);
        }
        else if (option.Costs.Count > 1)
        {
            variants = option.Costs;
            cost = option.Costs.FirstOrDefault(c => c.For == choice?.Variant);
        }
        else
        {
            cost = option.Costs.SingleOrDefault();
        }

        var max = isUpgrade ? 1 : MaxOf(unit, entry, option, starting, models);
        if (max == 0)
        {
            unavailable ??= "Add more models first.";
        }

        return new OptionResult(option, wholeUnit, choice?.Count ?? 0, max, cost?.Points * (wholeUnit ? models : 1), variants, choice?.Variant, unavailable);
    }

    private static int MaxOf(Unit unit, ForceEntry entry, UnitOption option, int starting, int models)
    {
        if (option.Limit is not { } limit)
        {
            // "+5 each" says how many only in its wording. The one that does not is for a walker's two arms.
            return option.Costs.Any(c => c.Each) ? UpTo().Match(option.Text) is { Success: true } upTo ? int.Parse(upTo.Groups[1].Value) : 2 : 1;
        }

        if (limit.Per?.StartsWith("additional ") == true)
        {
            var who = limit.Per["additional ".Length..];
            return limit.Count * unit.Options.Where(o => o.Text.StartsWith($"Additional {who}")).Sum(o => entry.CountOf(o.Text));
        }

        if (AddsModels(option))
        {
            return limit.Count;
        }

        var carriers = option.Note == "additional soldiers only" || option.Text.StartsWith("Accompanying ") ? models - starting : models;
        return Math.Min(limit.Count, carriers);
    }

    /// <summary>Two options can each be within their limit but together replace more weapons than the unit has.</summary>
    private static IEnumerable<string> TooManySwaps(List<OptionResult> options, int models) =>
        options.Where(o => o.Count > 0 && !o.WholeUnit)
            .SelectMany(o => ReplacedWeapons(o.Option).Select(weapon => (Weapon: weapon, Result: o)))
            .GroupBy(s => s.Weapon, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Weapon: g.Key, Count: g.Sum(s => s.Result.Count), Available: g.Max(s => s.Result.Option.Limit is null ? s.Result.Max : models)))
            .Where(g => g.Count > g.Available)
            .Select(g => $"{g.Weapon}: {g.Count} replaced, but it has {g.Available}.");

    private static IEnumerable<string> ReplacedWeapons(UnitOption option) =>
        Replaces().Match(option.Text) is { Success: true } match ? match.Groups[1].Value.Split(" and ") : [];

    public static int StartingModels(Unit unit)
    {
        if (unit.Composition is null)
        {
            return 1;
        }

        // Only numbers that start a part count: "2 Soldiers in Grade 1 Heavy Powered Armour" is two models.
        var parts = Parts().Split(unit.Composition);
        return parts.Sum(part => LeadingNumber().Match(part) is { Success: true } number ? int.Parse(number.Value) : 1);
    }

    private static bool AddsModels(UnitOption option) => AddsModelsText().IsMatch(option.Text);

    private static string[]? AllowedQualities(UnitOption option)
    {
        var match = IfTakenAs().Match(option.Text);
        if (!match.Success && option.Note is not null)
        {
            match = SquadsOnly().Match(option.Note);
        }

        return match.Success ? match.Groups[1].Value.Split(" or ") : null;
    }

    private static string LowerFirst(string text) => char.ToLowerInvariant(text[0]) + text[1..];

    [GeneratedRegex("^(Additional|May be accompanied by|Accompanied by) ")]
    private static partial Regex AddsModelsText();

    [GeneratedRegex(@"^Reduce Team Composition to (\d+)")]
    private static partial Regex ReduceTo();

    [GeneratedRegex("^If taken as ([^,]+),")]
    private static partial Regex IfTakenAs();

    [GeneratedRegex("^(Inexperienced|Regular|Veteran) squads only$", RegexOptions.IgnoreCase)]
    private static partial Regex SquadsOnly();

    [GeneratedRegex("^only if (.+) option taken$", RegexOptions.IgnoreCase)]
    private static partial Regex OnlyIfOption();

    [GeneratedRegex("^if (.+) Squad Upgrade taken$", RegexOptions.IgnoreCase)]
    private static partial Regex IfUpgrade();

    [GeneratedRegex(@"\bup to (\d+)\b")]
    private static partial Regex UpTo();

    [GeneratedRegex("^Replace (?:both )?(.+?) with ")]
    private static partial Regex Replaces();

    [GeneratedRegex(" and | & ")]
    private static partial Regex Parts();

    [GeneratedRegex(@"^\d+")]
    private static partial Regex LeadingNumber();
}
