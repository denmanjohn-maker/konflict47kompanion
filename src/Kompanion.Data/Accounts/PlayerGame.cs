namespace Kompanion.Data.Accounts;

/// <summary>A player's current game. The row stays when a game ends, so that the revision keeps counting.</summary>
public class PlayerGame
{
    public required string PlayerId { get; init; }

    /// <summary>The game as JSON. The database never looks inside it.</summary>
    public string? Game { get; set; }

    public long Revision { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
