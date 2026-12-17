using System.Net;
using System.Net.Http.Json;
using Kompanion.Core.Contracts;
using Kompanion.Core.Forces;

namespace Kompanion.Tests;

public class SavedForceTests : AppWithDatabase
{
    private static Force Sample()
    {
        var force = Force.New("Badgers 1000", "beasts").Add("badger", "Regular");
        return force.Change(force.Entries[0].Choose("Add Bells", 2).Choose("Hat or Cape", 1, "Cape"));
    }

    private static Task<HttpResponseMessage> SaveAsync(HttpClient client, Force force, long basedOn) =>
        client.PutAsJsonAsync($"/api/forces/{force.Id}", new SaveForceRequest(force, basedOn));

    private static async Task<List<SavedForce>> AllAsync(HttpClient client) => (await client.GetFromJsonAsync<List<SavedForce>>("/api/forces"))!;

    [Fact]
    public async Task Lists_are_saved_changed_and_deleted()
    {
        var client = await OwnerAsync();
        var force = Sample();
        (await SaveAsync(client, force, 0)).EnsureSuccessStatusCode();
        Assert.Equivalent(new SavedForce(force, 1), Assert.Single(await AllAsync(client)), strict: true);

        (await SaveAsync(client, force with { Name = "Renamed" }, 1)).EnsureSuccessStatusCode();
        Assert.Equal(("Renamed", 2), ((await AllAsync(client))[0].Force.Name, (await AllAsync(client))[0].Revision));

        (await client.DeleteAsync($"/api/forces/{force.Id}")).EnsureSuccessStatusCode();
        Assert.Empty(await AllAsync(client));
        Assert.Equal(HttpStatusCode.NotFound, (await SaveAsync(client, force, 2)).StatusCode);
    }

    [Fact]
    public async Task An_old_copy_cannot_overwrite_a_newer_one()
    {
        var client = await OwnerAsync();
        var force = Sample();
        await SaveAsync(client, force, 0);
        await SaveAsync(client, force with { Name = "Newer" }, 1);

        foreach (var basedOn in new[] { 0, 1 })
        {
            var refused = await SaveAsync(client, force with { Name = "Older" }, basedOn);
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            Assert.Equal("Newer", (await refused.Content.ReadFromJsonAsync<SavedForce>())!.Force.Name);
        }
    }

    [Fact]
    public async Task Players_cannot_reach_each_others_lists()
    {
        var owner = await OwnerAsync();
        var force = Sample();
        await SaveAsync(owner, force, 0);
        var sam = await PlayerAsync(owner, "sam@example.com");

        Assert.Empty(await AllAsync(sam));
        Assert.Equal(HttpStatusCode.NotFound, (await SaveAsync(sam, force with { Name = "Stolen" }, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await sam.DeleteAsync($"/api/forces/{force.Id}")).StatusCode);
        // The same id is simply a different list for someone else.
        (await SaveAsync(sam, force with { Name = "Sam's" }, 0)).EnsureSuccessStatusCode();

        Assert.Equal("Badgers 1000", Assert.Single(await AllAsync(owner)).Force.Name);
        Assert.Equal(HttpStatusCode.Unauthorized, (await App.CreateClient().GetAsync("/api/forces")).StatusCode);
    }

    [Fact]
    public async Task Refuses_things_that_are_not_lists()
    {
        var client = await OwnerAsync();
        var force = Sample();

        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(client, force with { Name = "" }, 0)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(client, force with { Entries = null! }, 0)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/forces/{Guid.NewGuid()}", new SaveForceRequest(force, 0))).StatusCode);
    }
}
