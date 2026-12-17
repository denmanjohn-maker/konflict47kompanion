using System.Text.Json;
using Kompanion.Data.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kompanion.Data;

public class KompanionDbContext(DbContextOptions<KompanionDbContext> options) : DbContext(options)
{
    public DbSet<ImportedArmyList> ArmyLists => Set<ImportedArmyList>();

    public DbSet<Unit> Units => Set<Unit>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Unit>(unit =>
        {
            unit.Property<string>(ArmyListId);
            // Both parts come from the source, so a unit keeps its key when a new edition is loaded.
            unit.HasKey(ArmyListId, nameof(Unit.Id));
            unit.HasOne<ImportedArmyList>().WithMany().HasForeignKey(ArmyListId);

            // Always read and written as part of the unit, never on their own.
            Json(unit.Property(u => u.StandardWeapons));
            Json(unit.Property(u => u.Movement));
            Json(unit.Property(u => u.Profiles));
            Json(unit.Property(u => u.SpecialRules));
            Json(unit.Property(u => u.Hero));
            Json(unit.Property(u => u.Rift));
            Json(unit.Property(u => u.Options));
            Json(unit.Property(u => u.Upgrades));
        });
    }

    /// <summary>The name of the unit's foreign key, which is not a property of <see cref="Unit"/>.</summary>
    public const string ArmyListId = "ArmyListId";

    private static void Json<T>(PropertyBuilder<T> property) => property
        .HasColumnType("jsonb")
        .HasConversion(
            value => Serialize(value),
            json => JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web)!,
            new ValueComparer<T>(
                (a, b) => Serialize(a) == Serialize(b),
                value => Serialize(value).GetHashCode(),
                value => value));

    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, JsonSerializerOptions.Web);
}
