namespace Kompanion.Core.Catalog;

/// <summary>One row of the rulebook's Weapons Charts. Values are as printed. Like unit data, it is never kept in the repository.</summary>
/// <param name="Id">Made from the type and mode, so a row keeps its key when a new printing is loaded.</param>
/// <param name="Chart">The chart it is in, such as "Small Arms".</param>
/// <param name="Mode">Set when a weapon has more than one way of firing, each with its own row.</param>
/// <param name="HalvedOnVehicles">The chart marks its Shots as halved when it is mounted on a vehicle.</param>
/// <param name="Page">The rulebook page the row is on.</param>
public record Weapon(
    string Id, string Chart, string Type, string? Mode, string Range, string Shots, string Pen, string SpecialRules, bool HalvedOnVehicles, int Page)
{
    public string Name => Mode is null ? Type : $"{Type}, {Mode}";
}
