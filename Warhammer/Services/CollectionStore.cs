using Microsoft.JSInterop;

namespace Warhammer.Services;

/// <summary>
/// Where this player's collection is kept, as the JSON <see cref="CollectionSerializer"/> writes,
/// for the current game system. Two slots: the collection itself, and one set-aside copy that an
/// edit must not overwrite (see <see cref="ArmyListStorage.CollectionSetAsideKey"/>). The pages
/// read and write only through this, so a store behind a login replaces it in one registration.
/// </summary>
public interface ICollectionStore
{
    /// <summary>The saved collection, or null when there is none or the store cannot be read.</summary>
    Task<string?> LoadAsync();

    /// <summary>Saves the collection. A store that cannot be written leaves it on screen, unsaved.</summary>
    Task SaveAsync(string json);

    /// <summary>Removes the saved collection.</summary>
    Task ClearAsync();

    /// <summary>The set-aside copy, or null when there is none or the store cannot be read.</summary>
    Task<string?> LoadSetAsideAsync();

    /// <summary>Keeps <paramref name="json"/> as the set-aside copy, replacing any earlier one.</summary>
    Task SetAsideAsync(string json);

    /// <summary>Removes the set-aside copy.</summary>
    Task ClearSetAsideAsync();
}

/// <summary>
/// <see cref="ICollectionStore"/> over the browser's localStorage, under the per-system keys in
/// <see cref="ArmyListStorage"/>. Storage that is unavailable (private mode, a full quota) reads
/// as empty and drops writes, so the page keeps working on what is on screen.
/// </summary>
public class LocalStorageCollectionStore : ICollectionStore
{
    private readonly IJSRuntime _js;
    private readonly GameSystemService _system;

    public LocalStorageCollectionStore(IJSRuntime js, GameSystemService system)
    {
        _js = js;
        _system = system;
    }

    private string CollectionKey => ArmyListStorage.CollectionKey(_system.CurrentSystem);

    private string SetAsideKey => ArmyListStorage.CollectionSetAsideKey(_system.CurrentSystem);

    public Task<string?> LoadAsync()
    {
        return ReadAsync(CollectionKey);
    }

    public Task SaveAsync(string json)
    {
        return WriteAsync(CollectionKey, json);
    }

    public Task ClearAsync()
    {
        return RemoveAsync(CollectionKey);
    }

    public Task<string?> LoadSetAsideAsync()
    {
        return ReadAsync(SetAsideKey);
    }

    public Task SetAsideAsync(string json)
    {
        return WriteAsync(SetAsideKey, json);
    }

    public Task ClearSetAsideAsync()
    {
        return RemoveAsync(SetAsideKey);
    }

    private async Task<string?> ReadAsync(string key)
    {
        try
        {
            string? json = await _js.InvokeAsync<string?>("armyBuilder.loadLocal", key);
            return string.IsNullOrWhiteSpace(json) ? null : json;
        }
        catch (JSException)
        {
            return null;
        }
    }

    private async Task WriteAsync(string key, string json)
    {
        try
        {
            await _js.InvokeVoidAsync("armyBuilder.saveLocal", key, json);
        }
        catch (JSException)
        {
        }
    }

    private async Task RemoveAsync(string key)
    {
        try
        {
            await _js.InvokeVoidAsync("armyBuilder.clearLocal", key);
        }
        catch (JSException)
        {
        }
    }
}
