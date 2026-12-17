using Npgsql;

namespace Kompanion.Data;

/// <summary>Converts a <c>postgresql://user:pass@host:port/db</c> URL, as supplied by Railway, to an Npgsql connection string.</summary>
public static class DatabaseUrl
{
    public static string ToNpgsqlConnectionString(string url)
    {
        // Error messages never include the URL: it carries the password.
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("postgresql" or "postgres"))
        {
            throw new FormatException("DATABASE_URL must look like postgresql://user:password@host:port/database.");
        }

        var database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
        if (uri.Host.Length == 0 || database.Length == 0)
        {
            throw new FormatException("DATABASE_URL must include a host and a database name.");
        }

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : NpgsqlConnection.DefaultPort,
            Database = database,
        };

        var credentials = uri.UserInfo.Split(':', 2);
        if (credentials[0].Length > 0)
        {
            builder.Username = Uri.UnescapeDataString(credentials[0]);
        }

        if (credentials.Length == 2)
        {
            builder.Password = Uri.UnescapeDataString(credentials[1]);
        }

        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length == 2 && parts[0].Equals("sslmode", StringComparison.OrdinalIgnoreCase))
            {
                // libpq spells the modes "verify-full"; Npgsql's enum is "VerifyFull".
                if (!Enum.TryParse<SslMode>(parts[1].Replace("-", ""), ignoreCase: true, out var sslMode))
                {
                    throw new FormatException("DATABASE_URL has an unknown sslmode.");
                }

                builder.SslMode = sslMode;
            }
        }

        return builder.ConnectionString;
    }
}
