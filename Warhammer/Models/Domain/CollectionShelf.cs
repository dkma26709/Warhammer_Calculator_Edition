namespace Warhammer.Models.Domain;

/// <summary>Why a saved collection was put on the shelf.</summary>
public enum ShelfReason
{
    /// <summary>The saved collection would not open.</summary>
    WouldNotOpen,

    /// <summary>The saved collection opened with warnings, so the next save could lose part of it.</summary>
    OpenedWithWarnings,

    /// <summary>The collection on screen when New started an empty one.</summary>
    ReplacedByNew,

    /// <summary>The collection on screen when a file was imported over it.</summary>
    ReplacedByImport,

    /// <summary>The collection on screen when a shelved copy was opened over it.</summary>
    ReplacedByOpen,
}

/// <summary>A saved collection kept apart from the autosave, so no edit overwrites it.</summary>
public sealed record ShelvedCollection
{
    public required Guid Id { get; init; }

    public required ShelfReason Reason { get; init; }

    public required DateTimeOffset ShelvedAt { get; init; }

    /// <summary>The collection as <see cref="Services.CollectionSerializer"/> wrote it.</summary>
    public required string Json { get; init; }
}

/// <summary>The shelf after <see cref="CollectionShelf.Add"/>, and the copy it let go to make room, if any.</summary>
public sealed record ShelfChange
{
    public required IReadOnlyList<ShelvedCollection> Shelf { get; init; }

    public required ShelvedCollection? Dropped { get; init; }

    /// <summary>False when the shelf already held the same collection, so nothing needs writing.</summary>
    public required bool Changed { get; init; }
}

/// <summary>
/// The rules for the shelf of saved collections: newest first, at most <see cref="Capacity"/>,
/// and one copy of any one collection.
/// </summary>
public static class CollectionShelf
{
    public const int Capacity = 5;

    /// <summary>
    /// Puts <paramref name="copy"/> at the front of <paramref name="shelf"/>. A collection the shelf
    /// already holds, character for character, is not added twice, so a load that warns again on
    /// every visit shelves its collection once. A full shelf lets its oldest copy go.
    /// </summary>
    /// <param name="shelf">The shelf as it stands, newest first.</param>
    /// <param name="copy">The collection to shelve.</param>
    /// <returns>The new shelf, and what it let go.</returns>
    public static ShelfChange Add(IReadOnlyList<ShelvedCollection> shelf, ShelvedCollection copy)
    {
        if (shelf.Any(shelved => shelved.Json == copy.Json))
        {
            return new ShelfChange { Shelf = shelf, Dropped = null, Changed = false };
        }

        List<ShelvedCollection> newestFirst = [copy, .. shelf];
        ShelvedCollection? dropped = newestFirst.Count > Capacity ? newestFirst[^1] : null;
        List<ShelvedCollection> kept = newestFirst.Take(Capacity).ToList();
        return new ShelfChange { Shelf = kept, Dropped = dropped, Changed = true };
    }

    /// <summary><paramref name="shelf"/> without the copy whose id is <paramref name="id"/>.</summary>
    public static IReadOnlyList<ShelvedCollection> Remove(IReadOnlyList<ShelvedCollection> shelf, Guid id)
    {
        return shelf.Where(shelved => shelved.Id != id).ToList();
    }

    /// <summary>The reason as the page shows it, for example "Replaced by New".</summary>
    public static string Describe(ShelfReason reason)
    {
        return reason switch
        {
            ShelfReason.WouldNotOpen => "Would not open",
            ShelfReason.OpenedWithWarnings => "Opened with warnings",
            ShelfReason.ReplacedByNew => "Replaced by New",
            ShelfReason.ReplacedByImport => "Replaced by an import",
            ShelfReason.ReplacedByOpen => "Replaced by opening a set-aside copy",
            _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
        };
    }
}
