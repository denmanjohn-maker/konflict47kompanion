using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Kompanion.Client.Accounts;
using Kompanion.Core.Contracts;
using Kompanion.Core.Forces;

namespace Kompanion.Client.Forces;

/// <summary>The player's army lists, kept in their account.</summary>
public class ForceStore
{
    private readonly HttpClient http;
    private readonly AccountState account;
    private List<SavedForce>? saved;

    public ForceStore(HttpClient http, AccountState account)
    {
        (this.http, this.account) = (http, account);
        account.AuthenticationStateChanged += _ => saved = null;
    }

    /// <summary>Always asks the server, because lists may have been changed on another device.</summary>
    /// <returns>Null when they could not be fetched.</returns>
    public async Task<IReadOnlyList<SavedForce>?> GetAllAsync()
    {
        (saved, _) = await http.SendAsync<List<SavedForce>>(HttpMethod.Get, "api/forces");
        return saved;
    }

    public async Task<SaveResult> SaveAsync(Force force, long basedOn)
    {
        try
        {
            using var response = await http.PutAsJsonAsync($"api/forces/{force.Id}", new SaveForceRequest(force, basedOn));
            switch (response.StatusCode)
            {
                case HttpStatusCode.OK:
                    return new SaveResult((await response.Content.ReadFromJsonAsync<SavedForce>())!.Revision);
                case HttpStatusCode.Conflict:
                    return new SaveResult(Newer: await response.Content.ReadFromJsonAsync<SavedForce>());
                case HttpStatusCode.NotFound:
                    return new SaveResult(Error: "This list was deleted on another device.");
                case HttpStatusCode.Unauthorized:
                    account.Expire();
                    return new SaveResult(Error: "You have been signed out. Sign in again.");
                default:
                    return new SaveResult(Error: "The list could not be saved.");
            }
        }
        catch (Exception e) when (e is HttpRequestException or JsonException)
        {
            return new SaveResult(Error: "No connection, so your latest changes are not saved yet.");
        }
    }

    public Task<string?> DeleteAsync(Guid id) => http.SendAsync(HttpMethod.Delete, $"api/forces/{id}");
}

/// <summary>Exactly one of these is set.</summary>
/// <param name="Newer">The account's copy, when it was changed elsewhere in the meantime.</param>
public record SaveResult(long? Revision = null, SavedForce? Newer = null, string? Error = null);
