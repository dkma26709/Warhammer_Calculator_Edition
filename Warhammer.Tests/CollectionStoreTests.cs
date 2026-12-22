using Microsoft.JSInterop;
using Warhammer.Models.Domain;
using Warhammer.Services;

namespace Warhammer.Tests;

public class CollectionStoreTests
{
    [Fact]
    public async Task Save_ThenLoad_ReturnsTheSameJson()
    {
        LocalStorageCollectionStore store = CreateStore(GameSystems.War, new FakeLocalStorage());

        bool saved = await store.SaveAsync("{\"name\":\"mine\"}");

        Assert.True(saved);
        Assert.Equal("{\"name\":\"mine\"}", await store.LoadAsync());
    }

    [Fact]
    public async Task Save_StorageFull_ReportsFalse()
    {
        FakeLocalStorage storage = new() { IsFull = true };

        bool saved = await CreateStore(GameSystems.War, storage).SaveAsync("mine");

        Assert.False(saved);
        Assert.Empty(storage.Items);
    }

    [Fact]
    public async Task SaveShelf_ThenLoad_KeepsEveryCopyApartFromTheCollection()
    {
        FakeLocalStorage storage = new();
        LocalStorageCollectionStore store = CreateStore(GameSystems.War, storage);
        ShelvedCollection newer = Shelved("newer", ShelfReason.ReplacedByNew);
        ShelvedCollection older = Shelved("older", ShelfReason.WouldNotOpen);

        await store.SaveAsync("current");
        Assert.True(await store.SaveShelfAsync([newer, older]));
        await store.ClearAsync();

        Assert.Null(await store.LoadAsync());
        Assert.Equal([newer, older], await store.LoadShelfAsync());
        Assert.Equal(ArmyListStorage.CollectionShelfKey(GameSystems.War), Assert.Single(storage.Items.Keys));
    }

    [Fact]
    public async Task SaveShelf_Empty_RemovesTheKey()
    {
        FakeLocalStorage storage = new();
        LocalStorageCollectionStore store = CreateStore(GameSystems.War, storage);
        await store.SaveShelfAsync([Shelved("older", ShelfReason.ReplacedByNew)]);

        await store.SaveShelfAsync([]);

        Assert.Empty(storage.Items);
        Assert.Empty(await store.LoadShelfAsync());
    }

    [Fact]
    public async Task LoadShelf_NotAShelf_ReadsAsEmpty()
    {
        FakeLocalStorage storage = new();
        storage.Items[ArmyListStorage.CollectionShelfKey(GameSystems.War)] = "{ not json";

        Assert.Empty(await CreateStore(GameSystems.War, storage).LoadShelfAsync());
    }

    [Fact]
    public async Task Save_WritesUnderTheActiveSystemsKey()
    {
        FakeLocalStorage storage = new();

        await CreateStore(GameSystems.War, storage).SaveAsync("war models");

        string key = Assert.Single(storage.Items.Keys);
        Assert.Equal(ArmyListStorage.CollectionKey(GameSystems.War), key);
    }

    [Fact]
    public async Task Load_BlankValue_ReadsAsNone()
    {
        FakeLocalStorage storage = new();
        storage.Items[ArmyListStorage.CollectionKey(GameSystems.War)] = "   ";

        Assert.Null(await CreateStore(GameSystems.War, storage).LoadAsync());
    }

    [Theory]
    [InlineData("SomethingNewer")]
    [InlineData("7")]
    [InlineData("")]
    public async Task LoadShelf_ReasonThisBuildDoesNotKnow_KeepsTheCopyAndCanBeDescribed(string reason)
    {
        FakeLocalStorage storage = new();
        storage.Items[ArmyListStorage.CollectionShelfKey(GameSystems.War)] = $$"""[{"reason":"{{reason}}","json":"mine"}]""";

        ShelvedCollection copy = Assert.Single(await CreateStore(GameSystems.War, storage).LoadShelfAsync());

        Assert.Equal("mine", copy.Json);
        Assert.Equal("Would not open", CollectionShelf.Describe(copy.Reason));
    }

    [Fact]
    public async Task LoadShelf_NullElementAndRepeatedId_KeepsTheCopiesApart()
    {
        FakeLocalStorage storage = new();
        storage.Items[ArmyListStorage.CollectionShelfKey(GameSystems.War)] = """[null,{"json":"one"},{"json":"two"}]""";

        IReadOnlyList<ShelvedCollection> shelf = await CreateStore(GameSystems.War, storage).LoadShelfAsync();

        Assert.Equal(["one", "two"], shelf.Select(copy => copy.Json));
        Assert.NotEqual(shelf[0].Id, shelf[1].Id);
    }

    private static ShelvedCollection Shelved(string json, ShelfReason reason)
    {
        return new ShelvedCollection
        {
            Id = Guid.NewGuid(),
            Reason = reason,
            ShelvedAt = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero),
            Json = json,
        };
    }

    private static LocalStorageCollectionStore CreateStore(string system, FakeLocalStorage storage)
    {
        GameSystemService systemService = new();
        systemService.Initialize(system);
        return new LocalStorageCollectionStore(storage, systemService);
    }

    /// <summary>Answers the three localStorage calls of army-builder.js from a dictionary.</summary>
    private sealed class FakeLocalStorage : IJSRuntime
    {
        public Dictionary<string, string> Items { get; } = new();

        /// <summary>Refuses every write, as a browser at its storage quota does.</summary>
        public bool IsFull { get; init; }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            string key = (string)args![0]!;
            switch (identifier)
            {
                case "armyBuilder.loadLocal":
                    object? value = Items.GetValueOrDefault(key);
                    return ValueTask.FromResult((TValue)value!);
                case "armyBuilder.saveLocal":
                    if (IsFull)
                    {
                        return ValueTask.FromResult((TValue)(object)false);
                    }

                    Items[key] = (string)args[1]!;
                    return ValueTask.FromResult((TValue)(object)true);
                case "armyBuilder.clearLocal":
                    Items.Remove(key);
                    return ValueTask.FromResult((TValue)(object)true);
                default:
                    throw new InvalidOperationException($"Unexpected JS call {identifier}.");
            }
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            return InvokeAsync<TValue>(identifier, args);
        }
    }
}
