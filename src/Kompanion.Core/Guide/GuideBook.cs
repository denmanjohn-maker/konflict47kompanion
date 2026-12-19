using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Kompanion.Core.Catalog;
using Kompanion.Core.Play;
using Kompanion.Core.Reminders;

namespace Kompanion.Core.Guide;

/// <summary>A step as written in the content files. All text is in our own words.</summary>
/// <param name="Short">What to do, in a line.</param>
/// <param name="Why">The explanation a new player needs.</param>
public record GuideText(string Id, string Title, string Short, string Why, ReminderSource Source);

/// <summary>Something worked out for this unit, such as the number it needs to hit.</summary>
public record GuidePoint(string Label, string Text);

/// <param name="Points">What the unit's and the target's own numbers say about this step.</param>
/// <param name="Reminders">The acting unit's rules that belong here.</param>
/// <param name="TargetReminders">The target's rules that belong here. Empty until a target is picked.</param>
public record GuideStep(
    string Id, string Title, string Short, string Why, string Source,
    IReadOnlyList<GuidePoint> Points, IReadOnlyList<Reminder> Reminders, IReadOnlyList<Reminder> TargetReminders);

/// <summary>The unit being shot at. Picking one changes nothing in the game.</summary>
public record GuideTarget(string ArmyListId, Unit Unit, GameUnit State);

/// <param name="Sprung">The order is the fire of a unit that was on Ambush.</param>
/// <param name="Weapons">The rulebook's Weapons Charts, when they have been imported.</param>
public record GuideContext(
    string ArmyListId, int Turn, Order Order, Unit Unit, GameUnit State, GuideTarget? Target = null, bool Sprung = false,
    IReadOnlyList<Weapon>? Weapons = null);

/// <summary>Walks a player through an order, step by step. So far it knows shooting: Fire and Advance.</summary>
public class GuideBook(ReminderEngine engine, IReadOnlyList<GuideText> texts)
{
    private const string Also = "also";

