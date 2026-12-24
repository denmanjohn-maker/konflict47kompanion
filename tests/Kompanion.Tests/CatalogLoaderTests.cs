using Kompanion.Core.Catalog;
using Kompanion.Data;
using Kompanion.Data.Catalog;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace Kompanion.Tests;

public class CatalogLoaderTests : IAsyncLifetime
{
    private static readonly DateTimeOffset ImportedAt = new(2026, 12, 17, 0, 0, 0, TimeSpan.Zero);

    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18").Build();

    public async Task InitializeAsync()
    {
        await postgres.StartAsync();
        await using var db = Open();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => postgres.DisposeAsync().AsTask();

    private KompanionDbContext Open() =>
        new(new DbContextOptionsBuilder<KompanionDbContext>().UseNpgsql(postgres.GetConnectionString()).Options);

    private static Unit Badger(string id, int points = 50) => new(
        id, "Rocket Badger", 3, "Beasts", null, "Beast Team", "2 Badgers", "40mm",
        ["1x Rocket"], [new WeaponProfile("Rocket", "12\"", "1", "+3", "Assault")], [new Movement(null, "6\"", "12\"")], [new Profile("Regular", points, "4+", 9)],
        [new SpecialRule("Grumpy", true)], null, new RiftUnit(null, 1, null, ["Dig In!"], null, "Lose Fast"),
        [new UnitOption("Add Bells", null, [new OptionCost(null, 5, true)], false, new OptionLimit(2, "squad"))], [], null, null);

    private static ArmyList List(string id, string edition, params Unit[] units) =>
        new(id, "Test Beasts", new SourceDocument("https://example.com/list.pdf", edition, "abc"), units);

    private async Task<CatalogChanges> LoadAsync(ArmyList list)
    {
        await using var db = Open();
        return await CatalogLoader.LoadAsync(db, list, ImportedAt);
    }

    [Fact]
    public async Task Loads_replaces_and_removes_without_touching_other_lists()
    {
        await LoadAsync(List("other", "First", Badger("a")));

        var first = await LoadAsync(List("beasts", "First", Badger("a"), Badger("b"), Badger("c")));
        Assert.Equal((3, 0, 0), (first.Added, first.Updated, first.Removed.Count));

        var repeat = await LoadAsync(List("beasts", "First", Badger("a"), Badger("b"), Badger("c")));
        Assert.Equal((0, 0, 0), (repeat.Added, repeat.Updated, repeat.Removed.Count));

        var second = await LoadAsync(List("beasts", "Second", Badger("a"), Badger("b", points: 55), Badger("d")));
        Assert.Equal((1, 1), (second.Added, second.Updated));
        Assert.Equal(["c"], second.Removed);

        await using var db = Open();
        Assert.Equal("Second", (await db.ArmyLists.SingleAsync(l => l.Id == "beasts")).Edition);
        var units = await db.Units.Where(u => EF.Property<string>(u, KompanionDbContext.ArmyListId) == "beasts").OrderBy(u => u.Id).ToListAsync();
        Assert.Equal(["a", "b", "d"], units.Select(u => u.Id));
        Assert.Equivalent(Badger("b", points: 55), units[1], strict: true);
        Assert.Equal(4, await db.Units.CountAsync());
    }

    [Fact]
    public async Task Pictures_match_what_was_loaded_and_go_with_their_unit()
    {
        static StoredPicture Picture(string army, string unit, string version = "one") => new()
        {
            ArmyListId = army, UnitId = unit, Full = [1, 2], Thumbnail = [1], Width = 20, Height = 10, Version = version, Credit = "By Sam",
        };

        async Task<CatalogChanges> LoadPicturesAsync(string army, params StoredPicture[] pictures)
        {
            await using var loading = Open();
            return await CatalogLoader.LoadPicturesAsync(loading, army, pictures);
        }

        await LoadAsync(List("other", "First", Badger("a")));
        await LoadAsync(List("beasts", "First", Badger("a"), Badger("b"), Badger("c")));
        await LoadPicturesAsync("other", Picture("other", "a"));

        var first = await LoadPicturesAsync("beasts", Picture("beasts", "a"), Picture("beasts", "b"));
        Assert.Equal((2, 0, 0), (first.Added, first.Updated, first.Removed.Count));

        var second = await LoadPicturesAsync("beasts", Picture("beasts", "b", version: "two"), Picture("beasts", "c"));
        Assert.Equal((1, 1), (second.Added, second.Updated));
        Assert.Equal(["a"], second.Removed);

        // A new edition keeps the pictures of the units that are still in it.
        await LoadAsync(List("beasts", "Second", Badger("a"), Badger("b", points: 55)));

        await using var db = Open();
        Assert.Equal(["beasts b two", "other a one"], await db.Pictures.OrderBy(p => p.ArmyListId).Select(p => p.ArmyListId + " " + p.UnitId + " " + p.Version).ToListAsync());
    }

    [Fact]
    public async Task Weapons_are_added_changed_and_removed_to_match_the_charts()
    {
        static Weapon Row(string id, string shots = "1") => new(id, "Natural Weapons", id, null, "6\"", shots, "–", "", false, 300);

        async Task<CatalogChanges> LoadWeaponsAsync(params Weapon[] weapons)
        {
            await using var loading = Open();
            return await CatalogLoader.LoadWeaponsAsync(loading, weapons);
        }

        var first = await LoadWeaponsAsync(Row("claw"), Row("tooth"), Row("tail"));
        Assert.Equal((3, 0, 0), (first.Added, first.Updated, first.Removed.Count));

        var second = await LoadWeaponsAsync(Row("claw"), Row("tooth", shots: "2"), Row("horn"));
        Assert.Equal((1, 1), (second.Added, second.Updated));
        Assert.Equal(["tail"], second.Removed);

        await using var db = Open();
        Assert.Equal([Row("claw"), Row("horn"), Row("tooth", shots: "2")], await db.Weapons.OrderBy(w => w.Id).ToListAsync());
    }
}
