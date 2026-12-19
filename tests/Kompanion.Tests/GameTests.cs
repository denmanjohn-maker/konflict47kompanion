using Kompanion.Core.Catalog;
using Kompanion.Core.Play;

namespace Kompanion.Tests;

public class GameTests
{
    private static readonly Unit Badger = new("badger", "Badger", 3, "Infantry", null, "Beast", null, null, [], [], [], [new Profile("Regular", 5, "4+", 9)], [], null,
        new RiftUnit(null, 2, null, [], null, null), [], [], null, null);

    private static Game With(int units) => Enumerable.Range(0, units).Aggregate(Game.New("beasts"), (game, _) => game.Add(Badger, "Regular"));

    [Fact]
    public void Units_are_numbered_and_start_with_active_rift_dice()
    {
        var game = With(2);

        Assert.Equal([1, 2], game.Units.Select(u => u.Number));
        Assert.Equal([RiftDie.Active, RiftDie.Active], game.Units[0].RiftDice);
        Assert.Equal(2, game.StillToAct);
        Assert.Equal(3, game.Remove(game.Units[0].Id).Add(Badger, "Regular").Units[^1].Number);
    }

    [Theory]
    [InlineData(Order.Run, true, Order.Run, 2)]
    [InlineData(Order.Run, false, Order.Down, 3)]
    [InlineData(Order.Rally, true, Order.Rally, 0)]
    [InlineData(Order.Rally, false, Order.Down, 3)]
    public void Order_test_result(Order order, bool passed, Order expected, int pins)
    {
        var unit = With(1).Units[0].WithPins(3).Test(order, passed);

        Assert.Equal((expected, pins), (unit.Order, unit.Pins));
    }

    [Fact]
    public void Ending_a_turn_returns_orders_except_those_kept()
    {
        var game = With(4);
        var ids = game.Units.Select(u => u.Id).ToList();
        game = game.Change(ids[0], u => u.Give(Order.Ambush)).Change(ids[1], u => u.Give(Order.Down)).Change(ids[2], u => u.Give(Order.Fire)).Change(ids[3], u => u with { Destroyed = true });

        // Fire cannot be kept even if asked for.
        var next = game.EndTurn(new HashSet<Guid> { ids[0], ids[2] });

        Assert.Equal(2, next.Turn);
        Assert.Equal([Order.Ambush, null, null, null], next.Units.Select(u => u.Order));
        Assert.Equal(2, next.StillToAct);
    }

    [Fact]
    public void A_unit_that_stays_down_loses_its_pins_and_no_other_does()
    {
        var game = With(4);
        var ids = game.Units.Select(u => u.Id).ToList();
        game = ids.Aggregate(game, (g, id) => g.Change(id, u => u.WithPins(2)));
        game = game.Change(ids[0], u => u.Give(Order.Down)).Change(ids[1], u => u.Give(Order.Down)).Change(ids[2], u => u.Give(Order.Ambush)).Change(ids[3], u => u.Give(Order.Fire));

        // The second unit is Down too, but its die goes back in the bag.
        var next = game.EndTurn(new HashSet<Guid> { ids[0], ids[2] });

        Assert.Equal([Order.Down, null, Order.Ambush, null], next.Units.Select(u => u.Order));
        Assert.Equal([0, 2, 2, 2], next.Units.Select(u => u.Pins));
    }

    [Fact]
    public void Losing_the_last_model_destroys_the_unit()
    {
        var pack = Badger with { Composition = "1 Leader and 2 Badgers" };
        var unit = Game.New("beasts").Add(pack, "Regular").Units[0];
        Assert.Equal((3, 3), (unit.Models, unit.Remaining));

        var hurt = unit.WithLost(2);
        Assert.Equal((1, false), (hurt.Remaining, hurt.Destroyed));
        Assert.Equal(3, hurt.WithLost(-1).Remaining);

        var gone = hurt.WithLost(9);
        Assert.Equal((0, true), (gone.Remaining, gone.Destroyed));
        Assert.Equal((1, false), (gone.Restore().Remaining, gone.Restore().Destroyed));
        // Marked destroyed by hand, with models left: they are all still there when it returns.
        Assert.Equal(3, (unit with { Destroyed = true }).Restore().Remaining);
    }

