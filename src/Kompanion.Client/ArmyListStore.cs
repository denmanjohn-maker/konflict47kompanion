using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Kompanion.Client.Accounts;
using Kompanion.Core.Catalog;
using Kompanion.Core.Contracts;

namespace Kompanion.Client;

/// <summary>Fetches army lists, and keeps the ones already fetched so moving between units is instant.</summary>
public class ArmyListStore
{
    private readonly HttpClient http;
    private readonly AccountState account;
    private readonly Dictionary<string, object> cache = [];

    public ArmyListStore(HttpClient http, AccountState account)
    {
        (this.http, this.account) = (http, account);
        account.AuthenticationStateChanged += _ => cache.Clear();
    }

    public Task<Loaded<List<ArmyListSummary>>> GetSummariesAsync() => GetAsync<List<ArmyListSummary>>("api/army-lists");

    /// <summary>The rulebook's Weapons Charts. Empty until someone has imported them.</summary>
    public Task<Loaded<List<Weapon>>> GetWeaponsAsync() => GetAsync<List<Weapon>>("api/weapons");

    public Task<Loaded<ArmyList>> GetAsync(string id) => GetAsync<ArmyList>($"api/army-lists/{Uri.EscapeDataString(id)}");

    private async Task<Loaded<T>> GetAsync<T>(string path) where T : class
    {
        if (cache.TryGetValue(path, out var cached))
        {
            return new Loaded<T>((T)cached, false);
        }

        try
        {
            using var response = await http.GetAsync(path);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                account.Expire();
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return new Loaded<T>(null, false);
            }

            response.EnsureSuccessStatusCode();
            var value = (await response.Content.ReadFromJsonAsync<T>())!;
            cache[path] = value;
            return new Loaded<T>(value, false);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException)
        {
            return new Loaded<T>(null, true);
        }
    }
}

/// <param name="Value">Null when it does not exist or could not be fetched.</param>
public record Loaded<T>(T? Value, bool Failed) where T : class;
