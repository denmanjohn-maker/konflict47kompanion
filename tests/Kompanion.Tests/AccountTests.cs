using System.Net;
using System.Net.Http.Json;
using Kompanion.Core.Catalog;
using Kompanion.Core.Contracts;
using Kompanion.Data;
using Kompanion.Data.Accounts;
using Kompanion.Data.Catalog;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace Kompanion.Tests;

public class AccountTests : IAsyncLifetime
{
    private const string OwnerCode = "the-owner-code";
    private const string Password = "correct horse";

    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18").Build();
    private WebApplicationFactory<Program> app = null!;

    public async Task InitializeAsync()
    {
        await postgres.StartAsync();
        var db = new Npgsql.NpgsqlConnectionStringBuilder(postgres.GetConnectionString());
        app = new WebApplicationFactory<Program>().WithWebHostBuilder(host => host
            .UseSetting("DATABASE_URL", $"postgresql://{db.Username}:{db.Password}@{db.Host}:{db.Port}/{db.Database}")
            .UseSetting("OWNER_CODE", OwnerCode)
            .ConfigureTestServices(services => services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero)));
    }

    public async Task DisposeAsync()
    {
        await app.DisposeAsync();
        await postgres.DisposeAsync();
    }

    private static Task<HttpResponseMessage> RegisterAsync(HttpClient client, string email, string code, string password = Password) =>
        client.PostAsJsonAsync("/api/account/register", new RegisterRequest(email, password, code));

    private async Task<HttpClient> OwnerAsync()
    {
        var client = app.CreateClient();
        (await RegisterAsync(client, "owner@example.com", OwnerCode)).EnsureSuccessStatusCode();
        return client;
    }

    private static async Task<CreatedInviteResponse> InviteAsync(HttpClient owner)
    {
        var response = await owner.PostAsJsonAsync("/api/invites", new CreateInviteRequest("Sam"));
        return (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<CreatedInviteResponse>())!;
    }

    private async Task InDatabaseAsync(Func<KompanionDbContext, Task> action)
    {
        await using var scope = app.Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<KompanionDbContext>());
    }

    [Fact]
    public async Task Owner_code_works_once_and_makes_an_owner()
    {
        var owner = await OwnerAsync();
        Assert.True((await owner.GetFromJsonAsync<AccountResponse>("/api/account"))!.IsOwner);

        Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync(app.CreateClient(), "second@example.com", OwnerCode)).StatusCode);
    }

    [Fact]
    public async Task An_invite_makes_one_ordinary_account()
    {
        var invite = await InviteAsync(await OwnerAsync());

        // A rejected password does not use up the invite.
        Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync(app.CreateClient(), "sam@example.com", invite.Code, "short")).StatusCode);

        var sam = app.CreateClient();
        (await RegisterAsync(sam, "sam@example.com", invite.Code)).EnsureSuccessStatusCode();
        Assert.Equal(new AccountResponse("sam@example.com", false), await sam.GetFromJsonAsync<AccountResponse>("/api/account"));

        Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync(app.CreateClient(), "other@example.com", invite.Code)).StatusCode);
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

        foreach (var code in new[] { cancelled.Code, "old", "invented", "" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync(app.CreateClient(), "sam@example.com", code)).StatusCode);
        }
    }

    [Fact]
    public async Task Signs_in_and_out_and_locks_after_repeated_wrong_passwords()
    {
        await OwnerAsync();
        var client = app.CreateClient();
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
        var sam = app.CreateClient();
        (await RegisterAsync(sam, "sam@example.com", (await InviteAsync(owner)).Code)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Forbidden, (await sam.GetAsync("/api/players")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await sam.PostAsJsonAsync("/api/invites", new CreateInviteRequest("Friend"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync("/api/invites")).StatusCode);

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

        foreach (var path in new[] { "/api/army-lists", "/api/army-lists/beasts" })
        {
            var refused = await app.CreateClient().GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
            Assert.DoesNotContain("Badger", await refused.Content.ReadAsStringAsync());
        }

        Assert.Equal([new ArmyListSummary("beasts", "Test Beasts", "First")], await owner.GetFromJsonAsync<List<ArmyListSummary>>("/api/army-lists"));
        var response = await owner.GetAsync("/api/army-lists/beasts");
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Equivalent(badger, Assert.Single((await response.Content.ReadFromJsonAsync<ArmyList>())!.Units), strict: true);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/api/army-lists/nope")).StatusCode);
    }

    [Fact]
    public async Task The_sign_in_cookie_is_locked_down_in_production()
    {
        using var production = app.WithWebHostBuilder(host => host.UseEnvironment("Production"));
        var response = await RegisterAsync(production.CreateClient(), "owner@example.com", OwnerCode);

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie")).ToLowerInvariant();
        Assert.Contains("httponly", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("samesite=strict", cookie);
    }
}
