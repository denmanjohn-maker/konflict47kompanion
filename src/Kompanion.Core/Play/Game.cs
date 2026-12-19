using Kompanion.Core.Catalog;
using Kompanion.Core.Forces;

namespace Kompanion.Core.Play;

public enum Order
{
    Fire,
    Advance,
    Run,
    Ambush,
    Rally,
    Down,
}

public enum RiftDie
{
    Active,
    Surging,
    Exhausted,

    /// <summary>Back in the Dice Bag, so not with the unit.</summary>
    InBag,
}

/// <summary>A game: the player's own side, and their opponent's once it has been added. It names units by id, so it holds no army list data itself.</summary>
/// <param name="ArmyListId">The player's own army.</param>
/// <param name="Units">The player's own units.</param>
/// <param name="Opponent">Null when only one side is tracked, as in every game saved before there were two.</param>
public record Game(string ArmyListId, int Turn, IReadOnlyList<GameUnit> Units, Side? Opponent = null)
{
    public const int LastTurn = 7;

    public static Game New(string armyListId) => new(armyListId, 1, []);

    public IEnumerable<GameUnit> InPlay => Units.Where(u => !u.Destroyed);

    public int StillToAct => InPlay.Count(u => u.Order is null);

    /// <summary>Both sides' units.</summary>
    public IEnumerable<GameUnit> Everyone => Opponent is null ? Units : Units.Concat(Opponent.Units);

    /// <summary>The army of the side a unit is on, or null when it is in neither.</summary>
    public string? ArmyOf(Guid id) =>
        Units.Any(u => u.Id == id) ? ArmyListId : Opponent?.Units.Any(u => u.Id == id) == true ? Opponent.ArmyListId : null;

    /// <param name="gear">The options it was bought with.</param>
    /// <param name="models">How many models it starts with, when that is more or fewer than its entry gives it.</param>
    public Game Add(Unit unit, string quality, IReadOnlyList<string>? gear = null, int? models = null) =>
        this with { Units = Side.Added(Units, unit, quality, gear, models) };

    /// <summary>Starts tracking the opponent, or changes their army, which empties their side.</summary>
    public Game Against(string armyListId) => Opponent?.ArmyListId == armyListId ? this : this with { Opponent = new Side(armyListId, []) };

    /// <summary>Adds a unit to the opponent's side. Nothing happens until <see cref="Against"/> has named their army.</summary>
    public Game AddOpposing(Unit unit, string quality, int? models = null) =>
        Opponent is null ? this : this with { Opponent = Opponent with { Units = Side.Added(Opponent.Units, unit, quality, null, models) } };

    public Game Remove(Guid id) => OnBoth(units => units.Where(u => u.Id != id).ToList());

    public Game Change(Guid id, Func<GameUnit, GameUnit> change) => OnBoth(units => units.Select(u => u.Id == id ? change(u) : u).ToList());

    /// <summary>Gives a starting size to units from games saved before models were counted.</summary>
    /// <param name="army">The army list id that <paramref name="units"/> belong to: only that side is counted.</param>
    public Game CountModels(string army, IReadOnlyDictionary<string, Unit> units)
    {
        IReadOnlyList<GameUnit> Count(IReadOnlyList<GameUnit> side) =>
            side.Select(u => u.Models == 0 && units.TryGetValue(u.UnitId, out var unit) ? u with { Models = EntryCalculator.StartingModels(unit) } : u).ToList();

        return this with
        {
            Units = ArmyListId == army ? Count(Units) : Units,
            Opponent = Opponent?.ArmyListId == army ? Opponent with { Units = Count(Opponent.Units) } : Opponent,
        };
    }

    /// <summary>Starts the next turn. A unit that stays Down loses all its Pin Markers (rulebook, page 55).</summary>
    /// <param name="keeping">Units on Ambush or Down, on either side, whose order stays for the next turn.</param>
    public Game EndTurn(IReadOnlySet<Guid> keeping) =>
        OnBoth(units => units.Select(u => u.MayKeepOrder && keeping.Contains(u.Id) ? u.KeepOrder() : u with { Order = null }).ToList())
            with { Turn = Math.Min(Turn + 1, LastTurn) };

