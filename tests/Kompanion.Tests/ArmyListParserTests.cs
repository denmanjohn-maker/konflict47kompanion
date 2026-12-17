using Kompanion.Core.Catalog;
using Kompanion.Importer;

namespace Kompanion.Tests;

/// <summary>Uses invented units, laid out like the real army lists.</summary>
public class ArmyListParserTests
{
    private sealed class PageBuilder
    {
        private readonly List<Word> words = [];

        public PageBuilder Add(double y, double x, string text, TextStyle style)
        {
            foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                words.Add(new Word(word, x, x + word.Length * 4, y, style));
                x += word.Length * 4 + 3;
            }

            return this;
        }

        public PageBuilder Label(double y, string label, string? value = null)
        {
            Add(y, 84, label, TextStyle.Label);
            return value is null ? this : Add(y + 0.3, 169, value, TextStyle.Body);
        }

        public PageBuilder Section(double y, string title, double x = 84) => Add(y, x, title, TextStyle.Section);

        public PageBuilder Rule(double y, string name, string? detail = null)
        {
            Add(y, 84, "•", TextStyle.Body).Add(y, 91, name, TextStyle.Label);
            return detail is null ? this : Add(y, 94 + name.Length * 4, "– " + detail, TextStyle.Body);
        }

        public PageBuilder Option(double y, string text, string cost, string? limit = null)
        {
            Add(y, 84, "•", TextStyle.Body).Add(y, 91, text, TextStyle.Label).Add(y - 0.5, 349, cost, TextStyle.Body);
            return limit is null ? this : Add(y - 0.5, 389, limit, TextStyle.Body);
        }

        public PageBuilder OptionsHead(double y, bool withLimit)
        {
            Section(y, "OPTIONS").Add(y + 0.6, 328, "Points per model", TextStyle.ColumnHead);
            return withLimit ? Add(y + 0.6, 402, "Limit", TextStyle.ColumnHead) : this;
        }

