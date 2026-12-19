using Kompanion.Core.Catalog;
using Kompanion.Core.Guide;
using Kompanion.Core.Play;
using Kompanion.Core.Reminders;

namespace Kompanion.Tests;

/// <summary>Uses the steps and reminders that ship with the app, and invented units.</summary>
public class GuideTests
{
    private static readonly ReminderEngine Engine = ReminderEngine.Load();
    private static readonly GuideBook Guide = GuideBook.Load(Engine);

    private static Unit Squad(
        string[]? rules = null, string category = "Infantry", RiftUnit? rift = null, string[]? weapons = null, WeaponProfile[]? profiles = null) => new(
        "squad", "Squad", 20, category, null, "Basic Infantry", null, null, weapons ?? ["Rifle"], profiles ?? [],
        [new Movement(null, "6\"", "12\"")],
        [new Profile("Inexperienced", 10, "3+", 8), new Profile("Veteran", 20, "5+", 10)],
        (rules ?? []).Select(r => new SpecialRule(r, false)).ToList(), null, rift, [], [], null, null);

    private static Unit Tank(string category = "Vehicles") => Squad(category: category, weapons: ["1x Turret-mounted Gun", "1x Hull-mounted MMG"]) with
    {
        Profiles = [new Profile("Veteran", 200, "9+", 10)],
    };

    private static GameUnit State(Unit unit, string quality = "Veteran", int pins = 0, Order? order = null, RiftDie[]? dice = null, int models = 0, int lost = 0) =>
        new(Guid.NewGuid(), unit.Id, 1, quality, order, pins, dice ?? [], false, null, models, lost);

    private static IReadOnlyList<GuideStep> Steps(
        Order order, Unit? unit = null, GameUnit? state = null, GuideTarget? target = null, bool sprung = false, string army = "axis")
    {
        unit ??= Squad();
        return Guide.Steps(new GuideContext(army, 1, order, unit, state ?? State(unit), target, sprung));
    }

    private static GuideTarget Target(Unit unit, GameUnit? state = null, string army = "usa") => new(army, unit, state ?? State(unit));

    private static string Point(IEnumerable<GuideStep> steps, string step, string label) =>
        steps.Single(s => s.Id == step).Points.Single(p => p.Label == label).Text;

    [Fact]
    public void Content_is_complete_and_sourced()
    {
        Assert.Equal(Guide.Texts.Count, Guide.Texts.Select(t => t.Id).Distinct().Count());
        Assert.All(Guide.Texts, t =>
        {
            Assert.False(string.IsNullOrWhiteSpace(t.Title) || string.IsNullOrWhiteSpace(t.Short) || string.IsNullOrWhiteSpace(t.Why), t.Id);
            Assert.NotNull(t.Source.Page);
        });
    }

    [Fact]
    public void Every_step_a_reminder_names_exists()
    {
        var known = Guide.Texts.Select(t => t.Id).Append(GuideBook.Itself).ToHashSet();

        Assert.All(Engine.Rules.Where(r => r.Step is not null), r => Assert.Contains(r.Step!, known));
    }

    [Fact]
    public void Fire_goes_through_shooting_in_order() =>
        Assert.Equal(
            ["target", "react", "range", "hit", "damage", "cover", "casualties", "morale"],
            Steps(Order.Fire).Select(s => s.Id));

    [Fact]
    public void What_holds_through_the_whole_order_comes_first()
    {
        var unit = Squad(rift: new RiftUnit(null, 1, null, [], "Gain Fast", "Lose Fast"));
        var steps = Steps(Order.Advance, unit, State(unit, dice: [RiftDie.Surging]));

        Assert.Equal(["also", "move", "target"], steps.Take(3).Select(s => s.Id));
        Assert.Contains("Surging", steps[0].Reminders.Select(r => r.Title));
        Assert.DoesNotContain("Shooting, in order", steps.SelectMany(s => s.Reminders).Select(r => r.Title));
    }

    [Fact]
    public void Advance_moves_first()
    {
        var steps = Steps(Order.Advance);

        Assert.Equal(["move", "target"], steps.Take(2).Select(s => s.Id));
        Assert.Contains(steps[0].Reminders, r => r is { Title: "Move", Text: "6\"" });
        Assert.Empty(Steps(Order.Run));
    }

