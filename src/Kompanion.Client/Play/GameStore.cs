using System.Text.Json;
using Kompanion.Core.Play;
using Microsoft.JSInterop;

namespace Kompanion.Client.Play;

/// <summary>Keeps the current game in this browser, so a refresh or a locked phone does not lose it.</summary>
public class GameStore(IJSRuntime js)
{
    private const string Key = "kompanion.game";

    private readonly Stack<Game?> undo = new();

    public Game? Game { get; private set; }

    public bool CanUndo => undo.Count > 0;

    /// <summary>False when the browser refuses storage, as some do in private windows.</summary>
    public bool Saved { get; private set; } = true;

    public async Task LoadAsync()
    {
        if (Game is not null)
        {
            return;
        }

        try
        {
            if (await js.InvokeAsync<string?>("localStorage.getItem", Key) is { } json)
            {
                Game = JsonSerializer.Deserialize<Game>(json, JsonSerializerOptions.Web);
            }
        }
        catch (Exception e) when (e is JSException or JsonException)
        {
            // A saved game from an incompatible version is not worth an error page.
            Game = null;
        }
    }

    public Task SetAsync(Game? game)
    {
        undo.Push(Game);
        return SaveAsync(game);
    }

    public Task UndoAsync() => undo.TryPop(out var previous) ? SaveAsync(previous) : Task.CompletedTask;

    private async Task SaveAsync(Game? game)
    {
        Game = game;
        try
        {
            await (game is null
                ? js.InvokeVoidAsync("localStorage.removeItem", Key)
                : js.InvokeVoidAsync("localStorage.setItem", Key, JsonSerializer.Serialize(game, JsonSerializerOptions.Web)));
            Saved = true;
        }
        catch (JSException)
        {
            Saved = false;
        }
    }
}
