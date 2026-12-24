using Kompanion.Core.Catalog;
using Kompanion.Core.Contracts;
using Kompanion.Data;
using Kompanion.Data.Catalog;
using Microsoft.EntityFrameworkCore;

namespace Kompanion.Api;

public static class CatalogEndpoints
{
    /// <summary>Army list and rulebook data, and the units' pictures, are Warlord Games' copyright and must only be served to signed-in players.</summary>
    public static void MapCatalog(this IEndpointRouteBuilder routes)
    {
        var catalog = routes.MapGroup("").RequireAuthorization();
        catalog.AddEndpointFilter((context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "private, no-store";
            return next(context);
        });

        catalog.MapGet("/weapons", (KompanionDbContext db) => db.Weapons.AsNoTracking().OrderBy(w => w.Page).ThenBy(w => w.Id).ToListAsync());

        var lists = catalog.MapGroup("/army-lists");

        lists.MapGet("/", (KompanionDbContext db) =>
            db.ArmyLists.OrderBy(l => l.Faction).Select(l => new ArmyListSummary(l.Id, l.Faction, l.Edition)).ToListAsync());

        lists.MapGet("/{id}", async (string id, KompanionDbContext db) =>
        {
            if (await db.ArmyLists.AsNoTracking().SingleOrDefaultAsync(l => l.Id == id) is not { } list)
            {
                return Results.NotFound();
            }

            var units = await db.Units.AsNoTracking()
                .Where(u => EF.Property<string>(u, KompanionDbContext.ArmyListId) == id)
                .OrderBy(u => u.Page).ThenBy(u => u.Name)
                .ToListAsync();
            var pictures = await db.Pictures
                .Where(p => p.ArmyListId == id)
                .ToDictionaryAsync(p => p.UnitId, p => new UnitPicture(p.Version, p.Credit, p.Width, p.Height));
            return Results.Ok(new ArmyList(list.Id, list.Faction, new SourceDocument(list.SourceUrl, list.Edition, list.SourceSha256), units, pictures));
        }).Produces<ArmyList>();

        lists.MapGet("/{id}/pictures/{unitId}", async (string id, string unitId, string? size, HttpContext context, KompanionDbContext db) =>
        {
            var picture = db.Pictures.Where(p => p.ArmyListId == id && p.UnitId == unitId);
            if (await (size == "small" ? picture.Select(p => p.Thumbnail) : picture.Select(p => p.Full)).SingleOrDefaultAsync() is not { } bytes)
            {
                return Results.NotFound();
            }

            // Only the player's own browser may keep it. A changed picture has a new address, and a withdrawn one is gone within a day.
            context.Response.Headers.CacheControl = "private, max-age=86400";
            return Results.Bytes(bytes, StoredPicture.ContentType);
        }).Produces(StatusCodes.Status200OK, contentType: StoredPicture.ContentType);
    }
}
