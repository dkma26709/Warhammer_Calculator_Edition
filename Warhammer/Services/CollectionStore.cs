using System.Text.Json;
using Microsoft.JSInterop;
using Warhammer.Models.Domain;

namespace Warhammer.Services;

/// <summary>
/// Where this player's collection is kept, as the JSON <see cref="CollectionSerializer"/> writes,
/// for the current game system: the collection itself, and the shelf of saved copies no edit may
/// overwrite. The pages read and write only through this, so a store behind a login replaces it in
/// one registration. Every write says whether it landed, so a page can keep a copy until its replacement is written.
/// </summary>
public interface ICollectionStore
{
    /// <summary>The saved collection, or null when there is none or the store cannot be read.</summary>
    Task<string?> LoadAsync();

    /// <summary>Saves the collection.</summary>
    /// <returns>Whether it was written.</returns>
    Task<bool> SaveAsync(string json);

    /// <summary>Removes the saved collection.</summary>
    /// <returns>Whether it was removed.</returns>
    Task<bool> ClearAsync();

    /// <summary>The shelf, newest first; empty when there is none or the store cannot be read.</summary>
    Task<IReadOnlyList<ShelvedCollection>> LoadShelfAsync();

    /// <summary>Replaces the shelf with <paramref name="shelf"/>.</summary>
    /// <returns>Whether it was written.</returns>
    Task<bool> SaveShelfAsync(IReadOnlyList<ShelvedCollection> shelf);
}

/// <summary>
/// <see cref="ICollectionStore"/> over the browser's localStorage, under the per-system keys in
/// <see cref="ArmyListStorage"/>. Storage that cannot be read (private mode) reads as empty; a write
/// it refuses (a full quota) reports false.
/// </summary>
public class LocalStorageCollectionStore : ICollectionStore
{
    private static readonly JsonSerializerOptions ShelfJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IJSRuntime _js;
    private readonly GameSystemService _system;

    public LocalStorageCollectionStore(IJSRuntime js, GameSystemService system)
    {
        _js = js;
        _system = system;
    }

    private string CollectionKey => ArmyListStorage.CollectionKey(_system.CurrentSystem);

    private string ShelfKey => ArmyListStorage.CollectionShelfKey(_system.CurrentSystem);

    public async Task<string?> LoadAsync()
    {
        return await ReadAsync(CollectionKey);
    }

    public async Task<bool> SaveAsync(string json)
    {
        return await WriteAsync(CollectionKey, json);
    }

    public async Task<bool> ClearAsync()
    {
        return await RemoveAsync(CollectionKey);
    }

    public async Task<IReadOnlyList<ShelvedCollection>> LoadShelfAsync()
    {
        string? json = await ReadAsync(ShelfKey);
        if (json is null)
        {
            return [];
        }

        List<ShelvedCollectionDto?>? shelfDtos;
        try
        {
            shelfDtos = JsonSerializer.Deserialize<List<ShelvedCollectionDto?>>(json, ShelfJsonOptions);
        }
        catch (JsonException)
        {
            return [];
        }

        // A copy whose reason this build does not know still keeps its collection, and a repeated id
        // gets a new one, since the page tells copies apart by it.
        HashSet<Guid> idsSeen = new();
        List<ShelvedCollection> shelf = new();
        foreach (ShelvedCollectionDto? shelvedDto in shelfDtos ?? [])
        {
            if (string.IsNullOrWhiteSpace(shelvedDto?.Json))
            {
                continue;
            }

            bool knownReason = Enum.TryParse(shelvedDto.Reason, out ShelfReason reason) && Enum.IsDefined(reason);
            Guid id = idsSeen.Add(shelvedDto.Id) ? shelvedDto.Id : Guid.NewGuid();
            shelf.Add(new ShelvedCollection
            {
                Id = id,
                Reason = knownReason ? reason : ShelfReason.WouldNotOpen,
                ShelvedAt = shelvedDto.ShelvedAt,
                Json = shelvedDto.Json,
            });
        }

        return shelf;
    }

    public async Task<bool> SaveShelfAsync(IReadOnlyList<ShelvedCollection> shelf)
    {
        if (shelf.Count == 0)
        {
            return await RemoveAsync(ShelfKey);
        }

        List<ShelvedCollectionDto> shelfDtos = shelf
            .Select(shelved => new ShelvedCollectionDto
            {
                Id = shelved.Id,
                Reason = shelved.Reason.ToString(),
                ShelvedAt = shelved.ShelvedAt,
                Json = shelved.Json,
            })
            .ToList();
        return await WriteAsync(ShelfKey, JsonSerializer.Serialize(shelfDtos, ShelfJsonOptions));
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

    private async Task<bool> WriteAsync(string key, string json)
    {
        try
        {
            return await _js.InvokeAsync<bool>("armyBuilder.saveLocal", key, json);
        }
        catch (JSException)
        {
            return false;
        }
    }

    private async Task<bool> RemoveAsync(string key)
    {
        try
        {
            return await _js.InvokeAsync<bool>("armyBuilder.clearLocal", key);
        }
        catch (JSException)
        {
            return false;
        }
    }
}
