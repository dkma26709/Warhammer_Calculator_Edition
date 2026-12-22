using System.Text.Json.Nodes;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Services;

namespace Warhammer.Tests;

public class CollectionSerializerTests
{
    [Fact]
    public async Task RoundTrip_EntryWithPinsNoteAndBattleStandard_ComesBackTheSame()
    {
        CollectionEntry spearmen = await CollectionMatcherTests.SpearmenEntry(models: 20, pinnedChoice: "pikes");
        spearmen.Configuration.HasStandardBearer = true;
        spearmen.Pins.StandardBearer = true;
        spearmen.Note = "magnetised arms";
        CollectionEntry scarVeteran = await CollectionMatcherTests.ScarVeteranEntry(mount: "Cold One", pinMount: true);
        scarVeteran.Configuration.Loadout.IsBattleStandardBearer = true;
        Collection original = CollectionMatcherTests.CollectionOf(spearmen, scarVeteran);
        original.Name = "Daniel's models";
        CollectionSerializer serializer = CreateSerializer();

        CollectionImportResult result = await serializer.DeserializeAsync(serializer.Serialize(original));

        Assert.True(result.Success);
        Assert.Empty(result.Warnings);
        Collection loaded = result.Collection!;
        Assert.Equal("Daniel's models", loaded.Name);
        Assert.Equal(2, loaded.Entries.Count);

        CollectionEntry loadedSpearmen = loaded.Entries[0];
        Assert.Equal(spearmen.Id, loadedSpearmen.Id);
        Assert.Equal(FactionKey.TheEmpire, loadedSpearmen.Faction);
        Assert.Equal(20, loadedSpearmen.Configuration.ModelCount);
        Assert.Equal(spearmen.Pins.OptionIndices, loadedSpearmen.Pins.OptionIndices);
        Assert.Equal(spearmen.Configuration.SelectedUpgrades, loadedSpearmen.Configuration.SelectedUpgrades);
        Assert.True(loadedSpearmen.Pins.StandardBearer);
        Assert.True(loadedSpearmen.Configuration.HasStandardBearer);
        Assert.Equal("magnetised arms", loadedSpearmen.Note);

        CollectionEntry loadedScarVeteran = loaded.Entries[1];
        Assert.True(loadedScarVeteran.CanBeBattleStandardBearer);
        Assert.Equal(scarVeteran.Pins.OptionIndices, loadedScarVeteran.Pins.OptionIndices);
    }

    [Fact]
    public async Task Deserialize_SavedForAnotherSystem_IsRefused()
    {
        Collection original = CollectionMatcherTests.CollectionOf(await CollectionMatcherTests.SpearmenEntry(models: 10));
        CollectionSerializer serializer = CreateSerializer();
        JsonObject json = JsonNode.Parse(serializer.Serialize(original))!.AsObject();
        json["system"] = GameSystems.WapV2;

        CollectionImportResult result = await serializer.DeserializeAsync(json.ToJsonString());

        Assert.False(result.Success);
        Assert.Contains("current system", Assert.Single(result.Errors));
    }

    [Fact]
    public async Task Deserialize_UnitTheFactionNoLongerHas_IsSkippedWithAWarning()
    {
        Collection original = CollectionMatcherTests.CollectionOf(await CollectionMatcherTests.SpearmenEntry(models: 10));
        CollectionSerializer serializer = CreateSerializer();
        JsonObject json = JsonNode.Parse(serializer.Serialize(original))!.AsObject();
        json["entries"]![0]!["unit"]!["unitName"] = "Imaginary Pikemen";

        CollectionImportResult result = await serializer.DeserializeAsync(json.ToJsonString());

        Assert.True(result.Success);
        Assert.Empty(result.Collection!.Entries);
        Assert.Contains("Imaginary Pikemen", Assert.Single(result.Warnings));
    }

    [Theory]
    [InlineData("entries")]
    [InlineData("unit")]
    [InlineData("faction")]
    public async Task Deserialize_NullWhereAValueBelongs_DoesNotThrow(string nulledField)
    {
        Collection original = CollectionMatcherTests.CollectionOf(await CollectionMatcherTests.SpearmenEntry(models: 10));
        CollectionSerializer serializer = CreateSerializer();
        JsonObject json = JsonNode.Parse(serializer.Serialize(original))!.AsObject();
        if (nulledField == "entries")
        {
            json["entries"] = null;
        }
        else
        {
            json["entries"]![0]![nulledField] = null;
        }

        CollectionImportResult result = await serializer.DeserializeAsync(json.ToJsonString());

        Assert.True(result.Success);
        Assert.Empty(result.Collection!.Entries);
    }

