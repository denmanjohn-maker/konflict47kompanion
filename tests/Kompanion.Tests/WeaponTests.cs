using Kompanion.Core.Catalog;
using Kompanion.Core.Guide;
using Kompanion.Core.Play;
using Kompanion.Core.Reminders;
using Kompanion.Importer;

namespace Kompanion.Tests;

/// <summary>Uses the names of real weapons with invented numbers, laid out like the rulebook's charts. The real numbers are never in the repository.</summary>
public class WeaponTests
{
    private static Weapon Row(string type, string? mode = null, string shots = "9", bool halved = false, string pen = "+9", string rules = "") =>
        new((type + mode).ToLowerInvariant(), "Test Chart", type, mode, "99\"", shots, pen, rules, halved, 300);

    private static readonly IReadOnlyList<Weapon> Chart =
    [
        Row("Rifle"), Row("Pistol"), Row("Assault Rifle"), Row("Anti-tank Rifle"), Row("Submachine Gun (SMG)"),
        Row("Medium Machine Gun (MMG)", shots: "7", halved: true, pen: "–", rules: "Team"), Row("Heavy Machine Gun (HMG)", halved: true),
        Row("Flamethrower (Infantry)"), Row("Flamethrower (Vehicle)"), Row("Light AT Gun"), Row("Super-heavy AT Gun"),
        Row("Panzerschreck / Super Bazooka"), Row("PIAT (Projector, Infantry, Anti-Tank)"), Row("Schienenkanone"),
        Row("Heavy Tesla Rifle", "Charge mode"), Row("Heavy Tesla Rifle", "Pulse mode"), Row("Light Automatic Cannon"),
    ];

    private sealed class PageBuilder(int number)
    {
        private readonly List<ChartWord> words = [];

        public PageBuilder Add(double y, double x, string text, ChartStyle style = ChartStyle.Cell)
        {
            foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                words.Add(new ChartWord(word, x, y, style));
                x += word.Length * 5 + 3;
            }

            return this;
        }

        public PageBuilder Chart(double y, string name) =>
            Add(y, 64, "Weapons Chart – " + name, ChartStyle.Title)
                .Add(y - 24, 64, "Type", ChartStyle.ColumnHead).Add(y - 24, 214, "Range", ChartStyle.ColumnHead).Add(y - 24, 255, "Shots", ChartStyle.ColumnHead)
                .Add(y - 24, 299, "Pen", ChartStyle.ColumnHead).Add(y - 24, 331, "Special Rules", ChartStyle.ColumnHead);

        public PageBuilder Row(double y, string type, string range, string shots, string pen, string rules) =>
            Add(y, 64, type).Add(y, 221, range).Add(y, 265, shots).Add(y, 303, pen).Add(y, 331, rules);

