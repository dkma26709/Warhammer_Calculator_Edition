using Warhammer.Models.Domain;

namespace Warhammer.Services;

/// <summary>What came of opening the saved collection, and what the page may do with it.</summary>
public sealed record CollectionLoad
{
    /// <summary>The collection, when it opened; null when there is none saved or it did not open.</summary>
    public Collection? Collection { get; init; }

    /// <summary>False while a save would overwrite something that is stored nowhere else.</summary>
    public required bool CanEdit { get; init; }

    /// <summary>The shelf as it is now stored.</summary>
    public required IReadOnlyList<ShelvedCollection> Shelf { get; init; }

    /// <summary>The oldest copy, when the shelf was full and let it go.</summary>
    public ShelvedCollection? Dropped { get; init; }

    /// <summary>The saved JSON, when it needed shelving and there was no room.</summary>
    public string? UnshelvedCopy { get; init; }

    /// <summary>What to tell the player; null when there is nothing to say.</summary>
    public string? Message { get; init; }

    public bool IsError { get; init; }
}

/// <summary>
/// Opens the saved collection for the collection page. Anything about it that a later save could
/// lose is shelved first: a collection that will not open, or one that opened with warnings.
/// </summary>
public class CollectionLoader
{
    private readonly ICollectionStore _store;
    private readonly CollectionSerializer _serializer;

    public CollectionLoader(ICollectionStore store, CollectionSerializer serializer)
    {
        _store = store;
        _serializer = serializer;
    }

    /// <summary>Reads the shelf and the saved collection.</summary>
    /// <returns>What opened, whether it may be edited, and what to say about it.</returns>
    public async Task<CollectionLoad> LoadAsync()
    {
        IReadOnlyList<ShelvedCollection> shelf = await _store.LoadShelfAsync();
        string? saved = await _store.LoadAsync();
        if (saved is null)
        {
            return new CollectionLoad { CanEdit = true, Shelf = shelf };
        }

        CollectionImportResult result;
        try
        {
            result = await _serializer.DeserializeAsync(saved);
        }
        catch (CollectionDataUnavailableException ex)
        {
            return new CollectionLoad
            {
                CanEdit = false,
                Shelf = shelf,
                Message = $"{ex.Message} Your saved collection is untouched; reload the page to try again.",
                IsError = true,
            };
        }

        if (!result.Success)
        {
            return await SetAsideUnopenedAsync(saved, string.Join("; ", result.Errors), shelf);
        }

        if (result.Warnings.Count == 0)
        {
            return new CollectionLoad { Collection = result.Collection, CanEdit = true, Shelf = shelf };
        }

        return await SetAsideWarnedAsync(saved, result, shelf);
    }

    private async Task<CollectionLoad> SetAsideUnopenedAsync(string saved, string errors, IReadOnlyList<ShelvedCollection> shelf)
    {
        ShelfChange? change = await ShelveAsync(saved, ShelfReason.WouldNotOpen, shelf);
        if (change is null)
        {
            return new CollectionLoad
            {
                CanEdit = false,
                Shelf = shelf,
                UnshelvedCopy = saved,
                Message = $"Your saved collection could not be opened ({errors}), and there is no room in the browser's storage to set it aside. Download it, or discard a set-aside copy and reload.",
                IsError = true,
            };
        }

        await _store.ClearAsync();
        return new CollectionLoad
        {
            CanEdit = true,
            Shelf = change.Shelf,
            Dropped = change.Dropped,
            Message = $"Your saved collection could not be opened ({errors}). It is set aside below.",
            IsError = true,
        };
    }

    private async Task<CollectionLoad> SetAsideWarnedAsync(string saved, CollectionImportResult result, IReadOnlyList<ShelvedCollection> shelf)
    {
        string warnings = JoinWarnings(result.Warnings);
        ShelfChange? change = await ShelveAsync(saved, ShelfReason.OpenedWithWarnings, shelf);
        if (change is null)
        {
            return new CollectionLoad
            {
                Collection = result.Collection,
                CanEdit = false,
                Shelf = shelf,
                UnshelvedCopy = saved,
                Message = $"Opened with warnings: {warnings}. There is no room in the browser's storage to set the saved copy aside, so editing is off; download it, or discard a set-aside copy and reload.",
                IsError = true,
            };
        }

        return new CollectionLoad
        {
            Collection = result.Collection,
            CanEdit = true,
            Shelf = change.Shelf,
            Dropped = change.Dropped,
            Message = $"Opened with warnings: {warnings}. The collection as saved is set aside below.",
        };
    }

    /// <summary>Puts <paramref name="json"/> on the shelf, unless the shelf already holds it.</summary>
    /// <returns>The shelf that holds it, or null when the store refused the write.</returns>
    private async Task<ShelfChange?> ShelveAsync(string json, ShelfReason reason, IReadOnlyList<ShelvedCollection> shelf)
    {
        ShelvedCollection copy = new() { Id = Guid.NewGuid(), Reason = reason, ShelvedAt = DateTimeOffset.Now, Json = json };
        ShelfChange change = CollectionShelf.Add(shelf, copy);
        if (change.Changed && !await _store.SaveShelfAsync(change.Shelf))
        {
            return null;
        }

        return change;
    }

    /// <summary>The warnings as one run of text, without the full stops that would double up after it.</summary>
    /// <param name="warnings">The warnings to join.</param>
    /// <returns>The warnings, parted by semicolons.</returns>
    public static string JoinWarnings(IEnumerable<string> warnings)
    {
        return string.Join("; ", warnings.Select(warning => warning.TrimEnd('.')));
    }
}