    [Fact]
    public void A_squad_bought_larger_can_be_given_its_real_size()
    {
        var unit = Game.New("beasts").Add(Badger with { Composition = "1 Leader and 2 Badgers" }, "Regular").Units[0];

        Assert.Equal((8, 8), (unit.WithModels(8).Models, unit.WithModels(8).Remaining));
        Assert.Equal((6, 5), (unit.WithModels(8).WithLost(3).WithModels(6).Models, unit.WithModels(8).WithLost(5).WithModels(6).Lost));
        // It never drops to nothing while the unit is in play, and has a ceiling.
        Assert.Equal((1, false), (unit.WithLost(2).WithModels(0).Remaining, unit.WithLost(2).WithModels(0).Destroyed));
        Assert.Equal(GameUnit.MaxModels, unit.WithModels(1000).Models);
    }

    [Fact]
    public void Units_added_by_hand_can_be_given_a_size_and_old_games_get_one()
    {
        var pack = Badger with { Composition = "1 Leader and 2 Badgers" };
        Assert.Equal(7, Game.New("beasts").Add(pack, "Regular", models: 7).Units[0].Models);

        var old = Game.New("beasts") with { Units = [new GameUnit(Guid.NewGuid(), "badger", 1, "Regular", null, 0, [], false), new GameUnit(Guid.NewGuid(), "gone", 1, "Regular", null, 0, [], false)] };
        Assert.Equal([3, 0], old.CountModels("beasts", new Dictionary<string, Unit> { ["badger"] = pack }).Units.Select(u => u.Models));
    }

    [Fact]
    public void The_opponent_s_side_is_tracked_alongside_your_own()
    {
        // Adding their units means nothing until their army is named.
        Assert.Null(With(1).AddOpposing(Badger, "Regular").Opponent);

        var game = With(2).Against("beasts").AddOpposing(Badger, "Regular").AddOpposing(Badger, "Regular");
        var mine = game.Units[0].Id;
        var theirs = game.Opponent!.Units.Select(u => u.Id).ToList();

        // Both sides can field the same unit, each with its own numbers.
        Assert.Equal([1, 2], game.Opponent.Units.Select(u => u.Number));
        Assert.Equal((2, 2), (game.StillToAct, game.Opponent.StillToAct));
        Assert.Equal(("beasts", "beasts", null), (game.ArmyOf(mine), game.ArmyOf(theirs[0]), game.ArmyOf(Guid.NewGuid())));

        game = game.Change(theirs[0], u => u.Give(Order.Ambush)).Change(theirs[1], u => u.Give(Order.Run)).Change(mine, u => u.Give(Order.Fire));
        Assert.Equal((1, 0), (game.StillToAct, game.Opponent!.StillToAct));

        var next = game.EndTurn(new HashSet<Guid> { theirs[0] });
        Assert.Equal([Order.Ambush, null], next.Opponent!.Units.Select(u => u.Order));
        Assert.Equal(2, next.StillToAct);

        Assert.Single(next.Remove(theirs[1]).Opponent!.Units);
        Assert.Equal(4, next.Everyone.Count());
        // Naming the same army again keeps their units; another army starts their side again.
        Assert.Equal(2, next.Against("beasts").Opponent!.Units.Count);
        Assert.Empty(next.Against("birds").Opponent!.Units);
    }

    [Fact]
    public void Says_what_each_side_lost()
    {
        var pack = Badger with { Composition = "1 Leader and 2 Badgers" };
        var game = Game.New("beasts").Add(pack, "Regular").Add(pack, "Regular").Against("beasts").AddOpposing(pack, "Regular");
        Assert.Null(game.Losses());

        game = game.Change(game.Units[0].Id, u => u.WithLost(3)).Change(game.Units[1].Id, u => u.WithLost(1));
        Assert.Equal("Mine: 1 of 2 units destroyed, 1 more model lost.", game.Losses());

        game = game.Change(game.Opponent!.Units[0].Id, u => u with { Destroyed = true });
        Assert.Equal("Mine: 1 of 2 units destroyed, 1 more model lost. Theirs: 1 of 1 units destroyed.", game.Losses());
    }

    [Fact]
    public void Pins_never_go_below_zero_and_turns_never_pass_the_last()
    {
        Assert.Equal(0, With(1).Units[0].WithPins(-1).Pins);
        Assert.Equal(Game.LastTurn, (With(1) with { Turn = Game.LastTurn }).EndTurn(new HashSet<Guid>()).Turn);
    }
}
