using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Kompanion.Core.Contracts;
using Kompanion.Data;
using Kompanion.Data.Accounts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Kompanion.Api;

public static class AccountEndpoints
{
    private const string OwnerPolicy = "Owner";
    private const string OwnerClaim = "owner";
    private const string PasswordLimit = "Passwords";

    /// <summary>The setting that closes registration to everyone without an invite.</summary>
    public const string InviteOnlySetting = "INVITE_ONLY";

    public static bool IsOpenRegistration(this IConfiguration configuration) => !configuration.GetValue(InviteOnlySetting, false);

    public static void AddAccounts(this WebApplicationBuilder builder)
    {
        var services = builder.Services;

        services.AddDataProtection().SetApplicationName("Kompanion").PersistKeysToDbContext<KompanionDbContext>();

        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        services.AddIdentityCore<Player>(options =>
            {
                options.User.RequireUniqueEmail = true;
                // Length is what makes a password strong; forced symbols mostly make it forgettable.
                options.Password.RequiredLength = AccountRules.MinimumPasswordLength;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
            })
            .AddEntityFrameworkStores<KompanionDbContext>()
            .AddSignInManager()
            .AddClaimsPrincipalFactory<PlayerClaimsFactory>();

        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "kompanion";
            options.Cookie.HttpOnly = true;
            // Strict means no other site can make a signed-in browser call the API.
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
            options.ExpireTimeSpan = TimeSpan.FromDays(30);
            options.SlidingExpiration = true;
            options.Events.OnRedirectToLogin = context => Respond(context.Response, StatusCodes.Status401Unauthorized);
            options.Events.OnRedirectToAccessDenied = context => Respond(context.Response, StatusCodes.Status403Forbidden);
        });

        // How soon a removed player loses access.
        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.FromMinutes(1));

        services.AddSingleton<OpenRegistrations>();

        services.AddAuthorizationBuilder().AddPolicy(OwnerPolicy, policy => policy.RequireClaim(OwnerClaim));

        // Password hashing is slow on purpose, so a flood of attempts must not take every core.
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddConcurrencyLimiter(PasswordLimit, limit =>
            {
                limit.PermitLimit = 4;
                limit.QueueLimit = 40;
            });
        });
    }

    private static Task Respond(HttpResponse response, int status)
    {
        response.StatusCode = status;
        return Task.CompletedTask;
    }

    public static void MapAccounts(this IEndpointRouteBuilder routes)
    {
        var account = routes.MapGroup("/account");
        account.MapGet("/", (ClaimsPrincipal user) => ToResponse(user)).RequireAuthorization();
        account.MapPost("/sign-in", SignInAsync).RequireRateLimiting(PasswordLimit);
        account.MapPost("/register", RegisterAsync).RequireRateLimiting(PasswordLimit);
        account.MapPost("/sign-out", (SignInManager<Player> signIn) => signIn.SignOutAsync()).RequireAuthorization();

        var owner = routes.MapGroup("").RequireAuthorization(OwnerPolicy);
        owner.MapGet("/invites", GetInvitesAsync);
        owner.MapPost("/invites", CreateInviteAsync);
        owner.MapDelete("/invites/{id:guid}", async (Guid id, KompanionDbContext db) =>
            await db.Invites.Where(i => i.Id == id).ExecuteDeleteAsync() > 0 ? Results.NoContent() : Results.NotFound());
        owner.MapGet("/players", (KompanionDbContext db) =>
            db.Users.OrderBy(p => p.Email).Select(p => new PlayerResponse(p.Id, p.Email!, p.IsOwner)).ToListAsync());
        // The owner cannot be removed, so there is always someone who can send invites.
        owner.MapDelete("/players/{id}", async (string id, KompanionDbContext db) =>
            await db.Users.Where(p => p.Id == id && !p.IsOwner).ExecuteDeleteAsync() > 0 ? Results.NoContent() : Results.NotFound());
    }

    private static AccountResponse ToResponse(ClaimsPrincipal user) =>
        new(user.FindFirstValue(ClaimTypes.Email) ?? "", user.HasClaim(c => c.Type == OwnerClaim));

    private static async Task<Results<Ok<AccountResponse>, ProblemHttpResult>> SignInAsync(SignInRequest request, SignInManager<Player> signIn)
    {
        var player = await signIn.UserManager.FindByEmailAsync(request.Email);
        var result = player is null
            ? SignInResult.Failed
            : await signIn.PasswordSignInAsync(player, request.Password, isPersistent: true, lockoutOnFailure: true);

        // One message for every failure, so it does not reveal who has an account.
        return result.Succeeded
            ? TypedResults.Ok(new AccountResponse(player!.Email!, player.IsOwner))
            : Problem(StatusCodes.Status401Unauthorized, "That email and password did not work. After several wrong tries, wait five minutes.");
    }

    private static async Task<Results<Ok<AccountResponse>, ProblemHttpResult>> RegisterAsync(
        RegisterRequest request, KompanionDbContext db, SignInManager<Player> signIn, IConfiguration configuration, OpenRegistrations open,
        CancellationToken cancellationToken)
    {
        // The invite and the account succeed or fail together: a rejected password must not use up the invite.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var isOwner = IsOwnerCode(request.InviteCode, configuration["OWNER_CODE"]) && !await db.Users.AnyAsync(cancellationToken);
        var isOpen = !isOwner && string.IsNullOrEmpty(request.InviteCode) && configuration.IsOpenRegistration();
        if (!isOwner && !isOpen)
        {
            var hash = Invite.Hash(request.InviteCode);
            var used = await db.Invites.Where(i => i.CodeHash == hash && i.ExpiresAt > DateTimeOffset.UtcNow).ExecuteDeleteAsync(cancellationToken);
            if (used == 0)
            {
                return Problem(StatusCodes.Status400BadRequest, "That invite is not valid. It may have expired or been used already.");
            }
        }

        var player = new Player { UserName = request.Email, Email = request.Email, IsOwner = isOwner };
        var result = await signIn.UserManager.CreateAsync(player, request.Password);
        if (!result.Succeeded)
        {
            // The email is also the user name, so leave out the errors that repeat it as one.
            var errors = result.Errors.Where(e => !e.Code.Contains("UserName")).Select(e => e.Description).ToList();
            return Problem(StatusCodes.Status400BadRequest, errors.Count > 0 ? string.Join(' ', errors) : "That email cannot be used.");
        }

        // Counted last, so that only accounts which are really created use up the hour's allowance.
        if (isOpen && !open.TryTake())
        {
            return Problem(StatusCodes.Status429TooManyRequests, "Too many accounts have been created in the last hour. Try again later.");
        }

        await transaction.CommitAsync(cancellationToken);
        await signIn.SignInAsync(player, isPersistent: true);
        return TypedResults.Ok(new AccountResponse(player.Email, player.IsOwner));
    }

    private static bool IsOwnerCode(string code, string? ownerCode) =>
        !string.IsNullOrWhiteSpace(ownerCode)
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(code), Encoding.UTF8.GetBytes(ownerCode));

    private static Task<List<InviteResponse>> GetInvitesAsync(KompanionDbContext db) =>
        db.Invites.Where(i => i.ExpiresAt > DateTimeOffset.UtcNow).OrderBy(i => i.ExpiresAt)
            .Select(i => new InviteResponse(i.Id, i.For, i.ExpiresAt)).ToListAsync();

    private static async Task<Results<Ok<CreatedInviteResponse>, ProblemHttpResult>> CreateInviteAsync(CreateInviteRequest request, KompanionDbContext db)
    {
        var name = request.For.Trim();
        if (name.Length is 0 or > 100)
        {
            return Problem(StatusCodes.Status400BadRequest, "Say who the invite is for, in up to 100 characters.");
        }

        await db.Invites.Where(i => i.ExpiresAt <= DateTimeOffset.UtcNow).ExecuteDeleteAsync();

        var code = Invite.NewCode();
        var invite = new Invite { CodeHash = Invite.Hash(code), For = name, ExpiresAt = DateTimeOffset.UtcNow + Invite.Lifetime };
        db.Invites.Add(invite);
        await db.SaveChangesAsync();
        return TypedResults.Ok(new CreatedInviteResponse(code, new InviteResponse(invite.Id, invite.For, invite.ExpiresAt)));
    }

    private static ProblemHttpResult Problem(int status, string detail) => TypedResults.Problem(detail, statusCode: status);

    /// <summary>
    /// A ceiling on accounts created without an invite, for the whole app: nothing checks that an email is real,
    /// so this is what stops a script from filling the database.
    /// </summary>
    public sealed class OpenRegistrations : IDisposable
    {
        public const int PerHour = 30;

        private readonly FixedWindowRateLimiter limiter = new(new FixedWindowRateLimiterOptions
        {
            PermitLimit = PerHour,
            Window = TimeSpan.FromHours(1),
            QueueLimit = 0,
        });

        public bool TryTake()
        {
            using var lease = limiter.AttemptAcquire();
            return lease.IsAcquired;
        }

        public void Dispose() => limiter.Dispose();
    }

    private sealed class PlayerClaimsFactory(UserManager<Player> users, IOptions<IdentityOptions> options)
        : UserClaimsPrincipalFactory<Player>(users, options)
    {
        protected override async Task<ClaimsIdentity> GenerateClaimsAsync(Player player)
        {
            var identity = await base.GenerateClaimsAsync(player);
            if (player.IsOwner)
            {
                identity.AddClaim(new Claim(OwnerClaim, "true"));
            }

            return identity;
        }
    }
}
