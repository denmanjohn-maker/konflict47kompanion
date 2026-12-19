using Kompanion.Core.Catalog;
using Kompanion.Core.Play;
using Kompanion.Core.Reminders;

namespace Kompanion.Tests;

/// <summary>Uses the reminders that ship with the app and invented units.</summary>
public class ReminderTests
{
    private static readonly ReminderEngine Engine = ReminderEngine.Load();

    private static Unit Squad(
        string[]? rules = null, RiftUnit? rift = null, string category = "Infantry", string type = "Basic Infantry", HeroStatistics? hero = null,
        string? composition = null) => new(
        "squad", "Squad", 20, category, null, type, composition, null, ["Rifle"], [],
        [new Movement("Whilst Fast", "8\"", "16\""), new Movement("Otherwise", "6\"", "12\"")],
        [new Profile("Inexperienced", 10, "3+", 8), new Profile("Veteran", 20, "5+", 10)],
        (rules ?? []).Select(r => new SpecialRule(r, false)).ToList(), hero, rift, [], [], null, null);

    private static RiftUnit Rift(string? weapon = null, params string[] enhancements) => new(null, 1, weapon, enhancements, "Gain Fast", "Lose Fast");

    private static IReadOnlyList<Reminder> At(
        Moment moment, Unit? unit = null, int pins = 0, RiftDie[]? dice = null, string army = "axis", string quality = "Veteran", int turn = 1,
        int models = 0, int lost = 0) =>
        Engine.Evaluate(new ReminderContext(army, turn, moment, unit,
            unit is null ? null : new GameUnit(Guid.NewGuid(), unit.Id, 1, quality, null, pins, dice ?? [], false, null, models, lost)));

    private static IEnumerable<string> Titles(IEnumerable<Reminder> reminders) => reminders.Select(r => r.Title);

    [Fact]
    public void Content_is_complete_and_sourced()
    {
        Assert.NotEmpty(Engine.Rules);
        Assert.Equal(Engine.Rules.Count, Engine.Rules.Select(r => r.Id).Distinct().Count());
        Assert.All(Engine.Rules, r =>
        {
            Assert.NotEmpty(r.At);
            Assert.False(string.IsNullOrWhiteSpace(r.Title) || string.IsNullOrWhiteSpace(r.Text));
            // Only an army list reminder about a unit can leave the page to the unit.
            Assert.True(r.Source.Page is not null || r is { Source.Doc: SourceDocumentKind.ArmyList, When: not null }, r.Id);
        });
    }

    [Fact]
    public void Pinned_unit_is_told_its_order_test_first()
    {
        var reminders = At(Moment.BeforeOrder, Squad(), pins: 3);

        Assert.Equal("Order Test", reminders[0].Title);
        Assert.Contains("7 or less", reminders[0].Text);
        Assert.Contains("Is an officer close?", Titles(reminders));
        Assert.DoesNotContain("Order Test", Titles(At(Moment.BeforeOrder, Squad())));
    }

    [Theory]
    [InlineData(null, 8, 2, "Veteran")]
    [InlineData(Order.Rally, 10, 2, "Veteran")]
    [InlineData(Order.Run, 5, 3, "Inexperienced")]
    [InlineData(Order.Run, 0, 12, "Veteran")]
    [InlineData(Order.Run, null, 0, "Veteran")]
    // Going Down needs no test (rulebook, page 54).
    [InlineData(Order.Down, null, 3, "Veteran")]
    public void Order_test_target(Order? order, int? expected, int pins, string quality) =>
        Assert.Equal(expected, ReminderEngine.OrderTest(Squad(), new GameUnit(Guid.Empty, "squad", 1, quality, null, pins, [], false), order));

    [Fact]
    public void Resourceful_ignores_pins_in_order_tests() =>
        Assert.Equal(10, ReminderEngine.OrderTest(Squad(["Resourceful"]), new GameUnit(Guid.Empty, "squad", 1, "Veteran", null, 4, [], false), Order.Run));

