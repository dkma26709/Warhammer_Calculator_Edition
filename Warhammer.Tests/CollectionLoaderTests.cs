using System.Text.Json.Nodes;
using Warhammer.Models.Domain;
using Warhammer.Services;

namespace Warhammer.Tests;

public class CollectionLoaderTests
{
    private readonly RecordingCollectionStore _store = new();
    private readonly CollectionSerializer _serializer = CollectionReplacerTests.CreateSerializer();

    [Fact]
    public async Task Load_NothingSaved_MayBeEdited()
    {
        CollectionLoad load = await new CollectionLoader(_store, _serializer).LoadAsync();

        Assert.True(load.CanEdit);
        Assert.Null(load.Collection);
        Assert.Null(load.Message);
    }

    [Fact]
    public async Task Load_CleanSave_OpensAndWritesNothing()
    {
        _store.Collection = _serializer.Serialize(await CollectionReplacerTests.SpearmenCollection(models: 10));

        CollectionLoad load = await new CollectionLoader(_store, _serializer).LoadAsync();

        Assert.True(load.CanEdit);
        Assert.Single(load.Collection!.Entries);
        Assert.Null(load.Message);
        Assert.Empty(_store.Writes);
    }

    [Fact]
    public async Task Load_UnreadableSave_IsShelvedBeforeItIsCleared()
    {
        _store.Collection = "{ not json";

        CollectionLoad load = await new CollectionLoader(_store, _serializer).LoadAsync();

        Assert.True(load.CanEdit);
        Assert.True(load.IsError);
        Assert.Equal(["shelf:1", "cleared"], _store.Writes);
        ShelvedCollection copy = Assert.Single(load.Shelf);
        Assert.Equal("{ not json", copy.Json);
        Assert.Equal(ShelfReason.WouldNotOpen, copy.Reason);
    }

    [Fact]
    public async Task Load_UnreadableSaveAndNoRoom_KeepsItAndForbidsEditing()
    {
        _store.Collection = "{ not json";
        _store.RefusesShelf = true;

        CollectionLoad load = await new CollectionLoader(_store, _serializer).LoadAsync();

        Assert.False(load.CanEdit);
        Assert.Equal("{ not json", load.UnshelvedCopy);
        Assert.Equal("{ not json", _store.Collection);
        Assert.Empty(_store.Writes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Load_SaveWithWarnings_MayBeEditedOnlyOnceShelved(bool shelfIsFull)
    {
        string saved = await SaveWithAnUnknownUnit();
        _store.Collection = saved;
        _store.RefusesShelf = shelfIsFull;

        CollectionLoad load = await new CollectionLoader(_store, _serializer).LoadAsync();

        Assert.Equal(!shelfIsFull, load.CanEdit);
        Assert.Equal(shelfIsFull ? saved : null, load.UnshelvedCopy);
        Assert.Equal(shelfIsFull ? 0 : 1, load.Shelf.Count);
        Assert.Contains("Imaginary Pikemen", load.Message);
        Assert.NotNull(load.Collection);
        Assert.Equal(saved, _store.Collection);
    }

    [Fact]
    public async Task Load_SameWarningsOnEveryVisit_ShelvesTheSaveOnce()
    {
        _store.Collection = await SaveWithAnUnknownUnit();

        await new CollectionLoader(_store, _serializer).LoadAsync();
        CollectionLoad second = await new CollectionLoader(_store, _serializer).LoadAsync();

        Assert.Single(second.Shelf);
        Assert.Equal(["shelf:1"], _store.Writes);
    }

    [Fact]
    public async Task Load_ShelfFull_ReportsTheCopyItLetGo()
    {
        _store.Shelf = Enumerable.Range(0, CollectionShelf.Capacity).Select(i => CollectionReplacerTests.Copy($"copy {i}")).ToList();
        ShelvedCollection oldest = _store.Shelf[^1];
        _store.Collection = "{ not json";

        CollectionLoad load = await new CollectionLoader(_store, _serializer).LoadAsync();

        Assert.Equal(oldest, load.Dropped);
    }

    [Fact]
    public async Task Load_ArmyDataCannotBeFetched_TouchesNothingAndForbidsEditing()
    {
        string saved = _serializer.Serialize(await CollectionReplacerTests.SpearmenCollection(models: 10));
        _store.Collection = saved;
        using TemporaryFolder emptyFolder = new();

        CollectionLoad load = await new CollectionLoader(_store, CollectionSerializerTests.SerializerOver(emptyFolder.Path)).LoadAsync();

        Assert.False(load.CanEdit);
        Assert.Null(load.UnshelvedCopy);
        Assert.Contains("untouched", load.Message);
        Assert.Equal(saved, _store.Collection);
        Assert.Empty(_store.Writes);
    }

    private async Task<string> SaveWithAnUnknownUnit()
    {
        Collection collection = await CollectionReplacerTests.SpearmenCollection(models: 10);
        JsonObject json = JsonNode.Parse(_serializer.Serialize(collection))!.AsObject();
        json["entries"]![0]!["unit"]!["unitName"] = "Imaginary Pikemen";
        return json.ToJsonString();
    }
}
