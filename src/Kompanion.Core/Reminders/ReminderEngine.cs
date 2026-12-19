using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kompanion.Core.Catalog;
using Kompanion.Core.Play;

namespace Kompanion.Core.Reminders;

/// <param name="Unit">Null for the moments that belong to the whole army.</param>
public record ReminderContext(string ArmyListId, int Turn, Moment Moment, Unit? Unit = null, GameUnit? State = null);

public class ReminderEngine(IReadOnlyList<ReminderRule> rules)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
    };

    public IReadOnlyList<ReminderRule> Rules => rules;

    /// <summary>Loads the reminders that ship with the app.</summary>
    public static ReminderEngine Load()
    {
        var assembly = Assembly.GetExecutingAssembly();
        return new ReminderEngine(assembly.GetManifestResourceNames()
            .Where(name => name.Contains(".Reminders.Content.") && name.EndsWith(".json"))
            .Order()
            .SelectMany(name =>
            {
                using var stream = assembly.GetManifestResourceStream(name)!;
                return JsonSerializer.Deserialize<List<ReminderRule>>(stream, Json)!;
            })
            .ToList());
    }

    /// <summary>What applies now: what the unit's numbers say, then its own rules, then the general ones.</summary>
    public IReadOnlyList<Reminder> Evaluate(ReminderContext context) => EvaluateBySteps(context).Select(r => r.Reminder).ToList();

    /// <summary>The same reminders in the same order, each with the step of the order guide it belongs to.</summary>
    public IReadOnlyList<StepReminder> EvaluateBySteps(ReminderContext context)
    {
        var matching = rules.Where(r => r.At.Contains(context.Moment) && Holds(r.When, context)).ToList();
        return Calculated(context)
            .Concat(matching.OrderBy(Generality).Select(r => new StepReminder(
                new Reminder(r.Title, r.Text, Describe(r.Source, context.Unit), r.Important), r.Step, r.Hit, r.When is not null)))
            .OrderByDescending(r => r.Reminder.Important)
            .ToList();
    }

    /// <summary>Special rules that only the rulebook explains, so the app can name them but not remind anyone what they do.</summary>
    public IReadOnlyList<string> NotCovered(Unit unit) =>
        unit.SpecialRules.Select(r => r.Name)
            .Where(name => !rules.Any(r => r.When?.Rule is { } rule && IsRule(name, rule) && r.When.Units?.Contains(unit.Id) != false))
            .ToList();

    private static int Generality(ReminderRule rule) => rule.When switch
    {
        // Right after the Order Test.
        { Pinned: true } => -1,
        { Enhancement: not null } or { Units: not null } => 0,
        { Rule: not null } or { WeaponAbility: not null } => 1,
        { Armies: not null } => 2,
        not null => 3,
        null => 4,
    };

    /// <summary>The step for what holds through the whole order: the guide shows it first.</summary>
    public const string FirstStep = "first";

    private static IEnumerable<StepReminder> Calculated(ReminderContext context)
    {
        if (context is not { Unit: { } unit, State: { } state })
        {
            yield break;
        }

        var page = Describe(new ReminderSource(SourceDocumentKind.ArmyList), unit);

        if (context.Moment == Moment.BeforeOrder && OrderTest(unit, state, null) is { } target)
        {
            yield return new StepReminder(
                new Reminder(
                    "Order Test",
                    target > 0
                        ? $"Pinned. Roll {target} or less on 2D6 before it acts. Pass: remove one Pin Marker. Fail: it goes Down."
                        : "Its Morale Value is down to 0. Check the rulebook: the unit may be destroyed.",
                    Describe(new ReminderSource(SourceDocumentKind.FieldManual, 29), unit),
                    true),
                null);
        }

        if (context.Moment == Moment.UnderFire && MoraleCheck(unit, state) is { } check)
        {
            yield return new StepReminder(new Reminder("Morale Check", check, Describe(new ReminderSource(SourceDocumentKind.Rulebook, 72), unit), true), "morale");
        }

        if (context.Moment is Moment.Advance or Moment.Run && unit.Movement.Count > 0)
        {
            var rates = unit.Movement.Select(m =>
                (context.Moment == Moment.Run ? m.Run : m.Advance) + (m.When is null ? "" : $" ({LowerFirst(m.When)})"));
            yield return new StepReminder(new Reminder("Move", string.Join(", ", rates), page, false), "move");
        }

        if (unit.Rift is { } rift && context.Moment is not (Moment.Rally or Moment.Down))
        {
            // The strongest die decides: Surging, then Active, then Exhausted (rulebook, page 57).
            if (rift.SurgingBonus is not null && state.RiftDice.Contains(RiftDie.Surging))
            {
                yield return new StepReminder(new Reminder("Surging", rift.SurgingBonus + ".", page, true), FirstStep);
            }

            if (rift.ExhaustedPenalty is not null && AllExhausted(state))
            {
                yield return new StepReminder(new Reminder("Exhausted", rift.ExhaustedPenalty + ".", page, true), FirstStep);
            }
        }
    }

    /// <summary>How many casualties from one enemy unit's fire make it test, or null when it never does or its size is unknown.</summary>
    private static string? MoraleCheck(Unit unit, GameUnit state)
    {
        if (KindOf(unit) == UnitKind.Vehicle || state.Remaining == 0 || HasRule(unit, state, "Fearless")
            || unit.Profiles.FirstOrDefault(p => p.Quality == state.Quality) is not { } profile)
        {
            return null;
        }

        if (state.Remaining == 1)
        {
            return "Its last model: if that is lost, the unit is destroyed.";
        }

        var ignoresPins = HasRule(unit, state, "Stubborn") || (HasRule(unit, state, "Fanatics") && state.Remaining >= 2);
        var target = ignoresPins
            ? $"{profile.MoraleValue} or less on 2D6. Its Pin Markers do not count"
            : $"{profile.MoraleValue} or less on 2D6, less 1 for each Pin Marker, counting any from this attack";
        return $"If it loses {(state.Remaining + 1) / 2} or more of its {state.Remaining} models to one enemy unit's fire, roll {target}. If it fails, the unit is destroyed.";
    }

    /// <summary>It has dice on the table and none of them is Active or Surging.</summary>
    private static bool AllExhausted(GameUnit state) =>
        state.RiftDice.Contains(RiftDie.Exhausted) && !state.RiftDice.Any(d => d is RiftDie.Active or RiftDie.Surging);

    private static string LowerFirst(string text) => char.ToLowerInvariant(text[0]) + text[1..];

    /// <summary>The 2D6 target for an Order Test, before officer bonuses, or null when the unit does not need one.</summary>
    /// <param name="order">A Rally, and units that are told to, ignore Pin Markers. Down needs no test (rulebook, page 54).</param>
    public static int? OrderTest(Unit unit, GameUnit state, Order? order)
    {
        if (state.Pins == 0 || order == Order.Down || unit.Profiles.FirstOrDefault(p => p.Quality == state.Quality) is not { } profile)
        {
            return null;
        }

        var ignoresPins = order == Order.Rally || HasRule(unit, state, "Resourceful");
        return Math.Max(0, profile.MoraleValue - (ignoresPins ? 0 : state.Pins));
    }

    public static UnitKind KindOf(Unit unit) =>
        unit.Category switch
        {
            "Artillery" => UnitKind.Artillery,
            "Walkers" or "Vehicles" or "Transports & Tows" => UnitKind.Vehicle,
            _ => UnitKind.Infantry,
        };

    /// <summary>Medics cannot help Rift units or models in Powered Armour (rulebook, page 95).</summary>
    private static bool Treatable(Unit unit, GameUnit state) =>
        KindOf(unit) != UnitKind.Vehicle
        && unit.Composition?.Contains("Powered Armour", StringComparison.OrdinalIgnoreCase) != true
        && (unit.Rift is null || HasRule(unit, state, "Only Human"));

    private static IReadOnlyList<string> Gear(GameUnit state) => state.Gear ?? [];

    /// <summary>A rule the unit always has, or bought as an option.</summary>
    public static bool HasRule(Unit unit, GameUnit state, string rule) =>
        unit.SpecialRules.Any(r => IsRule(r.Name, rule))
        || Gear(state).Any(g => IsRule(g, rule) || g.Contains($"{rule} special rule", StringComparison.OrdinalIgnoreCase));

    private static bool IsRule(string name, string rule) =>
        name.Equals(rule, StringComparison.OrdinalIgnoreCase) || name.StartsWith(rule + " (", StringComparison.OrdinalIgnoreCase);

    private static bool Holds(ReminderCondition? when, ReminderContext context)
    {
        if (when is null)
        {
            return true;
        }

        if (when.Armies?.Contains(context.ArmyListId) == false || when.Turns?.Contains(context.Turn) == false)
        {
            return false;
        }

        var aboutUnit = when with { Armies = null, Turns = null } != new ReminderCondition();
        if (!aboutUnit)
        {
            return true;
        }

        if (context is not { Unit: { } unit, State: { } state })
        {
            return false;
        }

        static bool Has(string? text, string words) => text?.Contains(words, StringComparison.OrdinalIgnoreCase) == true;
        var ready = state.RiftDice.Any(d => d is RiftDie.Active or RiftDie.Surging);

        return when.Units?.Contains(unit.Id) != false
            && when.Kinds?.Contains(KindOf(unit)) != false
            && (when.UnitType is null || Has(unit.UnitType, when.UnitType))
            && (when.Composition is null || Has(unit.Composition, when.Composition))
            && (when.Rule is null || HasRule(unit, state, when.Rule))
            && when.UnlessRules?.Any(unless => HasRule(unit, state, unless)) != true
            && (when.Enhancement is null || unit.Rift?.Enhancements.Any(e => e.StartsWith(when.Enhancement, StringComparison.OrdinalIgnoreCase)) == true)
            && (when.WeaponAbility is null || Has(unit.Rift?.DiceNote, when.WeaponAbility))
            && (when.Weapon is null || unit.StandardWeapons.Any(w => Has(w, when.Weapon)) || Gear(state).Any(g => Has(g, when.Weapon)))
            && (when.Quality is null || when.Quality == state.Quality)
            && (when.Pinned is null || when.Pinned == state.Pins > 0)
            && (when.Treatable is null || when.Treatable == Treatable(unit, state))
            && when.Hero switch
            {
                null => true,
                HeroStatistic.Guts => unit.Hero?.Guts > 0 || Gear(state).Contains("Guts"),
                HeroStatistic.Luck => unit.Hero?.Luck > 0 || Gear(state).Contains("Luck"),
                _ => unit.Hero?.RiftMastery > 0 || Gear(state).Contains("Rift Mastery"),
            }
            && when.Rift switch
            {
                null => true,
                RiftState.Ready => ready,
                RiftState.Surging => state.RiftDice.Contains(RiftDie.Surging),
                RiftState.Exhausted => AllExhausted(state),
                _ => unit.Rift is not null && state.RiftDice.All(d => d == RiftDie.InBag),
            };
    }

    public static string Describe(ReminderSource source, Unit? unit)
    {
        var document = source.Doc switch
        {
            SourceDocumentKind.QuickReference => "Quick Reference",
            SourceDocumentKind.Faq => "FAQ & Errata",
            SourceDocumentKind.FieldManual => "Field Manual",
            SourceDocumentKind.Rulebook => "Rulebook",
            _ => "Army list",
        };
        var page = source.Page ?? unit?.Page;
        return page is null ? document : $"{document}, page {page}";
    }
}
