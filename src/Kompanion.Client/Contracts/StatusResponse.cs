using System.Text.Json.Serialization;

namespace Kompanion.Client.Contracts;

/// <summary>Response of <c>GET /api/status</c>.</summary>
public record StatusResponse(string Name, string Version, string? Commit, string Environment, DatabaseStatus Database);

[JsonConverter(typeof(JsonStringEnumConverter<DatabaseStatus>))]
public enum DatabaseStatus
{
    NotConfigured,
    Unreachable,
    Connected,
}
