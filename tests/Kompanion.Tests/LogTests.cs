using System.Net;
using System.Net.Http.Json;
using Kompanion.Core.Log;

namespace Kompanion.Tests;

public class LogTests : AppWithDatabase
{
    private static LoggedGame Game(string day, GameResult result = GameResult.Won, Guid? campaign = null) =>
        new(Guid.CreateVersion7(), campaign, DateOnly.Parse(day), result, "usa", "Sam", "axis", "Top Secret", 5, 3, 6, "Close one.");

    private static Task<HttpResponseMessage> SaveAsync(HttpClient client, LoggedGame game) => client.PutAsJsonAsync($"/api/log/games/{game.Id}", game);

    private static Task<HttpResponseMessage> SaveAsync(HttpClient client, Campaign campaign) => client.PutAsJsonAsync($"/api/log/campaigns/{campaign.Id}", campaign);

    private static async Task<GameLog> GetAsync(HttpClient client) => (await client.GetFromJsonAsync<GameLog>("/api/log"))!;

    [Fact]
    public async Task Games_are_logged_newest_first_and_can_be_changed_and_deleted()
    {
        var client = await OwnerAsync();
        var (older, newer) = (Game("2026-11-01"), Game("2026-12-01", GameResult.Lost));
        (await SaveAsync(client, newer)).EnsureSuccessStatusCode();
        (await SaveAsync(client, older)).EnsureSuccessStatusCode();
        Assert.Equal([newer, older], (await GetAsync(client)).Games);

        var minimal = older with { Opponent = null, OpponentArmyListId = null, Scenario = null, Score = null, OpponentScore = null, Turns = null, Notes = null };
        (await SaveAsync(client, minimal)).EnsureSuccessStatusCode();
        (await client.DeleteAsync($"/api/log/games/{newer.Id}")).EnsureSuccessStatusCode();
        Assert.Equal([minimal], (await GetAsync(client)).Games);
    }

    [Fact]
    public async Task Deleting_a_campaign_keeps_its_games()
    {
        var client = await OwnerAsync();
        var campaign = new Campaign(Guid.CreateVersion7(), "Operation Badger", "Notes");
        (await SaveAsync(client, campaign)).EnsureSuccessStatusCode();
        (await SaveAsync(client, campaign with { Name = "Renamed" })).EnsureSuccessStatusCode();
        var game = Game("2026-12-01", campaign: campaign.Id);
        (await SaveAsync(client, game)).EnsureSuccessStatusCode();
        Assert.Equal([campaign with { Name = "Renamed" }], (await GetAsync(client)).Campaigns);

        (await client.DeleteAsync($"/api/log/campaigns/{campaign.Id}")).EnsureSuccessStatusCode();

        var log = await GetAsync(client);
        Assert.Empty(log.Campaigns);
        Assert.Equal([game with { CampaignId = null }], log.Games);
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(client, game)).StatusCode);
    }

    [Fact]
    public async Task Logs_are_private()
    {
        var owner = await OwnerAsync();
        var campaign = new Campaign(Guid.CreateVersion7(), "Mine", null);
        var game = Game("2026-12-01");
        await SaveAsync(owner, campaign);
        await SaveAsync(owner, game);
        var sam = await PlayerAsync(owner, "sam@example.com");

        Assert.Empty((await GetAsync(sam)).Games);
        Assert.Equal(HttpStatusCode.NotFound, (await sam.DeleteAsync($"/api/log/games/{game.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await sam.DeleteAsync($"/api/log/campaigns/{campaign.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(sam, Game("2026-12-02", campaign: campaign.Id))).StatusCode);
        await SaveAsync(sam, game with { Notes = "Overwritten?" });

        Assert.Equal([game], (await GetAsync(owner)).Games);
        Assert.Equal(HttpStatusCode.Unauthorized, (await App.CreateClient().GetAsync("/api/log")).StatusCode);
    }

    [Fact]
    public async Task Refuses_nonsense()
    {
        var client = await OwnerAsync();
        var game = Game("2026-12-01");

        foreach (var bad in new[] { game with { ArmyListId = "" }, game with { Turns = 99 }, game with { Score = -1 }, game with { Opponent = new string('x', 101) } })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(client, bad)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(client, new Campaign(Guid.NewGuid(), "", null))).StatusCode);
    }

    [Fact]
    public void Tally_counts_results() =>
        Assert.Equal(new Tally(2, 1, 0), Tally.Of([Game("2026-01-01"), Game("2026-01-02"), Game("2026-01-03", GameResult.Lost)]));
}