        public Page Build() => new(12, words);
    }

    /// <summary>A complete entry occupying y 700 down to 515, with room below for more sections.</summary>
    private static PageBuilder Unit(string name = "ROCKET BADGER TEAM (US)", string veteranPoints = "75") => new PageBuilder()
        .Add(760, 79, "Test Beasts", TextStyle.Category)
        .Add(730, 79, "BADGERS", TextStyle.Heading)
        .Add(700, 84, name, TextStyle.Heading)
        .Section(700.6, "REQUISITION POINTS", 430)
        .Add(690, 84, "Background text that must not be extracted.", TextStyle.Background)
        .Label(680, "Unit Composition:", "1 Keeper and 2 Badgers")
        .Add(680, 429, "Regular: 50", TextStyle.Label)
        .Label(663, "Unit Type:", "Beast Team")
        .Add(663, 429, $"Veteran: {veteranPoints}", TextStyle.Label)
        .Label(646, "Base Size:", "40mm")
        .Label(629, "Standard Weapons:", "1x Rocket (Must be lit")
        .Add(616, 169, "by the Keeper)", TextStyle.Body)
        .Add(603, 169, "1x Claw", TextStyle.Body)
        .Add(588, 168, "Advance", TextStyle.ColumnHead).Add(587.6, 232, "Run", TextStyle.ColumnHead)
        .Label(582, "Movement Rate:")
        .Add(576, 166, "Up to 6\"", TextStyle.Body).Add(576.7, 234, "12\"", TextStyle.Body)
        .Label(560, "Quality:").Add(560, 169, "Regular", TextStyle.ColumnHead).Add(560, 226, "Veteran", TextStyle.ColumnHead)
        .Label(543, "Damage Value:").Add(543, 179, "4+", TextStyle.Body).Add(543, 235, "5+", TextStyle.Body)
        .Label(526, "Morale Value:").Add(526, 179, "9", TextStyle.Body).Add(526, 235, "10", TextStyle.Body);

    private static Unit ParseOne(PageBuilder page)
    {
        var result = ArmyListParser.Parse([page.Build()]);
        Assert.Empty(result.Warnings);
        return Assert.Single(result.Units);
    }

    [Fact]
    public void Reads_the_statistics()
    {
        var unit = ParseOne(Unit());

        Assert.Equal("rocket-badger-team-us", unit.Id);
        Assert.Equal("Rocket Badger Team (US)", unit.Name);
        Assert.Equal(("Test Beasts", "Badgers", 12), (unit.Category, unit.Group, unit.Page));
        Assert.Equal(("Beast Team", "1 Keeper and 2 Badgers", "40mm"), (unit.UnitType, unit.Composition, unit.BaseSize));
        Assert.Equal(["1x Rocket (Must be lit by the Keeper)", "1x Claw"], unit.StandardWeapons);
        Assert.Equal([new Movement(null, "Up to 6\"", "12\"")], unit.Movement);
        Assert.Equal([new Profile("Regular", 50, "4+", 9), new Profile("Veteran", 75, "5+", 10)], unit.Profiles);
    }

    [Fact]
    public void Reads_rules_beside_hero_statistics()
    {
        var unit = ParseOne(Unit()
            .Section(500, "SPECIAL RULES").Section(500, "HERO STATISTICS", 302)
            .Rule(484, "Fast")
            .Rule(468, "Grumpy", "Never shares its rocket.")
            .Add(484, 302, "Guts:", TextStyle.Label).Add(484, 365, "2", TextStyle.Body));

        Assert.Equal([new SpecialRule("Fast", false), new SpecialRule("Grumpy", true)], unit.SpecialRules);
        Assert.Equal(new HeroStatistics(2, 0, 0), unit.Hero);
    }

    [Fact]
    public void Reads_rift_details_without_the_rules_wording()
    {
        var rift = ParseOne(Unit()
            .Section(500, "RIFT UNIT (ONLY IF ARMED WITH M9 ROCKET)")
            .Rule(484, "Rift Dice:").Add(484, 169, "2", TextStyle.Body).Add(484, 180, "(one per Badger)", TextStyle.Background)
            .Rule(468, "Active Rift").Add(468, 169, "Dig In!", TextStyle.ColumnHead).Add(468, 200, "Wording of the rule", TextStyle.Body)
            .Add(457, 91, "Enhancement:", TextStyle.Label).Add(457, 169, "that carries on.", TextStyle.Body)
            .Rule(441, "Surging Bonus:").Add(441, 169, "None.", TextStyle.Body)
            .Rule(425, "Exhausted Penalty:").Add(425, 169, "Lose Fast.", TextStyle.Body)).Rift!;

        Assert.Equal("Only if armed with M9 Rocket", rift.Condition);
        Assert.Equal((2, "(one per Badger)"), (rift.Dice, rift.DiceNote));
        Assert.Equal(["Dig In!"], rift.Enhancements);
        Assert.Equal((null, "Lose Fast"), (rift.SurgingBonus, rift.ExhaustedPenalty));
    }

    [Fact]
    public void Reads_options_with_one_cost_a_cost_per_quality_and_a_choice()
    {
        var options = ParseOne(Unit()
            .OptionsHead(500, withLimit: true)
            .Add(484, 283, "Regular", TextStyle.ColumnHead).Add(484.5, 349, "9", TextStyle.Body)
            .Add(476, 84, "•", TextStyle.Body).Add(476, 91, "Additional Badgers", TextStyle.Label).Add(475.5, 389, "3 per squad", TextStyle.Body)
            .Add(468, 283, "Veteran", TextStyle.ColumnHead).Add(468.5, 349, "12", TextStyle.Body)
            .Option(453, "Replace Claw with Spoon", "–4", "1 per squad")
            .Option(437, "Add a Hat or a Cape", "+1 / +2", "1 per squad")
            .Option(421, "Add Bells", "+5 each", "2 per squad")).Options;

        Assert.Equal(["Additional Badgers", "Replace Claw with Spoon", "Add a Hat or a Cape", "Add Bells"], options.Select(o => o.Text));
        Assert.All(options, o => Assert.True(o.PerModel));
        Assert.Equal(new OptionLimit(3, "squad"), options[0].Limit);
        Assert.Equal([new OptionCost("Regular", 9, false), new OptionCost("Veteran", 12, false)], options[0].Costs);
        Assert.Equal([new OptionCost(null, -4, false)], options[1].Costs);
        Assert.Equal([new OptionCost("Hat", 1, false), new OptionCost("Cape", 2, false)], options[2].Costs);
        Assert.Equal([new OptionCost(null, 5, true)], options[3].Costs);
    }

    [Fact]
    public void Keeps_quality_costs_together_when_the_next_bullet_is_nearer()
    {
        var options = ParseOne(Unit()
            .OptionsHead(500, withLimit: true)
            .Add(485, 283, "Regular", TextStyle.ColumnHead).Add(485, 349, "9", TextStyle.Body)
            .Option(478, "Additional Badgers", "", "3")
            .Add(471, 283, "Veteran", TextStyle.ColumnHead).Add(471, 349, "12", TextStyle.Body)
            .Option(466, "Replace Claw with Spoon", "+4", "1 per additional Keeper")).Options;

        Assert.Equal([new OptionCost("Regular", 9, false), new OptionCost("Veteran", 12, false)], options[0].Costs);
        Assert.Equal(new OptionLimit(3, null), options[0].Limit);
        Assert.Equal([new OptionCost(null, 4, false)], options[1].Costs);
        Assert.Equal(new OptionLimit(1, "additional Keeper"), options[1].Limit);
    }

    [Fact]
    public void Reads_a_cost_that_changes_with_a_footnote()
    {
        var option = Assert.Single(ParseOne(Unit()
            .OptionsHead(500, withLimit: false)
            .Option(484, "Add Bells", "+4/+3*")
            .Add(468, 340, "* +3 if Hat taken", TextStyle.Note)).Options);

        Assert.Equal([new OptionCost(null, 4, false), new OptionCost("if Hat taken", 3, false)], option.Costs);
        Assert.Null(option.Note);
    }

    [Fact]
    public void Reads_a_weapon_table_under_an_option()
    {
        var unit = ParseOne(Unit()
            .OptionsHead(500, withLimit: false)
            .Option(484, "Replace Claw with Big Claw", "+4")
            .Add(460, 119, "Type", TextStyle.Label).Add(460, 189, "Range", TextStyle.Label).Add(460, 265, "Shots", TextStyle.Label)
            .Add(460, 341, "Pen", TextStyle.Label).Add(460, 419, "Special Rules", TextStyle.Label)
            .Add(446, 98, "Big", TextStyle.Body).Add(436, 98, "Claw", TextStyle.Body)
            .Add(441, 193, "30\"", TextStyle.Body).Add(441, 272, "1", TextStyle.Body).Add(441, 343, "+5", TextStyle.Body)
            .Add(446, 379, "Team, Fixed,", TextStyle.Body).Add(436, 396, "Assault", TextStyle.Body));

        Assert.Equal([new WeaponProfile("Big Claw", "30\"", "1", "+5", "Team, Fixed, Assault")], unit.WeaponProfiles);
        Assert.Equal([new OptionCost(null, 4, false)], Assert.Single(unit.Options).Costs);
    }

    [Fact]
    public void Reads_a_unit_printed_without_its_type()
    {
        var page = Unit().Build();
        var type = page.Words.Where(w => Math.Abs(w.Y - 663) < 1 && w.X < 400).ToList();

        var result = ArmyListParser.Parse([page with { Words = page.Words.Except(type).ToList() }]);

        Assert.Empty(result.Warnings);
        Assert.Equal(("1 Keeper and 2 Badgers", null), (Assert.Single(result.Units).UnitType, result.Units[0].Composition));
    }

    [Fact]
    public void Records_fearless_when_only_the_morale_value_mentions_it()
    {
        var unit = ParseOne(Unit().Add(526, 260, "(Fearless)", TextStyle.Body));

        Assert.Equal([new SpecialRule("Fearless", false)], unit.SpecialRules);
    }

    [Fact]
    public void Warns_when_hero_statistics_are_unreadable()
    {
        var result = ArmyListParser.Parse([Unit().Section(500, "SPECIAL RULES").Section(500, "HERO STATISTICS", 302).Rule(484, "Fast").Build()]);

        Assert.Contains(result.Warnings, w => w.Contains("hero statistics"));
    }

    [Fact]
    public void Warns_instead_of_guessing_when_points_are_unreadable()
    {
        var result = ArmyListParser.Parse([Unit(veteranPoints: "7S").Build()]);

        Assert.NotEmpty(result.Warnings);
        Assert.Empty(Assert.Single(result.Units).Profiles);
    }

    [Fact]
    public void Warns_about_a_missing_limit_and_an_unknown_section()
    {
        var result = ArmyListParser.Parse([Unit().OptionsHead(500, withLimit: true).Option(484, "Add Bells", "+5").Section(460, "MYSTERY").Build()]);

        Assert.Contains(result.Warnings, w => w.Contains("Add Bells"));
        Assert.Contains(result.Warnings, w => w.Contains("MYSTERY"));
    }
}
