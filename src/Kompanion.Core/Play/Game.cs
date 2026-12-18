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

/// <summary>One player's side of a game. It names units by id, so it holds no army list data itself.</summary>
public record Game(string ArmyListId, int Turn, IReadOnlyList<GameUnit> Units)
{
    public const int LastTurn = 7;

    public static Game New(string armyListId) => new(armyListId, 1, []);

    public IEnumerable<GameUnit> InPlay => Units.Where(u => !u.Destroyed);

    public int StillToAct => InPlay.Count(u => u.Order is null);

    /// <param name="gear">The options it was bought with.</param>
    /// <param name="models">How many models it starts with, when that is more or fewer than its entry gives it.</param>
    public Game Add(Unit unit, string quality, IReadOnlyList<string>? gear = null, int? models = null)
    {
        var number = Units.Where(u => u.UnitId == unit.Id).Select(u => u.Number).DefaultIfEmpty(0).Max() + 1;
        // Rift units start the game with their dice set to Active, and a point of Rift Mastery brings one more.
        var dice = Enumerable.Repeat(RiftDie.Active, (unit.Rift?.Dice ?? 0) + (gear?.Count(g => g == "Rift Mastery") ?? 0)).ToList();
        return this with { Units = [.. Units, new GameUnit(Guid.NewGuid(), unit.Id, number, quality, null, 0, dice, false, gear, models ?? EntryCalculator.StartingModels(unit))] };
    }

    public Game Remove(Guid id) => this with { Units = Units.Where(u => u.Id != id).ToList() };

    public Game Change(Guid id, Func<GameUnit, GameUnit> change) =>
        this with { Units = Units.Select(u => u.Id == id ? change(u) : u).ToList() };

    /// <summary>Gives a starting size to units from games saved before models were counted.</summary>
    public Game CountModels(IReadOnlyDictionary<string, Unit> units) => this with
    {
        Units = Units.Select(u => u.Models == 0 && units.TryGetValue(u.UnitId, out var unit) ? u with { Models = EntryCalculator.StartingModels(unit) } : u).ToList(),
    };

    /// <param name="keeping">Units on Ambush or Down whose order stays for the next turn.</param>
    public Game EndTurn(IReadOnlySet<Guid> keeping) => this with
    {
        Turn = Math.Min(Turn + 1, LastTurn),
        Units = Units.Select(u => u.MayKeepOrder && keeping.Contains(u.Id) ? u : u with { Order = null }).ToList(),
    };
}

/// <param name="Number">Tells apart several of the same unit.</param>
/// <param name="Gear">The options it was bought with, in the army list's words. Null when the player added the unit by hand.</param>
/// <param name="Models">How many models it started with. 0 in a game saved before models were counted.</param>
/// <param name="Lost">How many of those are casualties.</param>
public record GameUnit(
    Guid Id, string UnitId, int Number, string Quality, Order? Order, int Pins, IReadOnlyList<RiftDie> RiftDice, bool Destroyed,
    IReadOnlyList<string>? Gear = null, int Models = 0, int Lost = 0)
{
    public int Remaining => Math.Max(0, Models - Lost);

    /// <summary>Sets how many models are casualties. Losing the last one destroys the unit.</summary>
    public GameUnit WithLost(int lost)
    {
        var counted = Math.Clamp(lost, 0, Models);
        return this with { Lost = counted, Destroyed = Destroyed || (Models > 0 && counted == Models) };
    }

    /// <summary>Puts a destroyed unit back in play, with one model if it had lost them all.</summary>
    public GameUnit Restore() => this with { Destroyed = false, Lost = Models > 0 ? Math.Min(Lost, Models - 1) : Lost };

    public bool MayKeepOrder => !Destroyed && Order is Play.Order.Ambush or Play.Order.Down;

    public GameUnit WithPins(int pins) => this with { Pins = Math.Max(0, pins) };

    /// <summary>Gives an order to a unit that needed no Order Test.</summary>
    public GameUnit Give(Order order) => this with { Order = order };

    /// <summary>Passing removes one Pin Marker, or all of them for a Rally. Failing sends the unit Down.</summary>
    public GameUnit Test(Order order, bool passed) => passed
        ? Give(order).WithPins(order == Play.Order.Rally ? 0 : Pins - 1)
        : Give(Play.Order.Down);

    public GameUnit SetDie(int index, RiftDie face) => this with { RiftDice = RiftDice.Select((d, i) => i == index ? face : d).ToList() };
}
