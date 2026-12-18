using Microsoft.JSInterop;
using Warhammer.Models.Domain;
using Warhammer.Services;

namespace Warhammer.Tests;

public class CollectionStoreTests
{
    [Fact]
    public async Task SaveThenLoad_ReturnsTheSameJson()
    {
        LocalStorageCollectionStore store = CreateStore(GameSystems.War, new FakeLocalStorage());

        await store.SaveAsync("{\"name\":\"mine\"}");

        Assert.Equal("{\"name\":\"mine\"}", await store.LoadAsync());
    }

    [Fact]
    public async Task SetAside_IsKeptApartFromTheCollection()
    {
        FakeLocalStorage storage = new();
        LocalStorageCollectionStore store = CreateStore(GameSystems.War, storage);

        await store.SaveAsync("current");
        await store.SetAsideAsync("older");
        await store.ClearAsync();

        Assert.Null(await store.LoadAsync());
        Assert.Equal("older", await store.LoadSetAsideAsync());
        Assert.Equal(ArmyListStorage.CollectionSetAsideKey(GameSystems.War), Assert.Single(storage.Items.Keys));
    }

    [Fact]
    public async Task EachSystem_HasItsOwnCollection()
    {
        FakeLocalStorage storage = new();
        await CreateStore(GameSystems.War, storage).SaveAsync("war models");

        string? otherSystem = await CreateStore(GameSystems.WapV2, storage).LoadAsync();

        Assert.Null(otherSystem);
    }

    [Fact]
    public async Task Load_BlankValue_ReadsAsNone()
    {
        FakeLocalStorage storage = new();
        storage.Items[ArmyListStorage.CollectionKey(GameSystems.War)] = "   ";

        Assert.Null(await CreateStore(GameSystems.War, storage).LoadAsync());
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

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            string key = (string)args![0]!;
            switch (identifier)
            {
                case "armyBuilder.loadLocal":
                    object? value = Items.GetValueOrDefault(key);
                    return ValueTask.FromResult((TValue)value!);
                case "armyBuilder.saveLocal":
                    Items[key] = (string)args[1]!;
                    return ValueTask.FromResult(default(TValue)!);
                case "armyBuilder.clearLocal":
                    Items.Remove(key);
                    return ValueTask.FromResult(default(TValue)!);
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