    [Theory]
    [InlineData(Order.Fire)]
    [InlineData(Order.Advance)]
    public void No_reminder_is_lost_or_shown_twice(Order order)
    {
        var unit = Squad(["Sniper", "Fast", "Heavy", "Killing Mist"], rift: new RiftUnit(null, 1, "1 Tesla Arc Weapon", ["Bon Odori"], "Gain Fast", "Lose Fast"));
        var state = State(unit, "Inexperienced", pins: 2, dice: [RiftDie.Surging]);
        // The guide is the list of steps, so it leaves that one reminder out.
        var flat = Engine.Evaluate(new ReminderContext("axis", 1, Enum.Parse<Moment>(order.ToString()), unit, state))
            .Where(r => r.Title != "Shooting, in order").ToList();

        var shown = Steps(order, unit, state).SelectMany(s => s.Reminders).ToList();

        Assert.Equal(flat.Count, shown.Count);
        Assert.Empty(flat.Except(shown));
    }

    [Fact]
    public void Number_to_hit_comes_from_the_units_state()
    {
        Assert.StartsWith("4+.", Point(Steps(Order.Fire), "hit", "This unit hits on"));
        Assert.StartsWith("5+.", Point(Steps(Order.Advance), "hit", "This unit hits on"));

        var shaken = Squad();
        var worst = Steps(Order.Advance, shaken, State(shaken, "Inexperienced", pins: 1));
        Assert.StartsWith("a 6, then another 6.", Point(worst, "hit", "This unit hits on"));

        var automaton = Squad(["Computational Systems"]);
        Assert.StartsWith("4+.", Point(Steps(Order.Advance, automaton, army: "british-commonwealth"), "hit", "This unit hits on"));

        var raw = Squad(["First Off the Line"]);
        Assert.StartsWith("5+.", Point(Steps(Order.Fire, raw), "hit", "This unit hits on"));
        Assert.EndsWith("Hits on 5+.", Guide.OrderNote("axis", 1, raw, State(raw), Order.Fire));
    }

    [Fact]
    public void Point_blank_is_shown_beside_the_number_not_added_to_it()
    {
        var steps = Steps(Order.Advance);

        Assert.StartsWith("5+", Point(steps, "hit", "This unit hits on"));
        Assert.Equal("3+.", Point(steps, "hit", "At point-blank range"));
        // 4+ with 2 added is 2+, and a 1 always misses.
        Assert.Equal("2+.", Point(Steps(Order.Fire), "hit", "At point-blank range"));
    }

    [Fact]
    public void Nothing_reacts_to_a_sprung_ambush()
    {
        var steps = Steps(Order.Fire, sprung: true);

        Assert.DoesNotContain("react", steps.Select(s => s.Id));
        Assert.Contains(steps.Single(s => s.Id == "target").Points, p => p.Label == "Ambush fire");

        // Its Escape is not offered either.
        var scout = Target(Squad(["Recce"]));
        Assert.Contains("Recce", Steps(Order.Fire, target: scout).SelectMany(s => s.TargetReminders).Select(r => r.Title));
        Assert.DoesNotContain("Recce", Steps(Order.Fire, target: scout, sprung: true).SelectMany(s => s.TargetReminders).Select(r => r.Title));
    }

    [Theory]
    [InlineData(null, "no order yet")]
    [InlineData(Order.Ambush, "ends the ambush")]
    [InlineData(Order.Run, "cannot go Down")]
    public void Target_reaction_depends_on_its_order(Order? order, string expected)
    {
        var enemy = Squad();

        Assert.Contains(expected, Point(Steps(Order.Fire, target: Target(enemy, State(enemy, order: order))), "react", "This target"));
    }

    [Fact]
    public void Target_brings_its_own_numbers_and_rules()
    {
        var enemy = Squad(["Stubborn", "Recce"]);
        var steps = Steps(Order.Fire, target: Target(enemy, State(enemy, order: Order.Down, models: 6, lost: 1)));

        Assert.Equal("5+.", Point(steps, "damage", "Its damage value"));
        Assert.Contains("Add 2", Point(steps, "cover", "It is Down"));
        Assert.Equal("5.", Point(steps, "casualties", "Models left"));
        Assert.Contains("Recce", steps.Single(s => s.Id == "react").TargetReminders.Select(r => r.Title));
        Assert.Contains("Pin Marker", steps.Single(s => s.Id == "hit").TargetReminders.Select(r => r.Title));
        var morale = steps.Single(s => s.Id == "morale").TargetReminders.Select(r => r.Title).ToList();
        Assert.Contains("Morale Check", morale);
        Assert.Contains("Stubborn", morale);
        Assert.All(Steps(Order.Fire), s => Assert.Empty(s.TargetReminders));
    }