    [Fact]
    public async Task Deserialize_TwoEntriesSharingAnId_GetDistinctIds()
    {
        CollectionEntry first = await CollectionMatcherTests.SpearmenEntry(models: 10);
        CollectionEntry second = await CollectionMatcherTests.SpearmenEntry(models: 20);
        Collection original = CollectionMatcherTests.CollectionOf(first, second);
        CollectionSerializer serializer = CreateSerializer();
        JsonObject json = JsonNode.Parse(serializer.Serialize(original))!.AsObject();
        json["entries"]![1]!["id"] = first.Id.ToString();

        CollectionImportResult result = await serializer.DeserializeAsync(json.ToJsonString());

        Assert.Equal(2, result.Collection!.Entries.Count);
        Assert.Equal(first.Id, result.Collection.Entries[0].Id);
        Assert.NotEqual(first.Id, result.Collection.Entries[1].Id);
    }

    [Fact]
    public async Task Deserialize_PinOutOfRangeOrNotPinnable_IsDroppedWithAWarning()
    {
        CollectionEntry spearmen = await CollectionMatcherTests.SpearmenEntry(models: 10, pinnedChoice: "pikes");
        int pikeOptionIndex = Assert.Single(spearmen.Pins.OptionIndices);
        int commandOptionIndex = spearmen.Configuration.ResolvedUnit.Options.ToList().FindIndex(option => option.Type == "command");
        CollectionSerializer serializer = CreateSerializer();
        JsonObject json = JsonNode.Parse(serializer.Serialize(CollectionMatcherTests.CollectionOf(spearmen)))!.AsObject();
        json["entries"]![0]!["pins"]!["options"] = new JsonArray(pikeOptionIndex, -1, 999, commandOptionIndex);

        CollectionImportResult result = await serializer.DeserializeAsync(json.ToJsonString());

        Assert.Equal([pikeOptionIndex], result.Collection!.Entries[0].Pins.OptionIndices);
        Assert.Equal(3, result.Warnings.Count);
    }

    [Fact]
    public async Task Deserialize_OptionsChangedSinceSaved_KeepsTheEntryWithAWarning()
    {
        Collection original = CollectionMatcherTests.CollectionOf(await CollectionMatcherTests.SpearmenEntry(models: 10, pinnedChoice: "pikes"));
        CollectionSerializer serializer = CreateSerializer();
        JsonObject json = JsonNode.Parse(serializer.Serialize(original))!.AsObject();
        json["entries"]![0]!["optionsFingerprint"] = "0000000000000000";

        CollectionImportResult result = await serializer.DeserializeAsync(json.ToJsonString());

        Assert.Single(result.Collection!.Entries);
        Assert.Single(result.Collection.Entries[0].Pins.OptionIndices);
        Assert.Contains("options have changed", Assert.Single(result.Warnings));
    }

