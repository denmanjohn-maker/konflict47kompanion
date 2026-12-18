using Kompanion.Core.Catalog;
using Kompanion.Core.Forces;
using Kompanion.Core.Play;
using Kompanion.Core.Reminders;

namespace Kompanion.Tests;

/// <summary>Invented units whose options are worded like the real ones.</summary>
public class ForceTests
{
    private static UnitOption Option(string text, int cost, int? limit = null, string? per = "squad", string? note = null, bool perModel = true) =>
        new(text, note, [new OptionCost(null, cost, false)], perModel, limit is null ? null : new OptionLimit(limit.Value, per));

    private static Unit Unit(string? composition, UnitOption[] options, UnitOption[]? upgrades = null, RiftUnit? rift = null) => new(
        "badgers", "Badgers", 1, "Infantry", null, "Basic Infantry", composition, null, ["Claw"], [], [],
        [new Profile("Inexperienced", 42, "3+", 8), new Profile("Regular", 60, "4+", 9), new Profile("Veteran", 78, "5+", 10)],
        [], null, rift, options, upgrades ?? [], null, null);

    private static readonly UnitOption More = new("Additional Badgers", "No Mixed Quality",
        [new OptionCost("Regular", 10, false), new OptionCost("Veteran", 13, false)], true, new OptionLimit(6, "squad"));

    private static readonly UnitOption Flamer = Option("Replace Claw with Infantry Flamethrower", 30, 1, note: "only if Engineers option taken");

    private static readonly Unit Badgers = Unit("1 NCO and 5 Badgers in Grade 1 Heavy Powered Armour",
        [
            More, Option("Replace Claw with LMG", 15, 2), Flamer,
            new UnitOption("Replace Claw with SMG", null, [new OptionCost(null, 4, false), new OptionCost("if Tough Fighters Squad Upgrade taken", 3, false)], true, new OptionLimit(12, "squad")),
        ],
        [Option("Engineers", 1), Option("Tough Fighters", 1, note: "Veteran squads only")]);

    private static EntryResult Calculate(Unit unit, string quality, params Choice[] choices) =>
        EntryCalculator.Calculate(unit, new ForceEntry(Guid.NewGuid(), unit.Id, quality, choices));

    [Theory]
    [InlineData("1 NCO and 5 Soldiers", 6)]
    [InlineData("1 NCO and 2 Soldiers in Grade 1 Heavy Powered Armour", 3)]
    [InlineData("1 Handler & 3 War Dogs", 4)]
    [InlineData("1 Heroic Sniper (Svetlana) and Assistant (\"Nina\")", 2)]
    [InlineData("2x Soldiers", 2)]
    [InlineData("Roberta Wells", 1)]
    [InlineData(null, 1)]
    public void Counts_starting_models(string? composition, int expected) =>
        Assert.Equal(expected, EntryCalculator.StartingModels(Unit(composition, [])));

    [Fact]
    public void Whole_unit_upgrades_cost_more_as_models_are_added()
    {
        Assert.Equal(60, Calculate(Badgers, "Regular").Points);
        Assert.Equal(66, Calculate(Badgers, "Regular", new Choice("Engineers", 1)).Points);

        // 78 + 4 × 13 + 2 × 15 + 10 models × 1
        var result = Calculate(Badgers, "Veteran", new Choice("Additional Badgers", 4), new Choice("Replace Claw with LMG", 2), new Choice("Engineers", 1));
        Assert.Equal((170, 10), (result.Points, result.Models));
        Assert.Empty(result.Problems);
    }

    [Fact]
    public void A_cost_can_depend_on_an_upgrade()
    {
        Assert.Equal(78 + 3 * 4, Calculate(Badgers, "Veteran", new Choice("Replace Claw with SMG", 3)).Points);
        Assert.Equal(78 + 3 * 3 + 6, Calculate(Badgers, "Veteran", new Choice("Replace Claw with SMG", 3), new Choice("Tough Fighters", 1)).Points);
    }

