using System.Text.Json;
using Kompanion.Core.Catalog;
using Kompanion.Data.Accounts;
using Kompanion.Data.Catalog;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kompanion.Data;

public class KompanionDbContext(DbContextOptions<KompanionDbContext> options) : IdentityUserContext<Player>(options), IDataProtectionKeyContext
{
    public DbSet<ImportedArmyList> ArmyLists => Set<ImportedArmyList>();

    public DbSet<Unit> Units => Set<Unit>();

    /// <summary>The rulebook's Weapons Charts.</summary>
    public DbSet<Weapon> Weapons => Set<Weapon>();

    public DbSet<StoredPicture> Pictures => Set<StoredPicture>();

    public DbSet<Invite> Invites => Set<Invite>();

    public DbSet<PlayerGame> Games => Set<PlayerGame>();

    public DbSet<PlayerForce> Forces => Set<PlayerForce>();

    public DbSet<CampaignRow> Campaigns => Set<CampaignRow>();

    public DbSet<LoggedGameRow> LoggedGames => Set<LoggedGameRow>();

    /// <summary>The keys that protect sign-in cookies, kept here so a redeploy does not sign everyone out.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<PlayerGame>(game =>
        {
            game.HasKey(g => g.PlayerId);
            game.HasOne<Player>().WithOne().HasForeignKey<PlayerGame>(g => g.PlayerId);
            game.Property(g => g.Game).HasColumnType("jsonb");
        });

        modelBuilder.Entity<PlayerForce>(force =>
        {
            force.HasKey(f => new { f.PlayerId, f.Id });
            force.HasOne<Player>().WithMany().HasForeignKey(f => f.PlayerId);
            force.Property(f => f.Force).HasColumnType("jsonb");
        });

        modelBuilder.Entity<CampaignRow>(campaign =>
        {
            campaign.HasKey(c => new { c.PlayerId, c.Id });
            campaign.HasOne<Player>().WithMany().HasForeignKey(c => c.PlayerId);
        });

        modelBuilder.Entity<LoggedGameRow>(game =>
        {
            game.HasKey(g => new { g.PlayerId, g.Id });
            game.HasOne<Player>().WithMany().HasForeignKey(g => g.PlayerId);
            game.Property(g => g.Result).HasConversion<string>();
        });

        modelBuilder.Entity<Invite>().HasIndex(i => i.CodeHash).IsUnique();

        modelBuilder.Entity<Weapon>().Ignore(w => w.Name);

        modelBuilder.Entity<Unit>(unit =>
        {
            unit.Property<string>(ArmyListId);
            // Both parts come from the source, so a unit keeps its key when a new edition is loaded.
            unit.HasKey(ArmyListId, nameof(Unit.Id));
            unit.HasOne<ImportedArmyList>().WithMany().HasForeignKey(ArmyListId);

            // Always read and written as part of the unit, never on their own.
            Json(unit.Property(u => u.StandardWeapons));
            Json(unit.Property(u => u.WeaponProfiles));
            Json(unit.Property(u => u.Movement));
            Json(unit.Property(u => u.Profiles));
            Json(unit.Property(u => u.SpecialRules));
            Json(unit.Property(u => u.Hero));
            Json(unit.Property(u => u.Rift));
            Json(unit.Property(u => u.Options));
            Json(unit.Property(u => u.Upgrades));
        });

        modelBuilder.Entity<StoredPicture>(picture =>
        {
            picture.HasKey(p => new { p.ArmyListId, p.UnitId });
            picture.HasOne<Unit>().WithOne().HasForeignKey<StoredPicture>(p => new { p.ArmyListId, p.UnitId });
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
