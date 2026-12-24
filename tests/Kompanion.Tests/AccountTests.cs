using System.Net;
using System.Net.Http.Json;
using Kompanion.Api;
using Kompanion.Core.Catalog;
using Kompanion.Core.Contracts;
using Kompanion.Data.Accounts;
using Kompanion.Data.Catalog;
using Microsoft.AspNetCore.Hosting;

namespace Kompanion.Tests;

public class AccountTests : AppWithDatabase
{
    [Fact]
    public async Task Owner_code_works_once_and_makes_an_owner()
    {
        var owner = await OwnerAsync();
        Assert.True((await owner.GetFromJsonAsync<AccountResponse>("/api/account"))!.IsOwner);

        Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync(App.CreateClient(), "second@example.com", OwnerCode)).StatusCode);
    }

    [Fact]
    public async Task An_invite_makes_one_ordinary_account()
    {
        var invite = await InviteAsync(await OwnerAsync());

        // A rejected password does not use up the invite.
        Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync(App.CreateClient(), "sam@example.com", invite.Code, "short")).StatusCode);

        var sam = App.CreateClient();
        (await RegisterAsync(sam, "sam@example.com", invite.Code)).EnsureSuccessStatusCode();
        Assert.Equal(new AccountResponse("sam@example.com", false), await sam.GetFromJsonAsync<AccountResponse>("/api/account"));

        Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync(App.CreateClient(), "other@example.com", invite.Code)).StatusCode);
    }

    [Fact]
    public async Task Cancelled_expired_and_invented_invites_are_refused()
    {
        var owner = await OwnerAsync();
        var cancelled = await InviteAsync(owner);
        (await owner.DeleteAsync($"/api/invites/{cancelled.Invite.Id}")).EnsureSuccessStatusCode();
        await InDatabaseAsync(async db =>
        {
            db.Invites.Add(new Invite { CodeHash = Invite.Hash("old"), For = "Sam", ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1) });
            await db.SaveChangesAsync();
        });

        foreach (var code in new[] { cancelled.Code, "old", "invented" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync(App.CreateClient(), "sam@example.com", code)).StatusCode);
        }
    }

    [Fact]
    public async Task Anyone_can_register_without_an_invite()
    {
        await OwnerAsync();
        Assert.True((await App.CreateClient().GetFromJsonAsync<StatusResponse>("/api/status"))!.OpenRegistration);

        var sam = App.CreateClient();
        (await RegisterAsync(sam, "sam@example.com", "")).EnsureSuccessStatusCode();
        Assert.Equal(new AccountResponse("sam@example.com", false), await sam.GetFromJsonAsync<AccountResponse>("/api/account"));
        (await sam.GetAsync("/api/army-lists")).EnsureSuccessStatusCode();

        // The same email cannot be taken twice.
        Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync(App.CreateClient(), "sam@example.com", "")).StatusCode);
    }

    [Fact]
    public async Task Open_registration_stops_after_the_hourly_allowance()
    {
        // The owner comes first, because the owner code only works while there are no accounts. It does not count.
        var owner = await OwnerAsync();
        for (var i = 0; i < AccountEndpoints.OpenRegistrations.PerHour; i++)
        {
            (await RegisterAsync(App.CreateClient(), $"player{i}@example.com", "")).EnsureSuccessStatusCode();
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await RegisterAsync(App.CreateClient(), "late@example.com", "")).StatusCode);

        // The refused account was not created, and an invite still works.
        Assert.DoesNotContain((await owner.GetFromJsonAsync<List<PlayerResponse>>("/api/players"))!, p => p.Email == "late@example.com");
        (await RegisterAsync(App.CreateClient(), "late@example.com", (await InviteAsync(owner)).Code)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Invite_only_refuses_registration_without_an_invite()
    {
        using var closed = App.WithWebHostBuilder(host => host.UseSetting(AccountEndpoints.InviteOnlySetting, "true"));
        var owner = closed.CreateClient();
        (await RegisterAsync(owner, "owner@example.com", OwnerCode)).EnsureSuccessStatusCode();
        Assert.False((await closed.CreateClient().GetFromJsonAsync<StatusResponse>("/api/status"))!.OpenRegistration);

        Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync(closed.CreateClient(), "sam@example.com", "")).StatusCode);
        (await RegisterAsync(closed.CreateClient(), "sam@example.com", (await InviteAsync(owner)).Code)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Signs_in_and_out_and_locks_after_repeated_wrong_passwords()
    {
        await OwnerAsync();
        var client = App.CreateClient();
        Task<HttpResponseMessage> SignIn(string password) =>
            client.PostAsJsonAsync("/api/account/sign-in", new SignInRequest("owner@example.com", password));

        (await SignIn(Password)).EnsureSuccessStatusCode();
        (await client.GetAsync("/api/account")).EnsureSuccessStatusCode();
        (await client.PostAsync("/api/account/sign-out", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/account")).StatusCode);

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn("wrong password")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(Password)).StatusCode);
    }

    [Fact]
    public async Task Only_the_owner_manages_players_and_a_removed_player_is_signed_out()
    {
        var owner = await OwnerAsync();
        var sam = App.CreateClient();
        (await RegisterAsync(sam, "sam@example.com", (await InviteAsync(owner)).Code)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Forbidden, (await sam.GetAsync("/api/players")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await sam.PostAsJsonAsync("/api/invites", new CreateInviteRequest("Friend"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await App.CreateClient().GetAsync("/api/invites")).StatusCode);

        var players = (await owner.GetFromJsonAsync<List<PlayerResponse>>("/api/players"))!;
        Assert.Equal(HttpStatusCode.NotFound, (await owner.DeleteAsync($"/api/players/{players.Single(p => p.IsOwner).Id}")).StatusCode);
        (await owner.DeleteAsync($"/api/players/{players.Single(p => !p.IsOwner).Id}")).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await sam.GetAsync("/api/account")).StatusCode);
    }

    [Fact]
    public async Task Units_are_only_served_to_signed_in_players()
    {
        var owner = await OwnerAsync();
        var badger = new Unit("badger", "Badger", 3, "Beasts", null, "Beast", null, null, ["Claw"], [], [], [new Profile("Regular", 5, "4+", 9)], [], null, null, [], [], null, null);
        await InDatabaseAsync(db => CatalogLoader.LoadAsync(
            db, new ArmyList("beasts", "Test Beasts", new SourceDocument("https://example.com", "First", "abc"), [badger]), DateTimeOffset.UtcNow));

        var claw = new Weapon("claw", "Natural Weapons", "Claw", null, "1\"", "2", "+1", "Assault", false, 300);
        await InDatabaseAsync(db => CatalogLoader.LoadWeaponsAsync(db, [claw]));

        foreach (var path in new[] { "/api/army-lists", "/api/army-lists/beasts", "/api/weapons" })
        {
            var refused = await App.CreateClient().GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
            var body = await refused.Content.ReadAsStringAsync();
            Assert.DoesNotContain("Badger", body);
            Assert.DoesNotContain("Claw", body);
        }

        var weapons = await owner.GetAsync("/api/weapons");
        Assert.True(weapons.Headers.CacheControl!.NoStore);
        Assert.Equal([claw], await weapons.Content.ReadFromJsonAsync<List<Weapon>>());

        Assert.Equal([new ArmyListSummary("beasts", "Test Beasts", "First")], await owner.GetFromJsonAsync<List<ArmyListSummary>>("/api/army-lists"));
        var response = await owner.GetAsync("/api/army-lists/beasts");
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Equivalent(badger, Assert.Single((await response.Content.ReadFromJsonAsync<ArmyList>())!.Units), strict: true);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/api/army-lists/nope")).StatusCode);
    }

    [Fact]
    public async Task Pictures_are_only_served_to_signed_in_players()
    {
        var owner = await OwnerAsync();
        var badger = new Unit("badger", "Badger", 3, "Beasts", null, "Beast", null, null, ["Claw"], [], [], [new Profile("Regular", 5, "4+", 9)], [], null, null, [], [], null, null);
        await InDatabaseAsync(db => CatalogLoader.LoadAsync(
            db, new ArmyList("beasts", "Test Beasts", new SourceDocument("https://example.com", "First", "abc"), [badger]), DateTimeOffset.UtcNow));
        await InDatabaseAsync(db => CatalogLoader.LoadPicturesAsync(db, "beasts", [new StoredPicture
        {
            ArmyListId = "beasts", UnitId = "badger", Full = [1, 2, 3], Thumbnail = [4], Width = 20, Height = 10, Version = "abc", Credit = "By Sam",
        }]));

        const string path = "/api/army-lists/beasts/pictures/badger";
        Assert.Equal(HttpStatusCode.Unauthorized, (await App.CreateClient().GetAsync(path)).StatusCode);

        var full = await owner.GetAsync(path);
        Assert.Equal("image/webp", full.Content.Headers.ContentType!.MediaType);
        Assert.Equal([1, 2, 3], await full.Content.ReadAsByteArrayAsync());
        Assert.Equal([4], await owner.GetByteArrayAsync(path + "?size=small"));
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/api/army-lists/beasts/pictures/stoat")).StatusCode);

        var list = await owner.GetFromJsonAsync<ArmyList>("/api/army-lists/beasts");
        Assert.Equal(new UnitPicture("abc", "By Sam", 20, 10), Assert.Single(list!.Pictures!).Value);
    }

    [Fact]
    public async Task The_sign_in_cookie_is_locked_down_in_production()
    {
        using var production = App.WithWebHostBuilder(host => host.UseEnvironment("Production"));
        var response = await RegisterAsync(production.CreateClient(), "owner@example.com", OwnerCode);

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie")).ToLowerInvariant();
        Assert.Contains("httponly", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("samesite=strict", cookie);
    }
}
