using Warhammer.Models.Domain;

namespace Warhammer.Services;

/// <summary>What <see cref="CollectionReplacer.ReplaceAsync"/> did.</summary>
public sealed record CollectionReplacement
{
    /// <summary>Whether the next collection is now the saved one. When false, the old one still is.</summary>
    public required bool Replaced { get; init; }

    /// <summary>The shelf as it is now stored.</summary>
    public required IReadOnlyList<ShelvedCollection> Shelf { get; init; }

    /// <summary>The oldest copy, when the shelf was full and let it go.</summary>
    public required ShelvedCollection? Dropped { get; init; }
}

/// <summary>
/// Replaces the saved collection with another (New, Import, or opening a shelved copy) in an order
/// that loses nothing when the browser refuses a write: the current collection goes on the shelf,
/// then the next one is saved, and only then does an opened copy leave the shelf.
/// </summary>
public class CollectionReplacer
{
    private readonly ICollectionStore _store;
    private readonly CollectionSerializer _serializer;

    public CollectionReplacer(ICollectionStore store, CollectionSerializer serializer)
    {
        _store = store;
        _serializer = serializer;
    }

    /// <summary>Saves <paramref name="next"/> in place of <paramref name="current"/>, shelving the latter when it has entries.</summary>
    /// <param name="current">The collection on screen.</param>
    /// <param name="next">The collection to take its place.</param>
    /// <param name="reason">Why the current one is shelved.</param>
    /// <param name="shelf">The shelf as it stands.</param>
    /// <param name="openedCopyId">The shelved copy that <paramref name="next"/> was opened from, when it should leave the shelf.</param>
    /// <returns>Whether it was replaced, and the shelf that resulted.</returns>
    public async Task<CollectionReplacement> ReplaceAsync(
        Collection current,
        Collection next,
        ShelfReason reason,
        IReadOnlyList<ShelvedCollection> shelf,
        Guid? openedCopyId = null)
    {
        IReadOnlyList<ShelvedCollection> shelfWithoutOpened = openedCopyId is { } id ? CollectionShelf.Remove(shelf, id) : shelf;
        ShelfChange target = new() { Shelf = shelfWithoutOpened, Dropped = null, Changed = false };
        IReadOnlyList<ShelvedCollection> shelfUntilSaved = shelf;
        if (current.Entries.Count > 0)
        {
            ShelvedCollection currentCopy = new()
            {
                Id = Guid.NewGuid(),
                Reason = reason,
                ShelvedAt = DateTimeOffset.Now,
                Json = _serializer.Serialize(current),
            };
            target = CollectionShelf.Add(shelfWithoutOpened, currentCopy);

            // Every copy stays until the next collection is saved, so this may be over capacity.
            bool alreadyShelved = shelf.Any(shelved => shelved.Json == currentCopy.Json);
            shelfUntilSaved = alreadyShelved ? shelf : [currentCopy, .. shelf];
        }

        if (!ReferenceEquals(shelfUntilSaved, shelf) && !await _store.SaveShelfAsync(shelfUntilSaved))
        {
            return new CollectionReplacement { Replaced = false, Shelf = shelf, Dropped = null };
        }

        if (!await _store.SaveAsync(_serializer.Serialize(next)))
        {
            bool restored = ReferenceEquals(shelfUntilSaved, shelf) || await _store.SaveShelfAsync(shelf);
            return new CollectionReplacement { Replaced = false, Shelf = restored ? shelf : shelfUntilSaved, Dropped = null };
        }

        if (shelfUntilSaved.SequenceEqual(target.Shelf))
        {
            return new CollectionReplacement { Replaced = true, Shelf = shelfUntilSaved, Dropped = null };
        }

        // A refused write here only leaves a copy too many.
        bool trimmed = await _store.SaveShelfAsync(target.Shelf);
        return new CollectionReplacement
        {
            Replaced = true,
            Shelf = trimmed ? target.Shelf : shelfUntilSaved,
            Dropped = trimmed ? target.Dropped : null,
        };
    }
}
