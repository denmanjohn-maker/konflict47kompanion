using System.Text.Json.Serialization;

namespace Kompanion.Core.Contracts;

/// <summary>Response of <c>GET /api/status</c>.</summary>
/// <param name="OpenRegistration">Whether anyone can create an account, without an invite.</param>
public record StatusResponse(string Name, string Version, string? Commit, string Environment, DatabaseStatus Database, bool OpenRegistration = false);

[JsonConverter(typeof(JsonStringEnumConverter<DatabaseStatus>))]
public enum DatabaseStatus
{
    NotConfigured,
    Unreachable,
    Connected,
}
