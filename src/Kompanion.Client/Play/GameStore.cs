using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Kompanion.Client.Accounts;
using Kompanion.Core.Contracts;
using Kompanion.Core.Play;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;

namespace Kompanion.Client.Play;

/// <summary>
/// The current game. This browser's copy comes first, so a bad connection never gets in the way of playing;
/// the account's copy follows, so the game can carry on from another device.
/// </summary>
public class GameStore
{
    private const string Key = "kompanion.saved";
    private const string OldKey = "kompanion.game";

    /// <param name="Account">Whose game it is, because people share browsers.</param>
    /// <param name="BasedOn">The account's revision this copy came from.</param>
    /// <param name="Unsent">Changed here since then.</param>
    private record LocalCopy(string Account, Game? Game, long BasedOn, bool Unsent);

    private readonly IJSRuntime js;
    private readonly HttpClient http;
    private readonly AccountState account;
    private readonly Stack<Game?> undo = new();
    private readonly SemaphoreSlim syncing = new(1, 1);
    private LocalCopy? copy;

    public GameStore(IJSRuntime js, HttpClient http, AccountState account)
    {
        (this.js, this.http, this.account) = (js, http, account);
        account.AuthenticationStateChanged += _ => Forget();
    }

    /// <summary>Raised when the game changed without the player doing it here, or its sync state did.</summary>
    public event Action? Updated;

    public Game? Game => copy?.Game;

    public bool CanUndo => undo.Count > 0;

    /// <summary>False when the browser refuses storage, as some do in private windows.</summary>
    public bool SavedHere { get; private set; } = true;

    /// <summary>True once the account has everything in this copy.</summary>
    public bool SavedToAccount => copy is { Unsent: false } && Online;

    public bool Online { get; private set; } = true;

    /// <summary>The account's game, when both it and this copy have changed and the player has to choose.</summary>
    public SavedGame? Conflict { get; private set; }

    private void Forget()
    {
        (copy, Conflict) = (null, null);
        undo.Clear();
    }

    /// <summary>Gets this browser's copy, then the account's.</summary>
    public async Task LoadAsync()
    {
        if (copy is null)
        {
            if ((await account.GetAuthenticationStateAsync()).User.Identity is not { IsAuthenticated: true, Name: { } name })
            {
                return;
            }

            copy = await ReadAsync<LocalCopy>(Key) is { } saved && saved.Account == name
                ? saved
                // Games from before accounts kept them.
                : new LocalCopy(name, await ReadAsync<Game>(OldKey), 0, false);
            if (copy is { BasedOn: 0, Unsent: false, Game: not null })
            {
                copy = copy with { Unsent = true };
            }
        }

        await SyncAsync();
    }

    public Task SetAsync(Game? game)
    {
        undo.Push(Game);
        return ChangeAsync(game);
    }

    public Task UndoAsync() => undo.TryPop(out var previous) ? ChangeAsync(previous) : Task.CompletedTask;

    private async Task ChangeAsync(Game? game)
    {
        if (copy is null)
        {
            return;
        }

        copy = copy with { Game = game, Unsent = true };
        await WriteAsync();
        // Not awaited: the player should not wait for the network between taps.
        _ = SyncAsync();
    }

    /// <summary>Sends changes made here, or fetches changes made elsewhere. Safe to call at any time.</summary>
    public async Task SyncAsync()
    {
        if (!await syncing.WaitAsync(0))
        {
            // The sync under way sends whatever is newest when it finishes a round.
            return;
        }

        var before = (Online, SavedToAccount, Conflict, Game);
        try
        {
            while (copy is { } current && Conflict is null)
            {
                if (!current.Unsent)
                {
                    using var latest = await http.GetAsync($"api/game?known={current.BasedOn}");
                    Online = true;
                    if (latest.StatusCode == HttpStatusCode.OK)
                    {
                        var saved = (await latest.Content.ReadFromJsonAsync<SavedGame>())!;
                        // Anything done here while waiting for the answer is dealt with in the next round.
                        if (ReferenceEquals(copy, current))
                        {
                            await TakeAsync(saved);
                        }
                    }
                    else
                    {
                        NoticeSignedOut(latest);
                    }

                    if (copy?.Unsent != true)
                    {
                        break;
                    }

                    continue;
                }

                using var response = await http.PutAsJsonAsync("api/game", new SaveGameRequest(current.Game, current.BasedOn));
                Online = true;
                if (response.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.Conflict))
                {
                    NoticeSignedOut(response);
                    Online = false;
                    break;
                }

                var answer = (await response.Content.ReadFromJsonAsync<SavedGame>())!;
                if (copy is null)
                {
                    break;
                }

                if (response.StatusCode == HttpStatusCode.OK || Same(answer.Game, copy.Game))
                {
                    copy = copy with { BasedOn = answer.Revision, Unsent = !Same(answer.Game, copy.Game) };
                    await WriteAsync();
                }
                else
                {
                    Conflict = answer;
                }
            }
        }
        catch (Exception e) when (e is HttpRequestException or JsonException)
        {
            Online = false;
        }
        finally
        {
            syncing.Release();
        }

        if (before != (Online, SavedToAccount, Conflict, Game))
        {
            Updated?.Invoke();
        }
    }

    public async Task ResolveAsync(bool keepThis)
    {
        if (Conflict is not { } other || copy is null)
        {
            return;
        }

        Conflict = null;
        if (keepThis)
        {
            copy = copy with { BasedOn = other.Revision, Unsent = true };
            await WriteAsync();
            await SyncAsync();
        }
        else
        {
            await TakeAsync(other);
            Updated?.Invoke();
        }
    }

    private async Task TakeAsync(SavedGame saved)
    {
        copy = copy! with { Game = saved.Game, BasedOn = saved.Revision, Unsent = false };
        // Undoing past another device's changes would silently throw them away.
        undo.Clear();
        await WriteAsync();
    }

    private void NoticeSignedOut(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            account.Expire();
        }
    }

    // Records compare their lists by reference, so compare what would be saved.
    private static bool Same(Game? a, Game? b) =>
        JsonSerializer.Serialize(a, JsonSerializerOptions.Web) == JsonSerializer.Serialize(b, JsonSerializerOptions.Web);

    private async Task<T?> ReadAsync<T>(string key) where T : class
    {
        try
        {
            return await js.InvokeAsync<string?>("localStorage.getItem", key) is { } json
                ? JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web)
                : null;
        }
        catch (Exception e) when (e is JSException or JsonException)
        {
            // A saved game from an incompatible version is not worth an error page.
            return null;
        }
    }

    private async Task WriteAsync()
    {
        try
        {
            await js.InvokeVoidAsync("localStorage.setItem", Key, JsonSerializer.Serialize(copy, JsonSerializerOptions.Web));
            await js.InvokeVoidAsync("localStorage.removeItem", OldKey);
            SavedHere = true;
        }
        catch (JSException)
        {
            SavedHere = false;
        }
    }
}
