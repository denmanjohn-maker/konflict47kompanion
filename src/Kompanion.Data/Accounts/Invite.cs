using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Kompanion.Data.Accounts;

/// <summary>Lets one person create an account. It is deleted when it is used.</summary>
public class Invite
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(14);

    public Guid Id { get; init; } = Guid.CreateVersion7();

    public required string CodeHash { get; init; }

    /// <summary>The owner's note of who it is for.</summary>
    public required string For { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    public static string NewCode() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));

    public static string Hash(string code) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
}
