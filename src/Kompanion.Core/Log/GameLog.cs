using System.Text.Json.Serialization;

namespace Kompanion.Core.Log;

/// <summary>A player's own record of games and campaigns. Nobody else sees it.</summary>
/// <param name="Games">Newest first.</param>
public record GameLog(IReadOnlyList<Campaign> Campaigns, IReadOnlyList<LoggedGame> Games);

public record Campaign(Guid Id, string Name, string? Notes);

/// <param name="CampaignId">Null for a game that was not part of a campaign.</param>
/// <param name="ArmyListId">The player's army.</param>
/// <param name="Opponent">Who they played, as the player wrote it.</param>
public record LoggedGame(
    Guid Id, Guid? CampaignId, DateOnly PlayedOn, GameResult Result, string ArmyListId, string? Opponent, string? OpponentArmyListId,
    string? Scenario, int? Score, int? OpponentScore, int? Turns, string? Notes);

[JsonConverter(typeof(JsonStringEnumConverter<GameResult>))]
public enum GameResult
{
    Won,
    Lost,
    Drawn,
}

public record Tally(int Won, int Lost, int Drawn)
{
    public static Tally Of(IEnumerable<LoggedGame> games)
    {
        var results = games.Select(g => g.Result).ToList();
        return new Tally(results.Count(r => r == GameResult.Won), results.Count(r => r == GameResult.Lost), results.Count(r => r == GameResult.Drawn));
    }

    public int Played => Won + Lost + Drawn;
}