    [Fact]
    public void Conditions_are_reported()
    {
        Assert.Contains("Needs Engineers", Assert.Single(Calculate(Badgers, "Regular", new Choice(Flamer.Text, 1)).Problems), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(Calculate(Badgers, "Regular", new Choice(Flamer.Text, 1), new Choice("Engineers", 1)).Problems);
        Assert.Contains("Veteran", Assert.Single(Calculate(Badgers, "Regular", new Choice("Tough Fighters", 1)).Problems));
        Assert.Contains("Inexperienced", Assert.Single(Calculate(Badgers, "Inexperienced", new Choice("Additional Badgers", 1)).Problems));
        Assert.Contains("at most", Assert.Single(Calculate(Badgers, "Regular", new Choice("Additional Badgers", 7)).Problems));
        Assert.Contains("no longer", Assert.Single(Calculate(Badgers, "Regular", new Choice("Bells", 1)).Problems));
    }

    [Fact]
    public void Cannot_replace_more_weapons_than_there_are_models()
    {
        // Six models: each option is within its own limit, but not together.
        var result = Calculate(Badgers, "Regular", new Choice("Replace Claw with SMG", 5), new Choice("Replace Claw with LMG", 2));

        Assert.Equal("Claw: 7 replaced, but it has 6.", Assert.Single(result.Problems));
        Assert.Equal(6, result.Options.Single(o => o.Option.Text == "Replace Claw with SMG").Max);
    }

    [Fact]
    public void Vehicle_options_are_taken_once_unless_they_say_each()
    {
        var walker = Unit(null,
        [
            Option("Replace Hull Gun with Big Gun", 20, perModel: false), Option("Replace Hull Gun with Laser", 30, perModel: false),
            new UnitOption("Add up to 3 Pintle-mounted MMGs", null, [new OptionCost(null, 15, true)], false, null),
            new UnitOption("Replace Arm-mounted HMG with Arm-mounted Bazooka", null, [new OptionCost(null, 5, true)], false, null),
            new UnitOption("Add a Hat or a Cape", null, [new OptionCost("Hat", 1, false), new OptionCost("Cape", 2, false)], false, null),
        ]);

        var result = Calculate(walker, "Regular", new Choice("Add up to 3 Pintle-mounted MMGs", 3), new Choice("Add a Hat or a Cape", 1, "Cape"));
        Assert.Equal((107, 1), (result.Points, result.Models));
        Assert.Equal([1, 1, 3, 2, 1], result.Options.Select(o => o.Max));
        Assert.Contains("choose which", Assert.Single(Calculate(walker, "Regular", new Choice("Add a Hat or a Cape", 1)).Problems));
        Assert.Contains("Hull Gun", Assert.Single(Calculate(walker, "Regular", new Choice("Replace Hull Gun with Big Gun", 1), new Choice("Replace Hull Gun with Laser", 1)).Problems));
    }

    [Fact]
    public void Limits_can_depend_on_extra_models()
    {
        var pack = Unit("1 Handler & 3 War Dogs",
            [Option("Additional Handlers with Pistols", 26, 2), Option("Additional War Dogs", 27, 3, "additional Handler"), Option("Replace Pistol with Rifle", 1, 2, note: "additional soldiers only")]);

        Assert.Equal([2, 0, 0], Calculate(pack, "Regular").Options.Select(o => o.Max));
        var result = Calculate(pack, "Regular", new Choice("Additional Handlers with Pistols", 2), new Choice("Additional War Dogs", 6));
        Assert.Equal((60 + 52 + 162, 12), (result.Points, result.Models));
        Assert.Empty(result.Problems);
    }

    [Fact]
    public void Quality_can_be_required_by_the_option_text()
    {
        var mortar = Unit("3 Soldiers", [Option("If taken as Regular or Veteran, may take a Spotter", 10, perModel: false), Option("Reduce Team Composition to 2 Soldiers", -5, perModel: false)]);

        Assert.NotNull(Calculate(mortar, "Inexperienced").Options[0].Unavailable);
        Assert.Null(Calculate(mortar, "Veteran").Options[0].Unavailable);
        var small = Calculate(mortar, "Regular", new Choice("Reduce Team Composition to 2 Soldiers", 1));
        Assert.Equal((55, 2), (small.Points, small.Models));
    }

    [Fact]
    public void A_force_becomes_a_game_whose_reminders_know_its_options()
    {
        var officer = Unit("1 Officer", [new UnitOption("The Officer may take one", null, [new OptionCost("Guts", 10, false), new OptionCost("Rift Mastery", 15, false)], true, new OptionLimit(1, "Officer"))],
            rift: new RiftUnit(null, 1, null, [], null, null)) with { Id = "officer" };
        var units = new[] { Badgers, officer }.ToDictionary(u => u.Id);
        var force = Force.New("Test", "axis").Add("badgers", "Regular").Add("officer", "Veteran").Add("gone", "Regular");
        force = force.Change(force.Entries[0].Choose(Flamer.Text, 1).Choose("Tough Fighters", 1).Choose("Additional Badgers", 2)).Change(force.Entries[1].Choose("The Officer may take one", 1, "Rift Mastery"));

        var game = force.ToGame(units);

        Assert.Equal(["badgers", "officer"], game.Units.Select(u => u.UnitId));
        Assert.Equal(2, game.Units[1].RiftDice.Count);
        // Six in the entry and two bought.
        Assert.Equal([8, 1], game.Units.Select(u => u.Models));
        var engine = ReminderEngine.Load();
        IEnumerable<string> At(Moment moment, int unit) => engine.Evaluate(new ReminderContext("axis", 1, moment, units[game.Units[unit].UnitId], game.Units[unit])).Select(r => r.Title);
        Assert.Contains("Flamethrower", At(Moment.Fire, 0));
        Assert.Contains("Tough Fighters", At(Moment.CloseQuarters, 0));
        Assert.Contains("Rift Mastery", At(Moment.BeforeOrder, 1));
        Assert.DoesNotContain("Flamethrower", At(Moment.Fire, 1));
    }

    [Fact]
    public void Choosing_none_removes_the_choice_and_copies_are_independent()
    {
        var force = Force.New("Test", "axis").Add("badgers", "Regular");
        var entry = force.Entries[0].Choose("Engineers", 1);
        Assert.Empty(entry.Choose("Engineers", 0).Choices);

        force = force.Change(entry).Duplicate(entry.Id);
        Assert.Equal(2, force.Entries.Select(e => e.Id).Distinct().Count());
        Assert.Equal(1, force.Remove(entry.Id).Entries[0].CountOf("Engineers"));
    }
}
