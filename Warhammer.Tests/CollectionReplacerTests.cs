using Warhammer.Models.Domain;
using Warhammer.Services;

namespace Warhammer.Tests;

public class CollectionReplacerTests
{
    private readonly RecordingCollectionStore _store = new();
    private readonly CollectionSerializer _serializer = CreateSerializer();

    [Fact]
    public async Task Replace_OpeningACopy_TakesItOffTheShelfOnlyAfterItIsSaved()
    {
        (Collection current, Collection opened, ShelvedCollection copy) = await CurrentAndShelved();

        CollectionReplacement result = await Replacer().ReplaceAsync(
            current, opened, ShelfReason.ReplacedByOpen, _store.Shelf, copy.Id);

        Assert.True(result.Replaced);
        Assert.Equal(["shelf:2", "collection", "shelf:1"], _store.Writes);
        Assert.Equal(_serializer.Serialize(opened), _store.Collection);
        Assert.Equal(_serializer.Serialize(current), Assert.Single(_store.Shelf).Json);
        Assert.Equal(_store.Shelf, result.Shelf);
    }

    [Fact]
    public async Task Replace_NextCannotBeSaved_LeavesCollectionAndShelfAsTheyWere()
    {
        (Collection current, Collection opened, ShelvedCollection copy) = await CurrentAndShelved();
        _store.RefusesCollection = true;

        CollectionReplacement result = await Replacer().ReplaceAsync(
            current, opened, ShelfReason.ReplacedByOpen, _store.Shelf, copy.Id);

        Assert.False(result.Replaced);
        Assert.Equal(_serializer.Serialize(current), _store.Collection);
        Assert.Equal([copy], _store.Shelf);
        Assert.Equal([copy], result.Shelf);
    }

    [Fact]
    public async Task Replace_CurrentCannotBeShelved_SavesNothing()
    {
        (Collection current, Collection opened, ShelvedCollection copy) = await CurrentAndShelved();
        _store.RefusesShelf = true;

        CollectionReplacement result = await Replacer().ReplaceAsync(
            current, opened, ShelfReason.ReplacedByOpen, _store.Shelf, copy.Id);

        Assert.False(result.Replaced);
        Assert.Empty(_store.Writes);
        Assert.Equal([copy], result.Shelf);
    }

    [Fact]
    public async Task Replace_OpeningFromAFullShelf_DropsNothing()
    {
        Collection current = await SpearmenCollection(models: 10);
        Collection opened = await SpearmenCollection(models: 20);
        _store.Shelf = Enumerable.Range(0, CollectionShelf.Capacity).Select(i => Copy($"copy {i}")).ToList();
        ShelvedCollection newest = _store.Shelf[0];
        ShelvedCollection oldest = _store.Shelf[^1];

        CollectionReplacement result = await Replacer().ReplaceAsync(
            current, opened, ShelfReason.ReplacedByOpen, _store.Shelf, newest.Id);

        Assert.Null(result.Dropped);
        Assert.Equal(CollectionShelf.Capacity, _store.Shelf.Count);
        Assert.Contains(oldest, _store.Shelf);
        Assert.DoesNotContain(newest, _store.Shelf);
    }

    [Fact]
    public async Task Replace_NewOnAFullShelf_ReportsTheOldestAsDropped()
    {
        _store.Shelf = Enumerable.Range(0, CollectionShelf.Capacity).Select(i => Copy($"copy {i}")).ToList();
        ShelvedCollection oldest = _store.Shelf[^1];

        CollectionReplacement result = await Replacer().ReplaceAsync(
            await SpearmenCollection(models: 10), EmptyCollection(), ShelfReason.ReplacedByNew, _store.Shelf);

        Assert.Equal(oldest, result.Dropped);
        Assert.Equal(CollectionShelf.Capacity, _store.Shelf.Count);
        Assert.DoesNotContain(oldest, _store.Shelf);
    }

    [Fact]
    public async Task Replace_CurrentIsEmpty_ShelvesNothing()
    {
        CollectionReplacement result = await Replacer().ReplaceAsync(
            EmptyCollection(), await SpearmenCollection(models: 10), ShelfReason.ReplacedByImport, _store.Shelf);

        Assert.True(result.Replaced);
        Assert.Equal(["collection"], _store.Writes);
    }

    private CollectionReplacer Replacer()
    {
        return new CollectionReplacer(_store, _serializer);
    }

    private async Task<(Collection Current, Collection Opened, ShelvedCollection Copy)> CurrentAndShelved()
    {
        Collection current = await SpearmenCollection(models: 10);
        Collection opened = await SpearmenCollection(models: 20);
        ShelvedCollection copy = Copy(_serializer.Serialize(opened));
        _store.Collection = _serializer.Serialize(current);
        _store.Shelf = [copy];
        return (current, opened, copy);
    }

    internal static async Task<Collection> SpearmenCollection(int models)
    {
        return CollectionMatcherTests.CollectionOf(await CollectionMatcherTests.SpearmenEntry(models));
    }

    private static Collection EmptyCollection()
    {
        return new Collection { System = GameSystems.War };
    }

    internal static ShelvedCollection Copy(string json)
    {
        return new ShelvedCollection
        {
            Id = Guid.NewGuid(),
            Reason = ShelfReason.ReplacedByNew,
            ShelvedAt = new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero),
            Json = json,
        };
    }

    internal static CollectionSerializer CreateSerializer()
    {
        GameSystemService system = new();
        system.Initialize(GameSystems.War);
        ArmyListSerializer listSerializer = new(TestHelpers.RepoFor(GameSystems.War), system);
        return new CollectionSerializer(TestHelpers.RepoFor(GameSystems.War), system, listSerializer);
    }
}
