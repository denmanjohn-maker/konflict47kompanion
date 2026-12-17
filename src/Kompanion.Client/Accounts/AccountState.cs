using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Kompanion.Core.Contracts;
using Microsoft.AspNetCore.Components.Authorization;

namespace Kompanion.Client.Accounts;

/// <summary>Who is signed in. This only decides what to show: the API checks every request itself.</summary>
public class AccountState(HttpClient http) : AuthenticationStateProvider
{
    public const string OwnerPolicy = "Owner";
    public const string OwnerRole = "owner";

    private static readonly AuthenticationState SignedOut = new(new ClaimsPrincipal(new ClaimsIdentity()));

    private Task<AuthenticationState>? current;

    public override Task<AuthenticationState> GetAuthenticationStateAsync() => current ??= LoadAsync();

    private async Task<AuthenticationState> LoadAsync()
    {
        try
        {
            using var response = await http.GetAsync("api/account");
            return response.IsSuccessStatusCode ? ToState((await response.Content.ReadFromJsonAsync<AccountResponse>())!) : SignedOut;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException)
        {
            return SignedOut;
        }
    }

    public Task<string?> SignInAsync(SignInRequest request) => EnterAsync("api/account/sign-in", request);

    public Task<string?> RegisterAsync(RegisterRequest request) => EnterAsync("api/account/register", request);

    /// <returns>Null when it worked, otherwise what to tell the person.</returns>
    private async Task<string?> EnterAsync<T>(string path, T request)
    {
        var (account, error) = await http.SendAsync<AccountResponse>(HttpMethod.Post, path, request);
        if (account is not null)
        {
            Set(ToState(account));
        }

        return error;
    }

    public async Task<string?> SignOutAsync()
    {
        var error = await http.SendAsync(HttpMethod.Post, "api/account/sign-out");
        if (error is null)
        {
            Set(SignedOut);
        }

        return error;
    }

    /// <summary>For when the API says the sign-in has ended.</summary>
    public void Expire() => Set(SignedOut);

    private void Set(AuthenticationState state)
    {
        current = Task.FromResult(state);
        NotifyAuthenticationStateChanged(current);
    }

    private static AuthenticationState ToState(AccountResponse account)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, account.Email) };
        if (account.IsOwner)
        {
            claims.Add(new Claim(ClaimTypes.Role, OwnerRole));
        }

        return new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "cookie")));
    }
}
