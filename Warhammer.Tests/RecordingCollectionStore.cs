using Warhammer.Models.Domain;
using Warhammer.Services;

namespace Warhammer.Tests;

/// <summary>Keeps what was stored and the order it was written in, and refuses writes on request.</summary>
internal sealed class RecordingCollectionStore : ICollectionStore
{
    public string? Collection { get; set; }

    public IReadOnlyList<ShelvedCollection> Shelf { get; set; } = [];

    public List<string> Writes { get; } = new();

    public bool RefusesCollection { get; set; }

    public bool RefusesShelf { get; set; }

    public Task<string?> LoadAsync()
    {
        return Task.FromResult(Collection);
    }

    public Task<bool> SaveAsync(string json)
    {
        if (RefusesCollection)
        {
            return Task.FromResult(false);
        }

        Collection = json;
        Writes.Add("collection");
        return Task.FromResult(true);
    }

    public Task<bool> ClearAsync()
    {
        Collection = null;
        Writes.Add("cleared");
        return Task.FromResult(true);
    }

    public Task<IReadOnlyList<ShelvedCollection>> LoadShelfAsync()
    {
        return Task.FromResult(Shelf);
    }

    public Task<bool> SaveShelfAsync(IReadOnlyList<ShelvedCollection> shelf)
    {
        if (RefusesShelf)
        {
            return Task.FromResult(false);
        }

        Shelf = shelf;
        Writes.Add($"shelf:{shelf.Count}");
        return Task.FromResult(true);
    }
}