    [Fact]
    public void A_vehicle_target_gets_one_step_after_the_hit()
    {
        var steps = Steps(Order.Fire, target: Target(Tank()));

        Assert.Equal(["target", "react", "range", "hit", "vehicle"], steps.Select(s => s.Id));
        Assert.Equal("9+.", Point(steps, "vehicle", "Its damage value"));
        Assert.Contains("Damage results", steps.Single(s => s.Id == "vehicle").TargetReminders.Select(r => r.Title));
        Assert.Contains("cannot go Down", Point(steps, "react", "This target"));
        Assert.Contains("no order yet", Point(Steps(Order.Fire, target: Target(Tank("Walkers"))), "react", "This target"));
    }

    [Fact]
    public void A_vehicle_can_split_its_weapons_unless_it_has_one_crew()
    {
        Assert.Contains(Steps(Order.Fire, Tank()).Single(s => s.Id == "target").Points, p => p.Label == "Several weapons");

        var walker = Tank("Walkers") with { SpecialRules = [new SpecialRule("Single-crew Walker", false)] };
        Assert.DoesNotContain(Steps(Order.Fire, walker).Single(s => s.Id == "target").Points, p => p.Label == "Several weapons");
    }

    [Fact]
    public void Weapons_the_army_list_describes_show_their_numbers()
    {
        var unit = Squad(weapons: ["Rifle", "1x Ray Gun"], profiles: [new WeaponProfile("Ray Gun", "18\"", "2", "+1", "Assault")]);
        var steps = Steps(Order.Fire, unit);

        Assert.Equal("Rifle; 1x Ray Gun.", Point(steps, "target", "Its weapons"));
        Assert.Equal("Range 18\", Shots 2, Pen +1, Assault.", Point(steps, "target", "Ray Gun"));
        Assert.Equal("18\".", Point(steps, "range", "Ray Gun"));
        Assert.Equal("Pen +1.", Point(steps, "damage", "Ray Gun"));
    }

    [Fact]
    public void A_ready_rift_die_is_explained()
    {
        var unit = Squad(rift: new RiftUnit(null, 1, null, [], null, null));

        Assert.Contains(Steps(Order.Fire, unit, State(unit, dice: [RiftDie.Active])).SelectMany(s => s.Points), p => p.Label == "Rift Die");
        Assert.DoesNotContain(Steps(Order.Fire, unit, State(unit, dice: [RiftDie.Exhausted])).SelectMany(s => s.Points), p => p.Label == "Rift Die");
    }

    [Theory]
    [InlineData(Order.Fire, 0, "Shoot without moving. Hits on 4+.")]
    [InlineData(Order.Advance, 0, "Move up to 6\", then shoot. Hits on 5+.")]
    [InlineData(Order.Run, 0, "Move up to 12\". No shooting. The order for an assault.")]
    // One pin: passing the test takes it off, so the shot is not penalised.
    [InlineData(Order.Fire, 1, "Order Test first: 9 or less on 2D6. Shoot without moving. Hits on 4+.")]
    [InlineData(Order.Fire, 3, "Order Test first: 7 or less on 2D6. Shoot without moving. Hits on 5+.")]
    [InlineData(Order.Rally, 3, "Order Test on 10, ignoring its pins. Pass: lose every Pin Marker, and do nothing else.")]
    [InlineData(Order.Down, 3, "No Order Test, and no Pin Marker comes off. Do nothing else. Cover Saves are 2 better, or 5+ in the open.")]
    public void Order_notes_say_what_each_order_does_now(Order order, int pins, string expected)
    {
        var unit = Squad();

        Assert.Equal(expected, Guide.OrderNote("axis", 1, unit, State(unit, pins: pins), order));
    }

    [Fact]
    public void Only_infantry_is_told_it_can_charge_from_ambush()
    {
        Assert.Contains("charge", Guide.OrderNote("axis", 1, Squad(), State(Squad()), Order.Ambush));
        Assert.DoesNotContain("charge", Guide.OrderNote("axis", 1, Tank(), State(Tank()), Order.Ambush));
    }
}
