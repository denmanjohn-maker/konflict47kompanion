namespace Kompanion.Core.Contracts;

public record SignInRequest(string Email, string Password);

public record RegisterRequest(string Email, string Password, string InviteCode);

public record AccountResponse(string Email, bool IsOwner);

public record CreateInviteRequest(string For);

/// <param name="Code">Only given here: the server keeps a hash of it.</param>
public record CreatedInviteResponse(string Code, InviteResponse Invite);

public record InviteResponse(Guid Id, string For, DateTimeOffset ExpiresAt);

public record PlayerResponse(string Id, string Email, bool IsOwner);

public static class AccountRules
{
    public const int MinimumPasswordLength = 10;
}
