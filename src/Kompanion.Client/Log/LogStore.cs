using Kompanion.Client.Accounts;
using Kompanion.Core.Log;

namespace Kompanion.Client.Log;

/// <summary>The player's game log, kept in their account.</summary>
public class LogStore(HttpClient http)
{
    public Task<(GameLog? Log, string? Error)> GetAsync() => http.SendAsync<GameLog>(HttpMethod.Get, "api/log");

    /// <returns>Null when it worked, otherwise what to tell the player. The same goes for the others.</returns>
    public Task<string?> SaveAsync(Campaign campaign) => http.SendAsync(HttpMethod.Put, $"api/log/campaigns/{campaign.Id}", campaign);

    public Task<string?> SaveAsync(LoggedGame game) => http.SendAsync(HttpMethod.Put, $"api/log/games/{game.Id}", game);

    public Task<string?> DeleteCampaignAsync(Guid id) => http.SendAsync(HttpMethod.Delete, $"api/log/campaigns/{id}");

    public Task<string?> DeleteGameAsync(Guid id) => http.SendAsync(HttpMethod.Delete, $"api/log/games/{id}");
}