        public ChartPage Build() => new(number, words);
    }

    [Fact]
    public void Chart_rows_are_read_with_their_modes_and_notes()
    {
        var page = new PageBuilder(301)
            .Add(779, 496, "WEAPONS", ChartStyle.Other)
            .Chart(724, "Garden Tools")
            .Row(682, "Spade", "24\"", "1", "–", "–")
            .Row(664, "Hose Reel (HSR)", "6\" (2-8\")", "4*", "+2", "Team, Soaking (1\")")
            // A photo caption beside the rows, and the footnote under them.
            .Add(660, 500, "Axis gardener", ChartStyle.Other)
            .Add(646, 64, "* Shots halved if mounted on a Vehicle", ChartStyle.Other)
            .Chart(600, "Advanced Garden Tools")
            // The type sits a point off the rest of its row, and the second mode has no type.
            .Add(559, 64, "Leaf Blower").Add(558, 157, "– Blow mode").Add(558, 221, "18\"").Add(558, 265, "1").Add(558, 303, "+1").Add(558, 331, "Mode, Team")
            .Add(542, 157, "–").Add(541, 164, "Suck mode").Add(542, 223, "6\"").Add(542, 265, "3").Add(542, 303, "HE").Add(542, 331, "Mode")
            // Special rules on two lines, with the rest of the row between them.
            .Add(505, 331, "Team, Fixed, Rift Weapon;").Add(500, 64, "Lawn Roller").Add(500, 221, "96\"").Add(500, 265, "2").Add(500, 303, "+8").Add(494, 331, "Flattening")
            .Build();

        var result = WeaponChartParser.Parse([page], pageOffset: 1);

        Assert.Empty(result.Warnings);
        Assert.Equal(
            [
                new Weapon("spade", "Garden Tools", "Spade", null, "24\"", "1", "–", "", false, 300),
                new Weapon("hose-reel-hsr", "Garden Tools", "Hose Reel (HSR)", null, "6\" (2-8\")", "4", "+2", "Team, Soaking (1\")", true, 300),
                new Weapon("leaf-blower-blow-mode", "Advanced Garden Tools", "Leaf Blower", "Blow mode", "18\"", "1", "+1", "Mode, Team", false, 300),
                new Weapon("leaf-blower-suck-mode", "Advanced Garden Tools", "Leaf Blower", "Suck mode", "6\"", "3", "HE", "Mode", false, 300),
                new Weapon("lawn-roller", "Advanced Garden Tools", "Lawn Roller", null, "96\"", "2", "+8", "Team, Fixed, Rift Weapon; Flattening", false, 300),
            ],
            result.Weapons);
    }

    [Fact]
    public void What_does_not_fit_a_chart_is_a_warning()
    {
        var missingPen = new PageBuilder(301).Chart(724, "Garden Tools").Row(664, "Rake", "6\"", "1", "–", "–").Add(682, 64, "Spade").Add(682, 221, "24\"").Add(682, 265, "1").Build();
        var twice = new PageBuilder(301).Chart(724, "Garden Tools").Row(682, "Spade", "24\"", "1", "–", "–").Row(664, "Spade", "6\"", "1", "–", "–").Build();
        var stray = new PageBuilder(301).Chart(724, "Garden Tools").Row(682, "Spade", "24\"", "1", "–", "–").Add(600, 64, "Rake").Build();

        Assert.Contains("incomplete", Assert.Single(WeaponChartParser.Parse([missingPen], 1).Warnings));
        Assert.Contains("More than one row", Assert.Single(WeaponChartParser.Parse([twice], 1).Warnings));
        Assert.Contains("'Rake' is not part of any row", Assert.Single(WeaponChartParser.Parse([stray], 1).Warnings));
        Assert.Contains("No Weapons Chart", Assert.Single(WeaponChartParser.Parse([new PageBuilder(5).Add(700, 64, "Prose").Build()], 1).Warnings));
    }

    [Theory]
    [InlineData("Rifle", "Rifle")]
    [InlineData("Team Leader – Rifle & Pistol", "Rifle+Pistol")]
    [InlineData("1 Schwertruppen with Assault Rifle", "Assault Rifle")]
    [InlineData("1x Anti-tank Rifle", "Anti-tank Rifle")]
    [InlineData("SMG", "Submachine Gun (SMG)")]
    [InlineData("1x Forward-facing, Hull-mounted MMG", "Medium Machine Gun (MMG)")]
    [InlineData("2x Forward-facing, Hull-mounted MMGs", "Medium Machine Gun (MMG)")]
    [InlineData("1x Medium Machine Gun", "Medium Machine Gun (MMG)")]
    [InlineData("Team Leader – Infantry Flamethrower", "Flamethrower (Infantry)")]
    [InlineData("1x Vehicle Flamethrower (mounted across both Arms)", "Flamethrower (Vehicle)")]
    [InlineData("1x Light Anti-tank Gun", "Light AT Gun")]
    [InlineData("1 x Turret-mounted Super-heavy Anti-tank Gun and Co-axial MMG", "Super-heavy AT Gun+Medium Machine Gun (MMG)")]
    [InlineData("1x Panzerschreck", "Panzerschreck / Super Bazooka")]
    [InlineData("1x PIAT", "PIAT (Projector, Infantry, Anti-Tank)")]
    [InlineData("1x Turret-mounted Schienenkanone", "Schienenkanone")]
    [InlineData("Turret-mounted Twin Light Automatic Cannons", "Light Automatic Cannon")]
    // A size the chart's name does not have makes it a different weapon.
    [InlineData("1x Turret-mounted Light Schienenkanone", "")]
    [InlineData("Dual-barrelled Schienenkanone", "")]
    [InlineData("Pistol (Vehicle)", "")]
    [InlineData("Flamethrower (Vehicle)", "Flamethrower (Vehicle)")]
    [InlineData("Super Heavy Anti-tank Gun & Co-axial MMG", "Super-heavy AT Gun+Medium Machine Gun (MMG)")]
    [InlineData("Left and Right Arms", "")]
    [InlineData("Teeth and Claws (+2 Pen at Close Quarters)", "")]
    public void Weapons_are_found_in_an_army_lists_words(string line, string expected) =>
        Assert.Equal(expected, string.Join('+', WeaponMatcher.Find(line, Chart).Select(w => w.Type).Distinct()));

    [Fact]
    public void A_weapon_with_modes_gives_a_row_for_each() =>
        Assert.Equal(["Heavy Tesla Rifle, Charge mode", "Heavy Tesla Rifle, Pulse mode"], WeaponMatcher.Find("Heavy Tesla Rifle", Chart).Select(w => w.Name));

    private static readonly GuideBook Guide = GuideBook.Load(ReminderEngine.Load());

    private static IReadOnlyList<GuideStep> Fire(string category, params string[] weapons) => Fire(category, Chart, [], weapons);

    private static IReadOnlyList<GuideStep> Fire(string category, IReadOnlyList<Weapon> chart, WeaponProfile[] profiles, params string[] weapons) =>
        Fire(category, chart, profiles, weapons, null, null);

    private static IReadOnlyList<GuideStep> Fire(
        string category, IReadOnlyList<Weapon> chart, WeaponProfile[] profiles, string[] weapons, string[]? gear, GuideTarget? target)
    {
        var unit = Unit(category, weapons, profiles);
        return Guide.Steps(new GuideContext("axis", 1, Order.Fire, unit, State(gear), target, Weapons: chart));
    }

    private static Unit Unit(string category, string[] weapons, WeaponProfile[]? profiles = null) => new(
        "unit", "Unit", 20, category, null, "Basic", null, null, weapons, profiles ?? [], [], [new Profile("Veteran", 20, "5+", 10)], [], null, null, [], [], null, null);

    private static GameUnit State(string[]? gear = null) => new(Guid.NewGuid(), "unit", 1, "Veteran", null, 0, [], false, gear);

    private static string Point(IEnumerable<GuideStep> steps, string step, string label) =>
        steps.Single(s => s.Id == step).Points.Single(p => p.Label == label).Text;

    [Fact]
    public void The_guide_shows_each_weapons_numbers()
    {
        var steps = Fire("Infantry", "Rifle", "1x Forward-facing MMG", "Heavy Tesla Rifle", "Fists");

        Assert.Equal("Range 99\", Shots 9, Pen +9. Rulebook, page 300.", Point(steps, "target", "Rifle"));
        Assert.Equal("Range 99\", Shots 7, Pen –, Team. Rulebook, page 300.", Point(steps, "target", "1x Forward-facing MMG"));
        Assert.StartsWith("Heavy Tesla Rifle, Charge mode: Range 99\"", Point(steps, "target", "Heavy Tesla Rifle"));
        Assert.Contains("Heavy Tesla Rifle, Pulse mode: Range", Point(steps, "target", "Heavy Tesla Rifle"));
        Assert.Equal("Not in the Weapons Charts: see its page.", Point(steps, "target", "Fists"));
        Assert.Equal("99\".", Point(steps, "range", "Rifle"));
        Assert.Equal("Pen +9.", Point(steps, "damage", "Rifle"));
        // No Pen, so nothing to add to the roll to damage.
        Assert.DoesNotContain(steps.Single(s => s.Id == "damage").Points, p => p.Label == "Medium Machine Gun (MMG)");
    }

    [Fact]
    public void Machine_guns_on_a_vehicle_fire_half_their_shots_unless_the_list_says_otherwise()
    {
        var steps = Fire("Vehicles", "1x Forward-facing, Hull-mounted MMG", "1x Arm mounting Twin HMGs (Arm-mounted HMGs do not halve their Shots value for being mounted on a Vehicle)", "1x Light Anti-tank Gun");

        // Team and Fixed do not apply to a weapon on a vehicle.
        Assert.Equal("Range 99\", Shots 4 (halved on a vehicle), Pen –. Rulebook, page 300.", Point(steps, "target", "1x Forward-facing, Hull-mounted MMG"));
        // Twin guns add their Shots together, so the figure is for one of them.
        Assert.Contains("Shots 9 each,", steps.Single(s => s.Id == "target").Points.Single(p => p.Label.StartsWith("1x Arm mounting")).Text);
        Assert.Contains("Shots 4 (halved on a vehicle) each,", Point(Fire("Vehicles", "2x Forward-facing, Hull-mounted MMGs"), "target", "2x Forward-facing, Hull-mounted MMGs"));
        Assert.Contains("Shots 9,", Point(steps, "target", "1x Light Anti-tank Gun"));
        Assert.Contains("Shots 7,", Point(Fire("Infantry", "1x MMG"), "target", "1x MMG"));
    }

    [Fact]
    public void The_army_lists_own_description_comes_before_the_charts()
    {
        var steps = Fire("Infantry", Chart, [new WeaponProfile("Sniper Rifle", "36\"", "1", "+1", "–")], "Sniper Rifle");

        Assert.DoesNotContain(steps.Single(s => s.Id == "target").Points, p => p.Text.Contains("99\""));
        Assert.Equal("Range 36\", Shots 1, Pen +1.", Point(steps, "target", "Sniper Rifle"));
    }

    [Theory]
    [InlineData("Replace Rifle with SMG", "SMG")]
    [InlineData("The NCO may replace their rifle with an SMG", "an SMG")]
    [InlineData("Add a Pintle-mounted MMG", "a Pintle-mounted MMG")]
    [InlineData("Panzerschreck", "Panzerschreck")]
    [InlineData("Upgrade Rifle with the ability to fire Rifle Grenades", "the ability to fire Rifle Grenades")]
    [InlineData("Add Close Combat Blades to MMGs, gaining +1 Pen at Close Quarters", "Close Combat Blades")]
    [InlineData("Remove the Hull-mounted MMG and gain the Reinforced Front Armour special rule", null)]
    [InlineData("If armed with a Rifle, the NCO may take a Combat Blade", null)]
    [InlineData("Additional Soldiers armed with Rifles", null)]
    public void A_bought_option_names_the_weapon_gained_not_the_one_given_up(string option, string? expected) =>
        Assert.Equal(expected, WeaponMatcher.Gained(option));

    [Fact]
    public void Weapons_bought_as_options_show_their_numbers()
    {
        var steps = Fire("Infantry", Chart, [], ["Rifle"], ["Replace Rifle with SMG", "Guts", "Additional Soldiers armed with Rifles"], null);
        var bought = Assert.Single(steps.Single(s => s.Id == "target").Points, p => p.Label.StartsWith("Bought: "));

        Assert.Equal("Bought: Replace Rifle with SMG", bought.Label);
        Assert.StartsWith("Range 99\", Shots 9,", bought.Text);
        Assert.Equal("99\".", Point(steps, "range", "Submachine Gun (SMG)"));

        // An option does not say whether the mount is spared the halving.
        var walker = Fire("Walkers", Chart, [], ["Left Arm"], ["Add a Pintle-mounted MMG"], null);
        Assert.Contains("Shots 7, or 4 if this mount is halved,", walker.Single(s => s.Id == "target").Points.Single(p => p.Label.StartsWith("Bought: ")).Text);
    }

    [Fact]
    public void A_weapon_named_twice_is_measured_once_and_its_pen_goes_where_the_target_needs_it()
    {
        var tank = new GuideTarget("usa", Unit("Vehicles", []) with { Profiles = [new Profile("Veteran", 200, "9+", 10)] }, State());
        var steps = Fire("Vehicles", Chart, [], ["1x Hull-mounted HMG", "1x Pintle-mounted HMG"], null, tank);

        Assert.Equal("99\".", Point(steps, "range", "Heavy Machine Gun (HMG)"));
        Assert.Equal("Pen +9.", Point(steps, "vehicle", "Heavy Machine Gun (HMG)"));
    }

    [Fact]
    public void Without_the_charts_weapons_are_listed_by_name() =>
        Assert.Equal("Rifle; 1x MMG.", Point(Fire("Infantry", [], [], "Rifle", "1x MMG"), "target", "Its weapons"));
}
