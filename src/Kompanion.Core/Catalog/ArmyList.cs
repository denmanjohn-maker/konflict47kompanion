namespace Kompanion.Core.Catalog;

/// <summary>The extracted form of one army list PDF. Holds game data and page references, never rules or background prose.</summary>
/// <param name="Pictures">By unit id. Added by the API; not part of what is extracted.</param>
public record ArmyList(
    string Id, string Faction, SourceDocument Source, IReadOnlyList<Unit> Units, IReadOnlyDictionary<string, UnitPicture>? Pictures = null);

public record SourceDocument(string Url, string Edition, string Sha256);

public record Unit(
    string Id,
    string Name,
    int Page,
    string Category,
    string? Group,
    string UnitType,
    string? Composition,
    string? BaseSize,
    IReadOnlyList<string> StandardWeapons,
    IReadOnlyList<WeaponProfile> WeaponProfiles,
    IReadOnlyList<Movement> Movement,
    IReadOnlyList<Profile> Profiles,
    IReadOnlyList<SpecialRule> SpecialRules,
    HeroStatistics? Hero,
    RiftUnit? Rift,
    IReadOnlyList<UnitOption> Options,
    IReadOnlyList<UnitOption> Upgrades,
    string? Transport,
    string? Tow);

/// <summary>A weapon described in the army list itself instead of the rulebook. Values are as printed.</summary>
public record WeaponProfile(string Weapon, string Range, string Shots, string Pen, string SpecialRules);

/// <param name="When">The condition for this rate, such as "Using Flight". Null when there is only one rate.</param>
public record Movement(string? When, string Advance, string Run);

public record Profile(string Quality, int Points, string DamageValue, int MoraleValue);

/// <param name="UnitSpecific">The unit's own page adds to, limits or defines this rule, so it has to be read there.</param>
public record SpecialRule(string Name, bool UnitSpecific);

public record HeroStatistics(int Guts, int Luck, int RiftMastery);

/// <param name="Condition">When the unit only sometimes counts as a Rift unit, such as "Only if armed with ...".</param>
public record RiftUnit(
    string? Condition,
    int Dice,
    string? DiceNote,
    IReadOnlyList<string> Enhancements,
    string? SurgingBonus,
    string? ExhaustedPenalty);

public record UnitOption(string Text, string? Note, IReadOnlyList<OptionCost> Costs, bool PerModel, OptionLimit? Limit);

/// <param name="For">What the cost applies to when an option has several, such as a quality or one of two weapons.</param>
/// <param name="Each">The cost is paid for every item added.</param>
public record OptionCost(string? For, int Points, bool Each);

/// <param name="Per">What the limit counts within, such as "squad". Null when it is for the whole unit.</param>
public record OptionLimit(int Count, string? Per);