    [Fact]
    public void Moving_penalty_is_left_out_for_units_that_ignore_it()
    {
        Assert.Contains("Firing on an Advance.", At(Moment.Advance, Squad()).Select(r => r.Text));
        var automaton = At(Moment.Advance, Squad(["Computational Systems"]), army: "british-commonwealth");
        Assert.DoesNotContain("Firing on an Advance.", automaton.Select(r => r.Text));
        Assert.Contains("Computational Systems", Titles(automaton));
    }

    [Fact]
    public void Enhancement_needs_a_die_to_exhaust()
    {
        var fireflies = Squad(rift: Rift(null, "Regroup in Hell!"));

        Assert.Contains("Regroup in Hell!", Titles(At(Moment.Run, fireflies, dice: [RiftDie.Active])));
        Assert.DoesNotContain("Regroup in Hell!", Titles(At(Moment.Run, fireflies, dice: [RiftDie.Exhausted])));
        Assert.Contains("No Rift Die", Titles(At(Moment.BeforeOrder, fireflies, dice: [RiftDie.InBag])));
    }

    [Fact]
    public void Rift_weapon_overload_needs_a_surging_die()
    {
        var gunner = Squad(rift: Rift("1 Tesla Arc Weapon"));

        Assert.DoesNotContain("Tesla Arc overload", Titles(At(Moment.Fire, gunner, dice: [RiftDie.Active])));
        Assert.Contains("Tesla Arc overload", Titles(At(Moment.Fire, gunner, dice: [RiftDie.Surging])));
    }

    [Fact]
    public void Surging_and_exhausted_effects_come_from_the_unit()
    {
        var unit = Squad(rift: Rift());

        Assert.Contains(At(Moment.Fire, unit, dice: [RiftDie.Surging]), r => r is { Title: "Surging", Text: "Gain Fast.", Source: "Army list, page 20" });
        Assert.Contains(At(Moment.Fire, unit, dice: [RiftDie.Exhausted]), r => r is { Title: "Exhausted", Text: "Lose Fast." });
    }

    [Fact]
    public void The_strongest_rift_die_decides()
    {
        var unit = Squad(rift: Rift());

        Assert.DoesNotContain("Exhausted", Titles(At(Moment.Fire, unit, dice: [RiftDie.Exhausted, RiftDie.Active])));
        Assert.DoesNotContain("Exhausted", Titles(At(Moment.Fire, unit, dice: [RiftDie.Exhausted, RiftDie.Surging])));
        Assert.Contains("Surging", Titles(At(Moment.Fire, unit, dice: [RiftDie.Exhausted, RiftDie.Surging])));
        // A die back in the bag is not with the unit.
        Assert.Contains("Exhausted", Titles(At(Moment.Fire, unit, dice: [RiftDie.Exhausted, RiftDie.InBag])));
    }

    [Fact]
    public void Says_how_many_casualties_mean_a_morale_check()
    {
        string? Check(Unit unit, int models, int lost = 0) => At(Moment.UnderFire, unit, models: models, lost: lost).FirstOrDefault(r => r.Title == "Morale Check")?.Text;

        Assert.StartsWith("If it loses 4 or more of its 8 models", Check(Squad(), 8));
        Assert.StartsWith("If it loses 3 or more of its 5 models", Check(Squad(), 8, 3));
        Assert.Contains("10 or less on 2D6, less 1 for each Pin Marker", Check(Squad(), 8));
        Assert.Contains("Its Pin Markers do not count", Check(Squad(["Stubborn"]), 8));
        Assert.Contains("Its Pin Markers do not count", Check(Squad(["Fanatics"]), 8));
        Assert.StartsWith("Its last model", Check(Squad(), 8, 7));
        Assert.Contains(At(Moment.UnderFire, Squad(), models: 8), r => r is { Title: "Morale Check", Source: "Rulebook, page 72", Important: true });

        // Fearless units never test, vehicles take damage results, and an old game does not know the unit's size.
        Assert.Null(Check(Squad(["Fearless"]), 8));
        Assert.Null(Check(Squad(category: "Walkers"), 1));
        Assert.Null(Check(Squad(), 0));
    }

