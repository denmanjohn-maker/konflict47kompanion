namespace Kompanion.Client;

/// <summary>
/// The site's own drawings of units, in wwwroot/drawings. They are the figures from the home page scene, and stand in until a picture is loaded.
/// A unit is only listed where the drawing shows it, or its officers in the same armour.
/// </summary>
public static class UnitDrawings
{
    public const string Credit = "Original drawing made for this site";

    /// <summary>By army list id, then unit id. The value is the file's name.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> All = new Dictionary<string, IReadOnlyDictionary<string, string>>
    {
        ["axis"] = new Dictionary<string, string>
        {
            ["company-commander-stahltruppen-officer"] = "stahltruppen",
            ["platoon-commander-stahltruppen-officer"] = "stahltruppen",
            ["stahltruppen-squad"] = "stahltruppen",
            ["totenkorps-squad"] = "totenkorps",
            ["schreckwulfen-squad"] = "schreckwulfen",
            ["pz-kpfl-i-ausf-a-spinne"] = "spinne",
            ["pz-kpfl-vii-heuschrecke"] = "heuschrecke",
        },
        ["british-commonwealth"] = new Dictionary<string, string>
        {
            ["company-commander-officer-in-galahad-heavy-armour"] = "galahad",
            ["platoon-commander-officer-in-galahad-heavy-armour"] = "galahad",
            ["galahad-armoured-infantry-squad"] = "galahad",
            ["mk-i-automated-infantry"] = "automaton",
            ["guardian-mk-i-light-walker"] = "guardian",
        },
        ["japan"] = new Dictionary<string, string>
        {
            ["company-commander-officer-in-battle-frame-heavy-armour"] = "battle-frame",
            ["platoon-commander-officer-in-battle-frame-heavy-armour"] = "battle-frame",
            ["battle-frame-armoured-infantry-squad"] = "battle-frame",
            ["shibito-squad"] = "shibito",
            ["type-7-sasori-light-walker"] = "sasori",
        },
        ["soviet"] = new Dictionary<string, string>
        {
            ["company-commander-officer-in-guards-mk-ii-armour"] = "guards",
            ["platoon-commander-officer-in-guards-mk-ii-armour"] = "guards",
            ["guards-mk-i-armoured-infantry"] = "guards",
            ["guards-mk-ii-armoured-infantry"] = "guards",
            ["dm-40-molot-medium-walker"] = "molot",
        },
        ["usa"] = new Dictionary<string, string>
        {
            ["company-commander-officer-in-heavy-armour"] = "us-heavy",
            ["platoon-commander-officer-in-heavy-armour"] = "us-heavy",
            ["us-heavy-infantry-squad"] = "us-heavy",
            ["company-commander-firefly-officer"] = "firefly",
            ["platoon-commander-firefly-officer"] = "firefly",
            ["firefly-medic"] = "firefly",
            ["firefly-artillery-forward-observer"] = "firefly",
            ["firefly-air-force-forward-observer"] = "firefly",
            ["firefly-airborne-squad"] = "firefly",
            ["m8a1-grizzly-medium-assault-walker"] = "grizzly",
        },
    };

    /// <summary>The address of a unit's drawing, or null if it has none.</summary>
    public static string? Of(string armyListId, string unitId) =>
        All.GetValueOrDefault(armyListId)?.GetValueOrDefault(unitId) is { } file ? $"drawings/{file}.svg" : null;
}
