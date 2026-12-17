using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Kompanion.Data;

public static class DataServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="KompanionDbContext"/> from <c>DATABASE_URL</c>, or <c>ConnectionStrings:Default</c> if that is not set.
    /// Returns false, registering nothing, when neither is configured.
    /// </summary>
    public static bool AddKompanionData(this IServiceCollection services, IConfiguration configuration)
    {
        var url = configuration["DATABASE_URL"];
        var connectionString = string.IsNullOrWhiteSpace(url)
            ? configuration.GetConnectionString("Default")
            : DatabaseUrl.ToNpgsqlConnectionString(url);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return false;
        }

        services.AddDbContext<KompanionDbContext>(options => options.UseNpgsql(connectionString));
        return true;
    }
}
