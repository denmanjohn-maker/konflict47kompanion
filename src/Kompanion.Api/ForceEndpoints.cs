using System.Security.Claims;
using System.Text.Json;
using Kompanion.Core.Contracts;
using Kompanion.Core.Forces;
using Kompanion.Data;
using Kompanion.Data.Accounts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Kompanion.Api;

public static class ForceEndpoints
{
    private const int MaxForces = 100;
    private const int MaxEntries = 200;
    private const int MaxChoices = 50;

    public static void MapForces(this IEndpointRouteBuilder routes)
    {
        var forces = routes.MapGroup("/forces").RequireAuthorization();

        forces.MapGet("/", async (ClaimsPrincipal user, KompanionDbContext db) =>
        {
            var playerId = PlayerId(user);
            var rows = await db.Forces.AsNoTracking().Where(f => f.PlayerId == playerId).OrderByDescending(f => f.UpdatedAt).ToListAsync();
            return rows.Select(ToSaved).ToList();
        });

        forces.MapPut("/{id:guid}", SaveAsync).WithMetadata(new RequestSizeLimitAttribute(512 * 1024));

        forces.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal user, KompanionDbContext db) =>
        {
            var playerId = PlayerId(user);
            return await db.Forces.Where(f => f.PlayerId == playerId && f.Id == id).ExecuteDeleteAsync() > 0 ? Results.NoContent() : Results.NotFound();
        });
    }

    private static string PlayerId(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier)!;

    private static SavedForce ToSaved(PlayerForce row) => new(JsonSerializer.Deserialize<Force>(row.Force, JsonSerializerOptions.Web)!, row.Revision);

    private static async Task<IResult> SaveAsync(Guid id, SaveForceRequest request, ClaimsPrincipal user, KompanionDbContext db)
    {
        if (request.Force is not { } force || force.Id != id || !IsReasonable(force))
        {
            return Results.Problem("That is not an army list.", statusCode: StatusCodes.Status400BadRequest);
        }

        var playerId = PlayerId(user);
        var json = JsonSerializer.Serialize(force, JsonSerializerOptions.Web);
        var now = DateTimeOffset.UtcNow;
        int saved;

        if (request.BasedOn == 0)
        {
            if (await db.Forces.CountAsync(f => f.PlayerId == playerId) >= MaxForces)
            {
                return Results.Problem($"You can keep {MaxForces} lists. Delete one first.", statusCode: StatusCodes.Status400BadRequest);
            }

            saved = await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO "Forces" ("PlayerId", "Id", "Force", "Revision", "UpdatedAt")
                VALUES ({playerId}, {id}, {json}::jsonb, 1, {now}) ON CONFLICT DO NOTHING
                """);
        }
        else
        {
            saved = await db.Forces.Where(f => f.PlayerId == playerId && f.Id == id && f.Revision == request.BasedOn)
                .ExecuteUpdateAsync(set => set
                    .SetProperty(f => f.Force, json)
                    .SetProperty(f => f.Revision, request.BasedOn + 1)
                    .SetProperty(f => f.UpdatedAt, now));
        }

        if (saved == 1)
        {
            return Results.Ok(new SavedForce(force, request.BasedOn + 1));
        }

        return await db.Forces.AsNoTracking().SingleOrDefaultAsync(f => f.PlayerId == playerId && f.Id == id) is { } current
            ? Results.Conflict(ToSaved(current))
            : Results.NotFound();
    }

    // JSON can leave out anything, whatever the types say.
    private static bool IsReasonable(Force force) =>
        force is { Name.Length: > 0 and <= 100, ArmyListId.Length: > 0 and <= 100, PointsLimit: >= 0 and <= 100_000, Entries.Count: <= MaxEntries }
        && force.Entries.All(e => e is { UnitId.Length: > 0 and <= 200, Quality.Length: > 0 and <= 50, Choices.Count: <= MaxChoices }
            && e.Choices.All(c => c is { Option.Length: > 0 and <= 500, Count: > 0 and <= 100 }));
}