    [Fact]
    public void Rule_names_match_with_a_number_but_not_by_accident()
    {
        Assert.Contains("Deadly", Titles(At(Moment.CloseQuarters, Squad(["Deadly (3)"]))));
        Assert.DoesNotContain("Deadly", Titles(At(Moment.CloseQuarters, Squad(["Deadlyish"]))));
    }

    [Fact]
    public void Army_rules_only_appear_for_their_army()
    {
        Assert.Contains("Harmonic Resonance", Titles(At(Moment.TurnStart, army: "soviet")));
        Assert.DoesNotContain("Harmonic Resonance", Titles(At(Moment.TurnStart)));
        Assert.Contains("Our Salvation", Titles(At(Moment.TurnEnd)));
    }

    [Fact]
    public void Turn_six_asks_whether_the_game_ends()
    {
        Assert.Contains("Does the game end?", Titles(At(Moment.TurnEnd, turn: 6)));
        Assert.DoesNotContain("Does the game end?", Titles(At(Moment.TurnEnd, turn: 5)));
    }

    [Fact]
    public void Names_rules_it_cannot_explain() =>
        Assert.Equal(["Made Up"], Engine.NotCovered(Squad(["Made Up", "Flight", "Deadly (2)"])));

    [Theory]
    [InlineData("Engineers"), InlineData("Fanatics"), InlineData("Fast"), InlineData("Fieldcraft"), InlineData("Green"), InlineData("Horror")]
    [InlineData("Infiltrator"), InlineData("Large"), InlineData("Shirkers"), InlineData("Sniper"), InlineData("Stubborn"), InlineData("Tank Hunters")]
    [InlineData("Wide Formation"), InlineData("Medic"), InlineData("Gun Shield"), InlineData("Flak"), InlineData("Amphibious")]
    [InlineData("Armoured All Round"), InlineData("Command Vehicle"), InlineData("Medical Vehicle"), InlineData("Multi-Legged"), InlineData("Open-topped")]
    [InlineData("Reinforced Front Armour"), InlineData("Single-crew Walker"), InlineData("Slow"), InlineData("Turn on the Spot"), InlineData("Two-legged")]
    public void Explains_the_rulebook_s_special_rules(string rule) =>
        Assert.Empty(Engine.NotCovered(Squad([rule])));

    [Fact]
    public void Fast_depends_on_what_the_unit_is()
    {
        Assert.Contains(At(Moment.Run, Squad(["Fast"])), r => r is { Title: "Fast", Source: "Rulebook, page 103" } && r.Text.Contains("16\""));
        Assert.Contains(At(Moment.Run, Squad(["Fast"], category: "Walkers")), r => r.Title == "Fast" && r.Text.Contains("24\""));
    }

    [Fact]
    public void A_medic_is_not_asked_whether_a_medic_is_close()
    {
        Assert.Contains("Is a Medic close?", Titles(At(Moment.UnderFire, Squad())));
        Assert.DoesNotContain("Is a Medic close?", Titles(At(Moment.UnderFire, Squad(["Medic"]))));
        Assert.DoesNotContain("Is a Medic close?", Titles(At(Moment.UnderFire, Squad(category: "Vehicles"))));
    }

    [Fact]
    public void A_medic_cannot_help_rift_units_or_powered_armour()
    {
        Assert.DoesNotContain("Is a Medic close?", Titles(At(Moment.UnderFire, Squad(composition: "1 NCO and 2 Soldiers in Grade 2 Powered Armour"))));
        Assert.DoesNotContain("Is a Medic close?", Titles(At(Moment.UnderFire, Squad(rift: Rift()))));
        Assert.Contains("Is a Medic close?", Titles(At(Moment.UnderFire, Squad(["Only Human"], rift: Rift()))));
        Assert.Contains("Is a Medic close?", Titles(At(Moment.UnderFire, Squad(category: "Artillery"))));
    }

    [Fact]
    public void Observers_and_powered_armour_have_rulebook_reminders()
    {
        Assert.Contains("Call it in", Titles(At(Moment.Fire, Squad(type: "Forward Observer"))));
        Assert.Contains("Powered Armour", Titles(At(Moment.UnderFire, Squad(composition: "1 Officer in Grade 1 Heavy Powered Armour"))));
    }
}
