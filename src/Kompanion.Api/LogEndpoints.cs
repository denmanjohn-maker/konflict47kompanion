using System.Security.Claims;
using Kompanion.Core.Log;
using Kompanion.Core.Play;
using Kompanion.Data;
using Kompanion.Data.Accounts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Kompanion.Api;

public static class LogEndpoints
{
    private const int MaxCampaigns = 200;
    private const int MaxGames = 5000;
    private const int MaxNotes = 5000;
    private const int MaxText = 100;
    private const int MaxScore = 100_000;

    public static void MapLog(this IEndpointRouteBuilder routes)
    {
        var log = routes.MapGroup("/log").RequireAuthorization().WithMetadata(new RequestSizeLimitAttribute(64 * 1024));
        log.MapGet("/", GetAsync);
        log.MapPut("/campaigns/{id:guid}", SaveCampaignAsync);
        log.MapDelete("/campaigns/{id:guid}", DeleteCampaignAsync);
        log.MapPut("/games/{id:guid}", SaveGameAsync);
        log.MapDelete("/games/{id:guid}", async (Guid id, ClaimsPrincipal user, KompanionDbContext db) =>
        {
            var playerId = PlayerId(user);
            return await db.LoggedGames.Where(g => g.PlayerId == playerId && g.Id == id).ExecuteDeleteAsync() > 0 ? Results.NoContent() : Results.NotFound();
        });
    }

    private static string PlayerId(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier)!;

    private static async Task<GameLog> GetAsync(ClaimsPrincipal user, KompanionDbContext db)
    {
        var playerId = PlayerId(user);
        return new GameLog(
            await db.Campaigns.Where(c => c.PlayerId == playerId).OrderBy(c => c.Name).Select(c => new Campaign(c.Id, c.Name, c.Notes)).ToListAsync(),
            await db.LoggedGames.Where(g => g.PlayerId == playerId).OrderByDescending(g => g.PlayedOn).ThenByDescending(g => g.LoggedAt)
                .Select(g => new LoggedGame(
                    g.Id, g.CampaignId, g.PlayedOn, g.Result, g.ArmyListId, g.Opponent, g.OpponentArmyListId,
                    g.Scenario, g.Score, g.OpponentScore, g.Turns, g.Notes))
                .ToListAsync());
    }

    private static async Task<IResult> SaveCampaignAsync(Guid id, Campaign campaign, ClaimsPrincipal user, KompanionDbContext db)
    {
        if (campaign.Id != id || campaign.Name is not { Length: > 0 and <= MaxText } || campaign.Notes?.Length > MaxNotes)
        {
            return Invalid($"A campaign needs a name of up to {MaxText} characters.");
        }

        var playerId = PlayerId(user);
        if (await db.Campaigns.FindAsync(playerId, id) is { } row)
        {
            (row.Name, row.Notes) = (campaign.Name, campaign.Notes);
        }
        else if (await db.Campaigns.CountAsync(c => c.PlayerId == playerId) >= MaxCampaigns)
        {
            return Invalid($"You can keep {MaxCampaigns} campaigns. Delete one first.");
        }
        else
        {
            db.Campaigns.Add(new CampaignRow { PlayerId = playerId, Id = id, Name = campaign.Name, Notes = campaign.Notes });
        }

        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    /// <summary>The games stay in the log, outside any campaign.</summary>
    private static async Task<IResult> DeleteCampaignAsync(Guid id, ClaimsPrincipal user, KompanionDbContext db)
    {
        var playerId = PlayerId(user);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.LoggedGames.Where(g => g.PlayerId == playerId && g.CampaignId == id).ExecuteUpdateAsync(set => set.SetProperty(g => g.CampaignId, (Guid?)null));
        var deleted = await db.Campaigns.Where(c => c.PlayerId == playerId && c.Id == id).ExecuteDeleteAsync();
        await transaction.CommitAsync();
        return deleted > 0 ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> SaveGameAsync(Guid id, LoggedGame game, ClaimsPrincipal user, KompanionDbContext db)
    {
        if (game.Id != id || !IsReasonable(game))
        {
            return Invalid("That game could not be logged. Check the details.");
        }

        var playerId = PlayerId(user);
        if (game.CampaignId is { } campaignId && !await db.Campaigns.AnyAsync(c => c.PlayerId == playerId && c.Id == campaignId))
        {
            return Invalid("That campaign no longer exists. Choose another.");
        }

        var row = await db.LoggedGames.FindAsync(playerId, id);
        if (row is null)
        {
            if (await db.LoggedGames.CountAsync(g => g.PlayerId == playerId) >= MaxGames)
            {
                return Invalid($"You can keep {MaxGames} games. Delete some first.");
            }

            row = new LoggedGameRow { PlayerId = playerId, Id = id, ArmyListId = game.ArmyListId, LoggedAt = DateTimeOffset.UtcNow };
            db.LoggedGames.Add(row);
        }

        db.Entry(row).CurrentValues.SetValues(game);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static IResult Invalid(string detail) => Results.Problem(detail, statusCode: StatusCodes.Status400BadRequest);

    private static bool IsReasonable(LoggedGame game) =>
        Enum.IsDefined(game.Result)
        && game.ArmyListId is { Length: > 0 and <= MaxText }
        && !(game.Opponent?.Length > MaxText || game.OpponentArmyListId?.Length > MaxText || game.Scenario?.Length > MaxText || game.Notes?.Length > MaxNotes)
        && game.Score is null or (>= 0 and <= MaxScore)
        && game.OpponentScore is null or (>= 0 and <= MaxScore)
        && game.Turns is null or (>= 1 and <= Game.LastTurn);
}
