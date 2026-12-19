using Kompanion.Core.Catalog;
using Kompanion.Core.Contracts;
using Kompanion.Data;
using Microsoft.EntityFrameworkCore;

namespace Kompanion.Api;

public static class CatalogEndpoints
{
    /// <summary>Army list and rulebook data is Warlord Games' copyright and must only be served to signed-in players.</summary>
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
            return Results.Ok(new ArmyList(list.Id, list.Faction, new SourceDocument(list.SourceUrl, list.Edition, list.SourceSha256), units));
        }).Produces<ArmyList>();
    }
}
