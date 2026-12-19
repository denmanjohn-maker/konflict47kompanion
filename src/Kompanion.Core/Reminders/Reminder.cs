namespace Kompanion.Core.Reminders;

/// <summary>The points in a game at which a player looks for what applies.</summary>
public enum Moment
{
    Setup,
    TurnStart,
    BeforeOrder,
    Fire,
    Advance,
    Run,
    Ambush,
    Rally,
    Down,
    UnderFire,
    CloseQuarters,
    TurnEnd,
}

/// <summary>What to show a player. <paramref name="Source"/> says where to check the exact wording.</summary>
public record Reminder(string Title, string Text, string Source, bool Important);

/// <summary>A reminder as written in the content files. All text is in our own words.</summary>
/// <param name="Step">The step of the order guide it belongs to, such as "hit". Null when it is not tied to one.</param>
/// <param name="Hit">What it adds to the roll to hit, when it is that simple.</param>
public record ReminderRule(
    string Id, IReadOnlyList<Moment> At, string Title, string Text, ReminderSource Source, bool Important = false, ReminderCondition? When = null,
    string? Step = null, int? Hit = null);

/// <summary>A reminder with its place in the order guide.</summary>
/// <param name="Decided">False when <paramref name="Hit"/> depends on something only the table shows, such as range.</param>
public record StepReminder(Reminder Reminder, string? Step, int? Hit = null, bool Decided = false);

/// <param name="Page">Null for the page of the unit the reminder is about.</param>
public record ReminderSource(SourceDocumentKind Doc, int? Page = null);

public enum SourceDocumentKind
{
    QuickReference,
    Faq,
    FieldManual,
    ArmyList,
    Rulebook,
}

/// <summary>Every part that is given has to hold. Lists hold when any entry does.</summary>
public record ReminderCondition
{
    /// <summary>Army list ids.</summary>
    public IReadOnlyList<string>? Armies { get; init; }

    /// <summary>Unit ids.</summary>
    public IReadOnlyList<string>? Units { get; init; }

    public IReadOnlyList<UnitKind>? Kinds { get; init; }

    /// <summary>Words found in the unit type, such as "Platoon Commander".</summary>
    public string? UnitType { get; init; }

    /// <summary>Words found in the composition, such as "Powered Armour".</summary>
    public string? Composition { get; init; }

    /// <summary>A special rule, without any number or condition in brackets.</summary>
    public string? Rule { get; init; }

    /// <summary>Special rules that stop this applying.</summary>
    public IReadOnlyList<string>? UnlessRules { get; init; }

    /// <summary>The start of an Active Rift Enhancement's name.</summary>
    public string? Enhancement { get; init; }

    /// <summary>A Rift weapon ability, such as "Crush".</summary>
    public string? WeaponAbility { get; init; }

    /// <summary>Words found in a standard weapon.</summary>
    public string? Weapon { get; init; }

    public string? Quality { get; init; }

    public HeroStatistic? Hero { get; init; }

    public bool? Pinned { get; init; }

    public RiftState? Rift { get; init; }

    public IReadOnlyList<int>? Turns { get; init; }

    /// <summary>Whether a Medic can help it: infantry or artillery, out of Powered Armour, and not a Rift unit unless it is Only Human.</summary>
    public bool? Treatable { get; init; }
}

public enum UnitKind
{
    Infantry,
    Artillery,
    Vehicle,
}

public enum HeroStatistic
{
    Guts,
    Luck,
    RiftMastery,
}

public enum RiftState
{
    /// <summary>At least one die is Active or Surging, so it can be exhausted to do something.</summary>
    Ready,
    Surging,

    /// <summary>Every die it has on the table is Exhausted: the strongest die decides.</summary>
    Exhausted,

    /// <summary>A Rift unit with no dice of its own on the table.</summary>
    Empty,
}