    /// <summary>What each side lost, in a sentence each, for the game log. Null when nobody lost anything.</summary>
    public string? Losses()
    {
        static string? Of(string whose, IReadOnlyList<GameUnit>? units)
        {
            if (units is not { Count: > 0 })
            {
                return null;
            }

            var destroyed = units.Count(u => u.Destroyed);
            var others = units.Where(u => !u.Destroyed).Sum(u => u.Lost);
            return destroyed + others == 0
                ? null
                : $"{whose}: {destroyed} of {units.Count} units destroyed" + (others > 0 ? $", {others} more {(others == 1 ? "model" : "models")} lost." : ".");
        }

        string?[] lines = [Of("Mine", Units), Of("Theirs", Opponent?.Units)];
        return lines.OfType<string>().ToList() is { Count: > 0 } said ? string.Join(" ", said) : null;
    }

    private Game OnBoth(Func<IReadOnlyList<GameUnit>, IReadOnlyList<GameUnit>> change) =>
        this with { Units = change(Units), Opponent = Opponent is null ? null : Opponent with { Units = change(Opponent.Units) } };
}

/// <summary>The opponent's army and units.</summary>
public record Side(string ArmyListId, IReadOnlyList<GameUnit> Units)
{
    public IEnumerable<GameUnit> InPlay => Units.Where(u => !u.Destroyed);

    public int StillToAct => InPlay.Count(u => u.Order is null);

    internal static IReadOnlyList<GameUnit> Added(IReadOnlyList<GameUnit> units, Unit unit, string quality, IReadOnlyList<string>? gear, int? models)
    {
        var number = units.Where(u => u.UnitId == unit.Id).Select(u => u.Number).DefaultIfEmpty(0).Max() + 1;
        // Rift units start the game with their dice set to Active, and a point of Rift Mastery brings one more.
        var dice = Enumerable.Repeat(RiftDie.Active, (unit.Rift?.Dice ?? 0) + (gear?.Count(g => g == "Rift Mastery") ?? 0)).ToList();
        return [.. units, new GameUnit(Guid.NewGuid(), unit.Id, number, quality, null, 0, dice, false, gear, models ?? EntryCalculator.StartingModels(unit))];
    }
}

/// <param name="Number">Tells apart several of the same unit.</param>
/// <param name="Gear">The options it was bought with, in the army list's words. Null when the player added the unit by hand.</param>
/// <param name="Models">How many models it started with. 0 in a game saved before models were counted.</param>
/// <param name="Lost">How many of those are casualties.</param>
public record GameUnit(
    Guid Id, string UnitId, int Number, string Quality, Order? Order, int Pins, IReadOnlyList<RiftDie> RiftDice, bool Destroyed,
    IReadOnlyList<string>? Gear = null, int Models = 0, int Lost = 0)
{
    /// <summary>The most models a unit can have in a game.</summary>
    public const int MaxModels = 100;

    public int Remaining => Math.Max(0, Models - Lost);

    /// <summary>Changes how many models it started with, for a squad bought larger than its entry. Casualties stay as they are.</summary>
    public GameUnit WithModels(int models)
    {
        var size = Math.Clamp(models, 1, MaxModels);
        return this with { Models = size, Lost = Math.Min(Lost, Destroyed ? size : size - 1) };
    }

    /// <summary>Sets how many models are casualties. Losing the last one destroys the unit.</summary>
    public GameUnit WithLost(int lost)
    {
        var counted = Math.Clamp(lost, 0, Models);
        return this with { Lost = counted, Destroyed = Destroyed || (Models > 0 && counted == Models) };
    }

    /// <summary>Puts a destroyed unit back in play, with one model if it had lost them all.</summary>
    public GameUnit Restore() => this with { Destroyed = false, Lost = Models > 0 ? Math.Min(Lost, Models - 1) : Lost };

    public bool MayKeepOrder => !Destroyed && Order is Play.Order.Ambush or Play.Order.Down;

    /// <summary>Staying Down is how a pinned unit recovers without an Order Test. Staying on Ambush changes nothing.</summary>
    public GameUnit KeepOrder() => Order == Play.Order.Down ? WithPins(0) : this;

    public GameUnit WithPins(int pins) => this with { Pins = Math.Max(0, pins) };

    /// <summary>Gives an order to a unit that needed no Order Test.</summary>
    public GameUnit Give(Order order) => this with { Order = order };

    /// <summary>Passing removes one Pin Marker, or all of them for a Rally. Failing sends the unit Down.</summary>
    public GameUnit Test(Order order, bool passed) => passed
        ? Give(order).WithPins(order == Play.Order.Rally ? 0 : Pins - 1)
        : Give(Play.Order.Down);

    public GameUnit SetDie(int index, RiftDie face) => this with { RiftDice = RiftDice.Select((d, i) => i == index ? face : d).ToList() };
}
