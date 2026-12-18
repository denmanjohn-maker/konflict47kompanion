using System.Net;
using System.Net.Http.Json;
using Kompanion.Core.Contracts;
using Kompanion.Core.Play;

namespace Kompanion.Tests;

public class SavedGameTests : AppWithDatabase
{
    private static Game Turn(int turn) => Game.New("beasts") with
    {
        Turn = turn,
        Units = [new GameUnit(Guid.Parse("00000000-0000-0000-0000-000000000001"), "badger", 1, "Regular", Order.Ambush, 2, [RiftDie.Surging], false, null, 5, 2)],
    };

    private static Task<HttpResponseMessage> SaveAsync(HttpClient client, Game? game, long basedOn) =>
        client.PutAsJsonAsync("/api/game", new SaveGameRequest(game, basedOn));

    private static async Task<SavedGame> ReadAsync(HttpResponseMessage response) => (await response.Content.ReadFromJsonAsync<SavedGame>())!;

    [Fact]
    public async Task A_game_follows_the_player_to_another_device()
    {
        var phone = await OwnerAsync();
        Assert.Equal(new SavedGame(null, 0), await phone.GetFromJsonAsync<SavedGame>("/api/game"));

        Assert.Equal(1, (await ReadAsync(await SaveAsync(phone, Turn(3), 0))).Revision);

        var tablet = await SignInOwnerAsync();
        var saved = (await tablet.GetFromJsonAsync<SavedGame>("/api/game?known=0"))!;
        Assert.Equal(1, saved.Revision);
        Assert.Equivalent(Turn(3), saved.Game, strict: true);
        Assert.Equal(HttpStatusCode.NoContent, (await tablet.GetAsync("/api/game?known=1")).StatusCode);

        // Ending the game still counts as a change for the other device to pick up.
        Assert.Equal(new SavedGame(null, 2), await ReadAsync(await SaveAsync(tablet, null, 1)));
        Assert.Equal(HttpStatusCode.OK, (await phone.GetAsync("/api/game?known=1")).StatusCode);
    }

    [Fact]
    public async Task An_out_of_date_device_cannot_overwrite_a_newer_game()
    {
        var phone = await OwnerAsync();
        await SaveAsync(phone, Turn(1), 0);
        await SaveAsync(phone, Turn(2), 1);

        var refused = await SaveAsync(await SignInOwnerAsync(), Turn(5), 1);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var current = await ReadAsync(refused);
        Assert.Equal((2, 2), (current.Revision, current.Game!.Turn));
    }

    [Fact]
    public async Task Of_two_saves_at_once_only_one_wins()
    {
        var client = await OwnerAsync();

        var answers = await Task.WhenAll(Enumerable.Range(1, 6).Select(turn => SaveAsync(client, Turn(turn), 0)));

        Assert.Single(answers, a => a.StatusCode == HttpStatusCode.OK);
        Assert.Equal(5, answers.Count(a => a.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Players_only_see_their_own_game()
    {
        var owner = await OwnerAsync();
        await SaveAsync(owner, Turn(4), 0);

        var sam = await PlayerAsync(owner, "sam@example.com");
        Assert.Equal(new SavedGame(null, 0), await sam.GetFromJsonAsync<SavedGame>("/api/game"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await App.CreateClient().GetAsync("/api/game")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SaveAsync(App.CreateClient(), Turn(1), 0)).StatusCode);
    }

    [Fact]
    public async Task Both_sides_of_a_game_are_saved()
    {
        var client = await OwnerAsync();
        var game = Turn(2) with { Opponent = new Side("birds", [new GameUnit(Guid.Parse("00000000-0000-0000-0000-000000000002"), "owl", 1, "Veteran", null, 0, [], false, null, 4, 1)]) };

        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(client, game, 0)).StatusCode);

        Assert.Equivalent(game, (await client.GetFromJsonAsync<SavedGame>("/api/game"))!.Game, strict: true);
    }

    [Fact]
    public async Task A_game_saved_before_models_were_counted_still_saves_and_loads()
    {
        var client = await OwnerAsync();
        const string old = """{"game":{"armyListId":"beasts","turn":2,"units":[{"id":"00000000-0000-0000-0000-000000000001","unitId":"badger","number":1,"quality":"Regular","order":null,"pins":1,"riftDice":[],"destroyed":false}]},"basedOn":0}""";

        Assert.Equal(HttpStatusCode.OK, (await client.PutAsync("/api/game", new StringContent(old, null, "application/json"))).StatusCode);

        var unit = (await client.GetFromJsonAsync<SavedGame>("/api/game"))!.Game!.Units[0];
        Assert.Equal((0, 0, 1), (unit.Models, unit.Lost, unit.Pins));
        Assert.Null((await client.GetFromJsonAsync<SavedGame>("/api/game"))!.Game!.Opponent);
    }

    [Theory]
    [InlineData("""{"game":{"armyListId":"beasts","turn":1},"basedOn":0}""")]
    [InlineData("""{"game":{"armyListId":"beasts","turn":99,"units":[]},"basedOn":0}""")]
    [InlineData("""{"game":{"armyListId":"beasts","turn":1,"units":[{"unitId":"badger"}]},"basedOn":0}""")]
    [InlineData("""{"game":{"armyListId":"beasts","turn":1,"units":[],"opponent":{"armyListId":"birds"}},"basedOn":0}""")]
    [InlineData("""{"game":{"armyListId":"beasts","turn":1,"units":[],"opponent":{"armyListId":"","units":[]}},"basedOn":0}""")]
    [InlineData("""{"game":{"armyListId":"beasts","turn":1,"units":[],"opponent":{"armyListId":"birds","units":[{"unitId":"owl"}]}},"basedOn":0}""")]
    [InlineData("""{"game":{"armyListId":"beasts","turn":1,"units":[{"id":"00000000-0000-0000-0000-000000000001","unitId":"badger","number":1,"quality":"Regular","pins":0,"riftDice":[],"destroyed":false,"models":3,"lost":4}]},"basedOn":0}""")]
    public async Task Refuses_things_that_are_not_games(string json)
    {
        var response = await (await OwnerAsync()).PutAsync("/api/game", new StringContent(json, null, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
