using System.Security.Claims;
using System.Text.Json;
using Kompanion.Core.Contracts;
using Kompanion.Core.Play;
using Kompanion.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Kompanion.Api;

public static class GameEndpoints
{
    private const int MaxUnits = 200;
    private const int MaxRiftDice = 20;
    private const int MaxModels = 100;

    public static void MapGame(this IEndpointRouteBuilder routes)
    {
        var game = routes.MapGroup("/game").RequireAuthorization();

        // 204 when the caller already has the latest, which is most of the time.
        game.MapGet("/", async (long? known, ClaimsPrincipal user, KompanionDbContext db) =>
        {
            var saved = await FindAsync(db, PlayerId(user));
            return saved.Revision == known ? Results.NoContent() : Results.Ok(saved);
        });

        game.MapPut("/", SaveAsync).WithMetadata(new RequestSizeLimitAttribute(256 * 1024));
    }

    private static string PlayerId(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier)!;

    private static async Task<SavedGame> FindAsync(KompanionDbContext db, string playerId) =>
        await db.Games.AsNoTracking().SingleOrDefaultAsync(g => g.PlayerId == playerId) is { } row
            ? new SavedGame(row.Game is null ? null : JsonSerializer.Deserialize<Game>(row.Game, JsonSerializerOptions.Web), row.Revision)
            : new SavedGame(null, 0);

    private static async Task<IResult> SaveAsync(SaveGameRequest request, ClaimsPrincipal user, KompanionDbContext db)
    {
        if (request.Game is { } game && !IsReasonable(game))
        {
            return Results.Problem("That is not a game.", statusCode: StatusCodes.Status400BadRequest);
        }

        var playerId = PlayerId(user);
        var json = request.Game is null ? null : JsonSerializer.Serialize(request.Game, JsonSerializerOptions.Web);
        var now = DateTimeOffset.UtcNow;

        await db.Database.ExecuteSqlAsync(
            $"""INSERT INTO "Games" ("PlayerId", "Revision", "UpdatedAt") VALUES ({playerId}, 0, {now}) ON CONFLICT DO NOTHING""");

        // Checking and saving in one statement means two devices saving at once cannot both succeed.
        var saved = await db.Games.Where(g => g.PlayerId == playerId && g.Revision == request.BasedOn)
            .ExecuteUpdateAsync(set => set
                .SetProperty(g => g.Game, json)
                .SetProperty(g => g.Revision, request.BasedOn + 1)
                .SetProperty(g => g.UpdatedAt, now));

        return saved == 1
            ? Results.Ok(new SavedGame(request.Game, request.BasedOn + 1))
            : Results.Conflict(await FindAsync(db, playerId));
    }

    // JSON can leave out anything, whatever the types say.
    private static bool IsReasonable(Game game) =>
        game is { ArmyListId.Length: > 0 and <= 100, Turn: >= 1 and <= Game.LastTurn }
        && AreReasonable(game.Units)
        && game.Opponent is null or { ArmyListId.Length: > 0 and <= 100 }
        && (game.Opponent is null || AreReasonable(game.Opponent.Units));

    private static bool AreReasonable(IReadOnlyList<GameUnit>? units) =>
        units is { Count: <= MaxUnits }
        && units.All(u => u is { UnitId.Length: > 0 and <= 200, Quality.Length: > 0 and <= 50, Pins: >= 0, RiftDice.Count: <= MaxRiftDice, Models: >= 0 and <= MaxModels, Lost: >= 0 }
            && u.Lost <= u.Models);
}
