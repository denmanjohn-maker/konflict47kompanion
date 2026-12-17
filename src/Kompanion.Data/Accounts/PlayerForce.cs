namespace Kompanion.Data.Accounts;

/// <summary>One of a player's army lists.</summary>
public class PlayerForce
{
    public required string PlayerId { get; init; }

    /// <summary>Chosen by the app that created it, so it is only unique for the player.</summary>
    public required Guid Id { get; init; }

    /// <summary>The list as JSON. The database never looks inside it.</summary>
    public required string Force { get; set; }

    public long Revision { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
