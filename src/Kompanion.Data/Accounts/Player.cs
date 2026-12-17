using Microsoft.AspNetCore.Identity;

namespace Kompanion.Data.Accounts;

public class Player : IdentityUser
{
    /// <summary>The owner invites and removes players.</summary>
    public bool IsOwner { get; set; }
}
