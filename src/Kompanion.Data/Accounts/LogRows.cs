using Kompanion.Core.Log;

namespace Kompanion.Data.Accounts;

/// <summary>A <see cref="Campaign"/> and whose it is. The id is chosen by the app, so it is only unique for the player.</summary>
public class CampaignRow
{
    public required string PlayerId { get; init; }

    public required Guid Id { get; init; }

    public required string Name { get; set; }

    public string? Notes { get; set; }
}

/// <summary>A <see cref="LoggedGame"/> and whose it is.</summary>
public class LoggedGameRow
{
    public required string PlayerId { get; init; }

    public required Guid Id { get; init; }

    public Guid? CampaignId { get; set; }

    public DateOnly PlayedOn { get; set; }

    public GameResult Result { get; set; }

    public required string ArmyListId { get; set; }

    public string? Opponent { get; set; }

    public string? OpponentArmyListId { get; set; }

    public string? Scenario { get; set; }

    public int? Score { get; set; }

    public int? OpponentScore { get; set; }

    public int? Turns { get; set; }

    public string? Notes { get; set; }

    /// <summary>Keeps games logged for the same day in order.</summary>
    public DateTimeOffset LoggedAt { get; init; }
}