    /// <summary>The step of a reminder that only lists the steps, which the guide does itself.</summary>
    public const string Itself = "guide";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
    };

    /// <summary>The steps on a vehicle's side of being shot at, which the guide folds into one.</summary>
    private static readonly string[] AfterTheHit = ["damage", "cover", "casualties", "morale"];

    public IReadOnlyList<GuideText> Texts => texts;

    /// <summary>Loads the steps that ship with the app.</summary>
    public static GuideBook Load(ReminderEngine engine)
    {
        var assembly = Assembly.GetExecutingAssembly();
        return new GuideBook(engine, assembly.GetManifestResourceNames()
            .Where(name => name.Contains(".Guide.Content.") && name.EndsWith(".json"))
            .Order()
            .SelectMany(name =>
            {
                using var stream = assembly.GetManifestResourceStream(name)!;
                return JsonSerializer.Deserialize<List<GuideText>>(stream, Json)!;
            })
            .ToList());
    }

    public static bool Covers(Order? order) => order is Order.Fire or Order.Advance;

    /// <summary>The steps of the order, in the order they are played. Empty for an order the guide does not know yet.</summary>
    public IReadOnlyList<GuideStep> Steps(GuideContext context)
    {
        if (!Covers(context.Order))
        {
            return [];
        }

        var moment = context.Order == Order.Advance ? Moment.Advance : Moment.Fire;
        var own = engine.EvaluateBySteps(new ReminderContext(context.ArmyListId, context.Turn, moment, context.Unit, context.State));
        var theirs = context.Target is { } target
            ? engine.EvaluateBySteps(new ReminderContext(target.ArmyListId, context.Turn, Moment.UnderFire, target.Unit, target.State))
            : [];
        var atVehicle = context.Target is { } aimedAt && ReminderEngine.KindOf(aimedAt.Unit) == UnitKind.Vehicle;

        List<string> ids =
        [
            // First, so that a re-roll or a passive effect is in mind before any dice are rolled.
            Also,
            .. context.Order == Order.Advance ? ["move"] : Array.Empty<string>(),
            "target",
            // Nothing can react to fire from an ambush (rulebook, page 72).
            .. context.Sprung ? Array.Empty<string>() : ["react"],
            "range",
            "hit",
            .. atVehicle ? ["vehicle"] : AfterTheHit,
            "after",
        ];

        string Place(string? step) => step switch
        {
            ReminderEngine.FirstStep => Also,
            not null when atVehicle && AfterTheHit.Contains(step) => "vehicle",
            not null when ids.Contains(step) => step,
            _ => Also,
        };

        own = own.Where(r => r.Step != Itself).ToList();
        // A target cannot react to ambush fire, so its reactions are not offered.
        theirs = theirs.Where(r => !(context.Sprung && r.Step == "react")).ToList();
        var points = Points(context, own, atVehicle ? "vehicle" : "damage");
        return ids
            .Select(id =>
            {
                var text = texts.Single(t => t.Id == id);
                return new GuideStep(
                    id, text.Title, text.Short, text.Why, ReminderEngine.Describe(text.Source, null),
                    points.Where(p => p.Step == id).Select(p => p.Point).ToList(),
                    own.Where(r => Place(r.Step) == id).Select(r => r.Reminder).ToList(),
                    theirs.Where(r => Place(r.Step) == id).Select(r => r.Reminder).ToList());
            })
            // These two only exist to hold reminders.
            .Where(step => step.Id is not ("after" or Also) || step.Reminders.Count + step.TargetReminders.Count > 0)
            .ToList();
    }

    /// <summary>What an order does for this unit now, in a line, for a player choosing one.</summary>
    public string OrderNote(string armyListId, int turn, Unit unit, GameUnit state, Order order)
    {
        var kind = ReminderEngine.KindOf(unit);
        var rate = unit.Movement is [{ } only] ? only : null;
        // Passing the Order Test takes a Pin Marker off before it shoots.
        var acting = ReminderEngine.OrderTest(unit, state, order) is null ? state : state.WithPins(state.Pins - 1);
        string Hits(Order firing) => Needs(ToHit(engine.EvaluateBySteps(
            new ReminderContext(armyListId, turn, firing == Order.Advance ? Moment.Advance : Moment.Fire, unit, acting))));

        var does = order switch
        {
            Order.Fire => $"Shoot without moving. Hits on {Hits(order)}.",
            Order.Advance => $"Move{(rate is null ? "" : $" up to {rate.Advance}")}, then shoot. Hits on {Hits(order)}.",
            Order.Run => $"Move{(rate is null ? "" : $" up to {rate.Run}")}. No shooting. The order for an assault.",
            Order.Ambush => "Wait. Shoot at an enemy that moves in sight" + (kind == UnitKind.Infantry ? ", or charge one that comes within 6\"." : "."),
            Order.Rally => "Do nothing else. Lose every Pin Marker.",
            _ => kind == UnitKind.Vehicle
                ? "It does not move or fire."
                : "Do nothing else. Cover Saves are 2 better, or 5+ in the open.",
        };

        if (state.Pins == 0)
        {
            return does;
        }

        return order switch
        {
            Order.Down => "No Order Test, and no Pin Marker comes off. " + does,
            Order.Rally when ReminderEngine.OrderTest(unit, state, order) is { } target =>
                $"Order Test on {target}, ignoring its pins. Pass: lose every Pin Marker, and do nothing else.",
            _ when ReminderEngine.OrderTest(unit, state, order) is { } target => $"Order Test first: {target} or less on 2D6. {does}",
            _ => does,
        };
    }

    /// <summary>The number on a D6 that hits, from the modifiers the unit's own state decides.</summary>
    public static int ToHit(IEnumerable<StepReminder> reminders) => 4 - reminders.Where(r => r.Decided).Sum(r => r.Hit ?? 0);

    /// <summary>A 1 always misses, and more than 6 takes two rolls (rulebook, page 67).</summary>
    private static string Needs(int target) => target > 6 ? "a 6, then another 6" : $"{Math.Max(2, target)}+";

    /// <param name="damageStep">The step in which a weapon's Pen matters, which depends on the target.</param>
    private static List<(string Step, GuidePoint Point)> Points(GuideContext context, IReadOnlyList<StepReminder> own, string damageStep)
    {
        var (unit, state) = (context.Unit, context.State);
        var points = new List<(string, GuidePoint)>();
        void Add(string step, string label, string text) => points.Add((step, new GuidePoint(label, text)));

        // Target: what it fires with, and who decides.
        var onVehicle = ReminderEngine.KindOf(unit) == UnitKind.Vehicle;
        var numbers = new List<(string Name, string Range, string Pen)>();
        if (context.Weapons is not { Count: > 0 } chart)
        {
            // Without the Weapons Charts, only weapons the army list itself describes have numbers.
            if (unit.StandardWeapons.Count > 0)
            {
                Add("target", "Its weapons", string.Join("; ", unit.StandardWeapons) + ".");
            }
        }
        else
        {
            foreach (var line in unit.StandardWeapons)
            {
                // The army list's own description of a weapon comes before the chart's.
                var found = unit.WeaponProfiles.Any(p => line.Contains(p.Weapon, StringComparison.OrdinalIgnoreCase)) ? [] : WeaponMatcher.Find(line, chart);
                // Some arm-mounted guns say they are not halved.
                var halve = onVehicle && !line.Contains("do not halve", StringComparison.OrdinalIgnoreCase);
                numbers.AddRange(found.Select(w => (w.Name, w.Range, w.Pen)));
                if (found.Count > 0)
                {
                    Add("target", line, Describe(found, line, onVehicle, halve));
                }
                else if (!unit.WeaponProfiles.Any(p => line.Contains(p.Weapon, StringComparison.OrdinalIgnoreCase)))
                {
                    Add("target", line, "Not in the Weapons Charts: see its page.");
                }
            }

            // What it was bought with, when it came from an army list. Most options are not weapons, and those are passed over.
            foreach (var option in state.Gear ?? [])
            {
                if (WeaponMatcher.Gained(option) is { } gained && WeaponMatcher.Find(gained, chart) is { Count: > 0 } found)
                {
                    numbers.AddRange(found.Select(w => (w.Name, w.Range, w.Pen)));
                    // An option does not say whether an arm-mounted gun is spared the halving, so both figures are given.
                    Add("target", "Bought: " + option, Describe(found, gained, onVehicle, halve: null));
                }
            }
        }

        foreach (var profile in unit.WeaponProfiles)
        {
            Add("target", profile.Weapon, Describe(profile));
            numbers.Add((profile.Weapon, profile.Range, profile.Pen));
        }

        if (ReminderEngine.KindOf(unit) == UnitKind.Vehicle && unit.StandardWeapons.Count > 1 && !ReminderEngine.HasRule(unit, state, "Single-crew Walker"))
        {
            Add("target", "Several weapons", "Each weapon can fire at its own target, within its arc. Name them all before any shot is rolled.");
        }

        if (state.RiftDice.Any(d => d is RiftDie.Active or RiftDie.Surging))
        {
            Add("target", "Rift Die", "An ability that exhausts a die needs one that is Active or Surging, and each ability can be used only once in this order. Turn the die once the order is done: Active to Exhausted, Surging to Active, or Surging to Exhausted for an overload.");
        }

        if (context.Sprung)
        {
            Add("target", "Ambush fire", "The target cannot go Down, escape or react in any other way.");
        }

        foreach (var (name, range, pen) in numbers.Distinct())
        {
            Add("range", name, range + ".");
            if (pen.Any(char.IsLetterOrDigit))
            {
                Add(damageStep, name, $"Pen {pen}.");
            }
        }

        // Hit.
        var needed = ToHit(own);
        Add("hit", "This unit hits on", Needs(needed) + ". That counts its order, its pins and its quality.");
        foreach (var open in own.Where(r => r is { Hit: not null, Decided: false }))
        {
            Add("hit", open.Reminder.Text.TrimEnd('.'), Needs(needed - open.Hit!.Value) + ".");
        }

        if (context.Target is not { } target)
        {
            return points;
        }

        var targetKind = ReminderEngine.KindOf(target.Unit);
        var walker = target.Unit.Category == "Walkers";
        var damageValue = target.Unit.Profiles.FirstOrDefault(p => p.Quality == target.State.Quality)?.DamageValue;

        // React.
        if (!context.Sprung)
        {
            var canGoDown = targetKind != UnitKind.Vehicle || walker;
            Add("react", "This target", (canGoDown, target.State.Order) switch
            {
                (false, _) => "A vehicle that is not a Walker cannot go Down.",
                (_, null) => "It has no order yet, so its owner may put it Down now.",
                (_, Order.Ambush) => "It is on Ambush. Its owner may turn that to Down, which ends the ambush.",
                (_, Order.Down) => "It is already Down.",
                (_, var given) => $"It already has its {given} order, so it cannot go Down.",
            });
        }

        if (targetKind == UnitKind.Vehicle)
        {
            if (damageValue is not null)
            {
                Add("vehicle", "Its damage value", damageValue + ".");
            }

            if (walker && target.State.Order == Order.Down)
            {
                Add("vehicle", "It is Down", "A Walker that is Down adds 1 to its Cover Save, or saves on 6 in the open.");
            }

            return points;
        }

        if (damageValue is not null)
        {
            var armoured = int.TryParse(damageValue.TrimEnd('+'), out var value) && value >= 7;
            Add("damage", "Its damage value", damageValue + (armoured ? ". A weapon with no Pen cannot damage it." : "."));
        }

        if (target.State.Order == Order.Down)
        {
            Add("cover", "It is Down", "Add 2 to its Cover Save, or it saves on 5+ in the open. Within 6\", a target in cover gets nothing more for being Down.");
        }

        if (target.State.Models > 0)
        {
            Add("casualties", "Models left", target.State.Remaining + ".");
        }

        return points;
    }

    /// <param name="line">The army list's words for the weapons.</param>
    /// <param name="halve">Null when the words do not settle whether a machine gun on this vehicle is halved.</param>
    private static string Describe(IReadOnlyList<Weapon> found, string line, bool onVehicle, bool? halve)
    {
        var named = found.Count > 1 || found.Any(w => w.Mode is not null);
        return string.Join(" ", found.Select(w => (named ? w.Name + ": " : "") + Describe(w, onVehicle, halve, WeaponMatcher.Several(line))))
            + $" Rulebook, page {found[0].Page}.";
    }

    /// <summary>On a vehicle, machine guns fire half their Shots, rounded up, and the Team and Fixed rules do not apply (rulebook, page 114).</summary>
    /// <param name="each">There are several on one mount, which add their Shots together (rulebook, page 77): the figure is for one.</param>
    private static string Describe(Weapon weapon, bool onVehicle, bool? halve, bool each)
    {
        var shots = weapon.Shots;
        if (onVehicle && weapon.HalvedOnVehicles && int.TryParse(weapon.Shots, out var printed))
        {
            shots = halve switch
            {
                true => $"{(printed + 1) / 2} (halved on a vehicle)",
                false => shots,
                null => $"{printed}, or {(printed + 1) / 2} if this mount is halved",
            };
        }

        var rules = onVehicle
            ? string.Join(", ", weapon.SpecialRules.Split(", ").Where(rule => rule is not ("Team" or "Fixed")))
            : weapon.SpecialRules;
        return $"Range {weapon.Range}, Shots {shots}{(each ? " each" : "")}, Pen {weapon.Pen}" + (rules.Length == 0 ? "." : $", {rules}.");
    }

    private static string Describe(WeaponProfile profile) =>
        $"Range {profile.Range}, Shots {profile.Shots}, Pen {profile.Pen}"
        + (string.IsNullOrWhiteSpace(profile.SpecialRules) || profile.SpecialRules is "-" or "–" ? "." : $", {profile.SpecialRules}.");
}