    [Fact]
    public async Task Deserialize_NoFingerprint_IsReadWithoutAWarning()
    {
        Collection original = CollectionMatcherTests.CollectionOf(await CollectionMatcherTests.SpearmenEntry(models: 10));
        CollectionSerializer serializer = CreateSerializer();
        JsonObject json = JsonNode.Parse(serializer.Serialize(original))!.AsObject();
        Assert.NotNull(json["entries"]![0]!["optionsFingerprint"]);
        json["entries"]![0]!.AsObject().Remove("optionsFingerprint");

        CollectionImportResult result = await serializer.DeserializeAsync(json.ToJsonString());

        Assert.Single(result.Collection!.Entries);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public async Task Deserialize_ArmyDataCannotBeFetched_ThrowsRatherThanCallingTheFileUnreadable()
    {
        string json = CreateSerializer().Serialize(CollectionMatcherTests.CollectionOf(await CollectionMatcherTests.SpearmenEntry(models: 10)));
        using TemporaryFolder emptyFolder = new();
        CollectionSerializer serializer = SerializerOver(emptyFolder.Path);

        await Assert.ThrowsAsync<CollectionDataUnavailableException>(() => serializer.DeserializeAsync(json));
    }

    [Fact]
    public async Task Serialize_EmptyNote_IsLeftOut()
    {
        Collection original = CollectionMatcherTests.CollectionOf(await CollectionMatcherTests.SpearmenEntry(models: 10));

        string json = CreateSerializer().Serialize(original);

        Assert.DoesNotContain("\"note\"", json);
        Assert.Contains(CollectionDto.CurrentSchema, json);
    }

    [Fact]
    public async Task CopyEntry_PinnedEntryWithNote_IsAnIndependentCopyWithANewId()
    {
        CollectionEntry original = await CollectionMatcherTests.SpearmenEntry(models: 20, pinnedChoice: "pikes");
        original.Note = "half painted";
        original.Pins.StandardBearer = true;

        CollectionEntry? copy = await CreateSerializer().CopyEntryAsync(original);

        Assert.NotNull(copy);
        Assert.NotEqual(original.Id, copy.Id);
        Assert.Equal("half painted", copy.Note);
        Assert.Equal(original.Pins.OptionIndices, copy.Pins.OptionIndices);
        Assert.True(copy.Pins.StandardBearer);
        Assert.Equal(original.Configuration.SelectedUpgrades, copy.Configuration.SelectedUpgrades);

        copy.Configuration.ModelCount = 5;
        copy.Pins.OptionIndices.Clear();
        Assert.Equal(20, original.Configuration.ModelCount);
        Assert.NotEmpty(original.Pins.OptionIndices);
    }

    [Fact]
    public async Task Deserialize_ArmyListFile_IsRefused()
    {
        CollectionEntry spearmen = await CollectionMatcherTests.SpearmenEntry(models: 10);
        ArmyList list = new() { Faction = FactionKey.TheEmpire, PointsTarget = 2000 };
        list.Units.Add(spearmen.Configuration);
        GameSystemService system = new();
        system.Initialize(GameSystems.War);
        string json = new ArmyListSerializer(TestHelpers.RepoFor(GameSystems.War), system).Serialize(list);

        CollectionImportResult result = await CreateSerializer().DeserializeAsync(json);

        Assert.False(result.Success);
        Assert.Contains("not a collection file", Assert.Single(result.Errors));
    }

    [Fact]
    public async Task Deserialize_LaterCollectionSchema_OpensWithAWarning()
    {
        CollectionSerializer serializer = CreateSerializer();
        Collection original = CollectionMatcherTests.CollectionOf(await CollectionMatcherTests.SpearmenEntry(models: 10));
        JsonObject json = JsonNode.Parse(serializer.Serialize(original))!.AsObject();
        json["schema"] = CollectionDto.SchemaFamily + "v99";

        CollectionImportResult result = await serializer.DeserializeAsync(json.ToJsonString());

        Assert.True(result.Success);
        Assert.Contains("v99", Assert.Single(result.Warnings));
        Assert.Single(result.Collection!.Entries);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("pins")]
    [InlineData("unit")]
    public async Task Deserialize_OneMalformedEntry_CostsOnlyThatEntry(string malformedField)
    {
        CollectionSerializer serializer = CreateSerializer();
        Collection original = CollectionMatcherTests.CollectionOf(
            await CollectionMatcherTests.SpearmenEntry(models: 10),
            await CollectionMatcherTests.SpearmenEntry(models: 20));
        JsonObject json = JsonNode.Parse(serializer.Serialize(original))!.AsObject();
        json["entries"]![0]![malformedField] = "1";

        CollectionImportResult result = await serializer.DeserializeAsync(json.ToJsonString());

        Assert.True(result.Success);
        Assert.Single(result.Warnings);
        Assert.Equal(20, Assert.Single(result.Collection!.Entries).Configuration.ModelCount);
    }

    [Fact]
    public async Task Deserialize_NullName_GetsTheDefaultName()
    {
        CollectionSerializer serializer = CreateSerializer();
        JsonObject json = JsonNode.Parse(serializer.Serialize(CollectionMatcherTests.CollectionOf()))!.AsObject();
        json["name"] = null;

        CollectionImportResult result = await serializer.DeserializeAsync(json.ToJsonString());

        Assert.Equal(CollectionDto.DefaultName, result.Collection!.Name);
    }

    [Fact]
    public async Task RoundTrip_ChooseAnyPicksCommandGearAndCommandPins_ComeBackTheSame()
    {
        Unit unit = await CollectionMatcherTests.UnitNamed(FactionKey.Dwarfs, "Warriors");
        CollectionEntry warriors = new() { Faction = FactionKey.Dwarfs, Configuration = new UnitConfiguration(unit) };
        (int gearOptionIndex, _) = CollectionMatcherTests.FindChoice(unit, "equipment", "Shields");
        warriors.Configuration.SelectedMultiUpgrades[gearOptionIndex] = [0, 1];
        warriors.Pins.OptionIndices.Add(gearOptionIndex);
        CollectionEntry spearmen = await CollectionMatcherTests.SpearmenEntry(models: 20);
        spearmen.Configuration.HasChampion = true;
        CollectionMatcherTests.GiveLeaderPistol(spearmen.Configuration);
        spearmen.Pins.Champion = true;
        spearmen.Pins.Musician = true;
        spearmen.Pins.CommandUpgrades = true;
        CollectionSerializer serializer = CreateSerializer();

        CollectionImportResult result = await serializer.DeserializeAsync(
            serializer.Serialize(CollectionMatcherTests.CollectionOf(warriors, spearmen)));

        Assert.Empty(result.Warnings);
        CollectionEntry loadedWarriors = result.Collection!.Entries[0];
        Assert.Equal([0, 1], loadedWarriors.Configuration.SelectedMultiUpgrades[gearOptionIndex]);
        Assert.Equal(warriors.Pins.OptionIndices, loadedWarriors.Pins.OptionIndices);
        CollectionEntry loadedSpearmen = result.Collection.Entries[1];
        Assert.Equal(spearmen.Configuration.SelectedCommandUpgrades, loadedSpearmen.Configuration.SelectedCommandUpgrades);
        Assert.True(loadedSpearmen.Pins.Champion);
        Assert.True(loadedSpearmen.Pins.Musician);
        Assert.True(loadedSpearmen.Pins.CommandUpgrades);
        Assert.False(loadedSpearmen.Pins.StandardBearer);
    }

    [Fact]
    public async Task CopyEntry_CommandAndBattleStandard_AreCopied()
    {
        CollectionEntry spearmen = await CollectionMatcherTests.SpearmenEntry(models: 20);
        spearmen.Configuration.HasChampion = true;
        spearmen.Configuration.HasMusician = true;
        CollectionEntry scarVeteran = await CollectionMatcherTests.ScarVeteranEntry(mount: null, pinMount: false);
        scarVeteran.Configuration.Loadout.IsBattleStandardBearer = true;

        CollectionEntry? spearmenCopy = await CreateSerializer().CopyEntryAsync(spearmen);
        CollectionEntry? scarVeteranCopy = await CreateSerializer().CopyEntryAsync(scarVeteran);

        Assert.True(spearmenCopy!.Configuration.HasChampion);
        Assert.True(spearmenCopy.Configuration.HasMusician);
        Assert.False(spearmenCopy.Configuration.HasStandardBearer);
        Assert.True(scarVeteranCopy!.CanBeBattleStandardBearer);
    }

    /// <summary>A serializer whose army data is read from <paramref name="wwwroot"/>.</summary>
    internal static CollectionSerializer SerializerOver(string wwwroot)
    {
        HttpClient http = new(new FileBasedHttpHandler(wwwroot)) { BaseAddress = new Uri("http://localhost/") };
        GameSystemService system = new();
        system.Initialize(GameSystems.War);
        GameDataRepository repo = new(new CoreRulesService(http, system), new FactionDataService(http, system), system);
        return new CollectionSerializer(repo, system, new ArmyListSerializer(repo, system));
    }

    private static CollectionSerializer CreateSerializer()
    {
        GameSystemService system = new();
        system.Initialize(GameSystems.War);
        ArmyListSerializer listSerializer = new(TestHelpers.RepoFor(GameSystems.War), system);
        return new CollectionSerializer(TestHelpers.RepoFor(GameSystems.War), system, listSerializer);
    }
}
