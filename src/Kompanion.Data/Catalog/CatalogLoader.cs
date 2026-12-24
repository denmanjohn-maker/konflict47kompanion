using Kompanion.Core.Catalog;
using Microsoft.EntityFrameworkCore;

namespace Kompanion.Data.Catalog;

public record CatalogChanges(int Added, int Updated, IReadOnlyList<string> Removed);

public static class CatalogLoader
{
    /// <summary>Makes the database match one extracted army list. Other army lists are left alone.</summary>
    public static async Task<CatalogChanges> LoadAsync(
        KompanionDbContext db, ArmyList list, DateTimeOffset importedAt, CancellationToken cancellationToken = default)
    {
        var header = await db.ArmyLists.FindAsync([list.Id], cancellationToken);
        if (header is null)
        {
            db.ArmyLists.Add(new ImportedArmyList
            {
                Id = list.Id,
                Faction = list.Faction,
                Edition = list.Source.Edition,
                SourceUrl = list.Source.Url,
                SourceSha256 = list.Source.Sha256,
                ImportedAt = importedAt,
            });
        }
        else
        {
            header.Faction = list.Faction;
            header.Edition = list.Source.Edition;
            header.SourceUrl = list.Source.Url;
            header.SourceSha256 = list.Source.Sha256;
            header.ImportedAt = importedAt;
        }

        var existing = await db.Units
            .Where(u => EF.Property<string>(u, KompanionDbContext.ArmyListId) == list.Id)
            .ToDictionaryAsync(u => u.Id, cancellationToken);

        foreach (var unit in list.Units)
        {
            if (existing.Remove(unit.Id, out var current))
            {
                db.Entry(current).CurrentValues.SetValues(unit);
            }
            else
            {
                db.Entry(unit).Property(KompanionDbContext.ArmyListId).CurrentValue = list.Id;
                db.Units.Add(unit);
            }
        }

        db.Units.RemoveRange(existing.Values);

        db.ChangeTracker.DetectChanges();
        var entries = db.ChangeTracker.Entries<Unit>().ToList();
        var changes = new CatalogChanges(
            entries.Count(e => e.State == EntityState.Added),
            entries.Count(e => e.State == EntityState.Modified),
            existing.Keys.Order().ToList());

        // One SaveChanges is one transaction: a failed load leaves the previous edition in place.
        await db.SaveChangesAsync(cancellationToken);
        return changes;
    }

    /// <summary>Makes the database match the rulebook's Weapons Charts.</summary>
    public static async Task<CatalogChanges> LoadWeaponsAsync(
        KompanionDbContext db, IReadOnlyList<Weapon> weapons, CancellationToken cancellationToken = default)
    {
        var existing = await db.Weapons.ToDictionaryAsync(w => w.Id, cancellationToken);
        foreach (var weapon in weapons)
        {
            if (existing.Remove(weapon.Id, out var current))
            {
                db.Entry(current).CurrentValues.SetValues(weapon);
            }
            else
            {
                db.Weapons.Add(weapon);
            }
        }

        db.Weapons.RemoveRange(existing.Values);

        db.ChangeTracker.DetectChanges();
        var entries = db.ChangeTracker.Entries<Weapon>().ToList();
        var changes = new CatalogChanges(
            entries.Count(e => e.State == EntityState.Added),
            entries.Count(e => e.State == EntityState.Modified),
            existing.Keys.Order().ToList());

        await db.SaveChangesAsync(cancellationToken);
        return changes;
    }

    /// <summary>Makes one army list's pictures match the ones given. Units without one lose theirs.</summary>
    public static async Task<CatalogChanges> LoadPicturesAsync(
        KompanionDbContext db, string armyListId, IReadOnlyList<StoredPicture> pictures, CancellationToken cancellationToken = default)
    {
        var existing = await db.Pictures.Where(p => p.ArmyListId == armyListId).ToDictionaryAsync(p => p.UnitId, cancellationToken);
        foreach (var picture in pictures)
        {
            if (existing.Remove(picture.UnitId, out var current))
            {
                db.Entry(current).CurrentValues.SetValues(picture);
            }
            else
            {
                db.Pictures.Add(picture);
            }
        }

        db.Pictures.RemoveRange(existing.Values);

        db.ChangeTracker.DetectChanges();
        var entries = db.ChangeTracker.Entries<StoredPicture>().ToList();
        var changes = new CatalogChanges(
            entries.Count(e => e.State == EntityState.Added),
            entries.Count(e => e.State == EntityState.Modified),
            existing.Keys.Order().ToList());

        await db.SaveChangesAsync(cancellationToken);
        return changes;
    }
}
