using System.Reflection;
using Kompanion.Core.Contracts;
using Kompanion.Data;

namespace Kompanion.Api;

public static class StatusEndpoint
{
    private static readonly TimeSpan DatabaseTimeout = TimeSpan.FromSeconds(5);

    public static void MapStatus(this IEndpointRouteBuilder routes) =>
        routes.MapGet("/status", async (
            IServiceProvider services,
            IConfiguration configuration,
            IHostEnvironment environment,
            CancellationToken cancellationToken) => new StatusResponse(
                "Konflikt '47 Kompanion",
                Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "unknown",
                configuration["RAILWAY_GIT_COMMIT_SHA"] is { Length: >= 7 } sha ? sha[..7] : null,
                environment.EnvironmentName,
                await GetDatabaseStatusAsync(services.GetService<KompanionDbContext>(), cancellationToken),
                // Without a database there are no accounts at all.
                services.GetService<KompanionDbContext>() is not null && configuration.IsOpenRegistration()))
            .WithName("GetStatus");

    private static async Task<DatabaseStatus> GetDatabaseStatusAsync(KompanionDbContext? db, CancellationToken cancellationToken)
    {
        if (db is null)
        {
            return DatabaseStatus.NotConfigured;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(DatabaseTimeout);
        try
        {
            return await db.Database.CanConnectAsync(timeout.Token) ? DatabaseStatus.Connected : DatabaseStatus.Unreachable;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return DatabaseStatus.Unreachable;
        }
    }
}
