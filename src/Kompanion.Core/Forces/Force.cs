using Kompanion.Core.Catalog;
using Kompanion.Core.Play;

namespace Kompanion.Core.Forces;

/// <summary>
/// A player's own army list. Called a force in code, because <see cref="ArmyList"/> is the official document it is built from.
/// It refers to units and options by id and text, so it holds no prices: those always come from the current army list.
/// </summary>
public record Force(Guid Id, string Name, string ArmyListId, int PointsLimit, IReadOnlyList<ForceEntry> Entries)
{
    public const int DefaultPointsLimit = 1000;

    public static Force New(string name, string armyListId) => new(Guid.CreateVersion7(), name, armyListId, DefaultPointsLimit, []);

    public Force Add(string unitId, string quality) =>
        this with { Entries = [.. Entries, new ForceEntry(Guid.NewGuid(), unitId, quality, [])] };

    public Force Change(ForceEntry entry) => this with { Entries = Entries.Select(e => e.Id == entry.Id ? entry : e).ToList() };

    public Force Remove(Guid entryId) => this with { Entries = Entries.Where(e => e.Id != entryId).ToList() };

    /// <summary>Puts a copy of an entry right after it.</summary>
    public Force Duplicate(Guid entryId) => this with
    {
        Entries = Entries.SelectMany(e => e.Id == entryId ? [e, e with { Id = Guid.NewGuid() }] : new[] { e }).ToList(),
    };

    /// <summary>Starts a game with these units. Entries for units that the army list no longer has are left out.</summary>
    public Game ToGame(IReadOnlyDictionary<string, Unit> units) =>
        Entries.Where(e => units.ContainsKey(e.UnitId)).Aggregate(Game.New(ArmyListId), (game, entry) =>
            game.Add(units[entry.UnitId], entry.Quality, entry.Choices.Where(c => c.Count > 0).Select(c => c.Variant ?? c.Option).ToList(),
                EntryCalculator.Calculate(units[entry.UnitId], entry).Models));
}

public record ForceEntry(Guid Id, string UnitId, string Quality, IReadOnlyList<Choice> Choices)
{
    public int CountOf(string option) => Choices.FirstOrDefault(c => c.Option == option)?.Count ?? 0;

    public ForceEntry Choose(string option, int count, string? variant = null) => this with
    {
        Choices = count <= 0
            ? Choices.Where(c => c.Option != option).ToList()
            : [.. Choices.Where(c => c.Option != option), new Choice(option, count, variant)],
    };
}

/// <param name="Option">The option's text in the army list.</param>
/// <param name="Variant">Which one, for an option that offers alternatives, such as Guts or Luck.</param>
public record Choice(string Option, int Count, string? Variant = null);
