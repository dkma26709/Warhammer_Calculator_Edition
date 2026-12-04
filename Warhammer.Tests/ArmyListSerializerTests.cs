using System.Text.Json.Nodes;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;
using Warhammer.Services;

namespace Warhammer.Tests;

public class ArmyListSerializerTests
{
    // Lightweight IGameDataRepository stub — only the methods the serializer calls.
    private sealed class StubRepo : IGameDataRepository
    {
        private readonly IReadOnlyList<Unit> _units;
        public StubRepo(params Unit[] units) => _units = units;

        /// <summary>Faction upgrade and magic item entries the serializer resolves picks against.</summary>
        public FactionExtrasData Extras { get; init; } = new();

        /// <summary>The common magic items every faction may take.</summary>
        public IReadOnlyList<MagicItemEntry> CommonItems { get; init; } = [];

        /// <summary>The factions the stubbed system ships; every enum member unless a test narrows it.</summary>
        public IReadOnlyList<FactionKey> Factions { get; init; } = FactionKeyExtensions.All;

        public Task EnsureLoadedAsync() => Task.CompletedTask;
        public IReadOnlyList<FactionKey> AllFactions => Factions;
        public string GetFactionDisplayName(FactionKey faction) => faction.ToString();
        public Task<IReadOnlyList<Unit>> GetUnitsAsync(FactionKey faction) => Task.FromResult(_units);
        public Task<FactionExtrasData> GetFactionExtrasAsync(FactionKey faction) =>
            Task.FromResult(Extras);
        public Task<IReadOnlyList<MagicItemEntry>> GetCommonMagicItemsAsync() =>
            Task.FromResult(CommonItems);
        public Task<CompositionRules> GetCompositionRulesAsync() =>
            Task.FromResult(TestCompositionRules.WapV2);
        public Weapon? GetWeapon(CloseCombatWeaponKey key) => null;
        public Weapon GetHandWeapon() => throw new NotImplementedException();
        public Armour? GetArmour(ArmourKey key) => null;
        public RollRequirement GetToHitRequirement(int attackerWS, int defenderWS) => RollRequirement.Plain(4);
        public RollRequirement GetToWoundRequirement(int strength, int toughness) => RollRequirement.Plain(4);
        public int GetArmourSaveModifier(int strength) => 0;
    }

    /// <summary>A system service pinned to wap-v2, the system these lists and stubs were written for.</summary>
    private static GameSystemService WapV2System()
    {
        var service = new GameSystemService();
        service.Initialize(GameSystems.WapV2);
        return service;
    }

    [Fact]
    public void Serialize_ProducesSchemaAndFactionAndUnits()
    {
        var unit = TestHelpers.MakeUnit(name: "Warriors", points: 8);
        var list = new ArmyList
        {
            Faction = FactionKey.Dwarfs,
            PointsTarget = 2000,
            Name = "Test List",
            Units = { new UnitConfiguration(unit) { ModelCount = 25 } },
        };

        var serializer = new ArmyListSerializer(new StubRepo(unit), WapV2System());
        var json = serializer.Serialize(list);

        Assert.Contains("wap-army-list/v1", json);
        Assert.Contains("dwarfs", json);
        Assert.Contains("\"pointsTarget\": 2000", json);
        Assert.Contains("Warriors", json);
    }

    // ─── Composition overrides ──────────────────────────────────────

    [Fact]
    public void Serialize_OmitsComposition_WhenNothingIsOverridden()
    {
        var unit = TestHelpers.MakeUnit(name: "Warriors", points: 8);
        var list = new ArmyList { Faction = FactionKey.Dwarfs, PointsTarget = 2000 };

        var json = new ArmyListSerializer(new StubRepo(unit), WapV2System()).Serialize(list);

        Assert.DoesNotContain("composition", json);
    }

    [Fact]
    public async Task Composition_RoundTripsThroughExportAndImport()
    {
        var unit = TestHelpers.MakeUnit(name: "Warriors", points: 8);
        var list = new ArmyList
        {
            Faction = FactionKey.Dwarfs,
            PointsTarget = 2000,
            Units = { new UnitConfiguration(unit) { ModelCount = 10 } },
            Overrides = new CompositionOverrides
            {
                RareMax = new() { Value = 15, Unit = LimitUnit.Percent },
                CoreMin = new() { Value = 600, Unit = LimitUnit.Points },
                SingleUnitMax = new() { Value = 400, Unit = LimitUnit.Points },
                SpecialDuplicateLimit = 1,
            },
        };

        var serializer = new ArmyListSerializer(new StubRepo(unit), WapV2System());
        var json = serializer.Serialize(list);

        // The unit must survive as a name, not an enum ordinal.
        Assert.Contains("\"Percent\"", json);
        Assert.Contains("\"Points\"", json);

        var result = await serializer.DeserializeAsync(json);

        Assert.True(result.Success);
        var restored = result.List!.Overrides;
        Assert.Equal(15, restored.RareMax!.Value);
        Assert.Equal(LimitUnit.Percent, restored.RareMax.Unit);
        Assert.Equal(600, restored.CoreMin!.Value);
        Assert.Equal(LimitUnit.Points, restored.CoreMin.Unit);
        Assert.Equal(400, restored.SingleUnitMax!.Value);
        Assert.Equal(LimitUnit.Points, restored.SingleUnitMax.Unit);
        Assert.Equal(1, restored.SpecialDuplicateLimit);
        Assert.Null(restored.LordsMax);
        Assert.Null(restored.RareDuplicateLimit);
    }

    [Fact]
    public async Task SelectedMultiUpgrades_RoundTripThroughExportAndImport()
    {
        var unit = TestHelpers.MakeUnit(name: "Stegadon", points: 215);
        var original = new UnitConfiguration(unit);
        original.SelectedMultiUpgrades[1] = [0, 2];

        var list = new ArmyList
        {
            Faction = FactionKey.Lizardmen,
            PointsTarget = 2000,
            Units = { original },
        };

        var serializer = new ArmyListSerializer(new StubRepo(unit), WapV2System());
        var json = serializer.Serialize(list);
        var result = await serializer.DeserializeAsync(json);

        Assert.True(result.Success);
        var restored = result.List!.Units.Single();
        Assert.Equal(new List<int> { 0, 2 }, restored.SelectedMultiUpgrades[1]);
    }

    [Fact]
    public void Serialize_OmitsMultiUpgrades_WhenNoneSelected()
    {
        var unit = TestHelpers.MakeUnit(name: "Warriors", points: 8);
        var list = new ArmyList
        {
            Faction = FactionKey.Dwarfs,
            PointsTarget = 2000,
            Units = { new UnitConfiguration(unit) },
        };

        var json = new ArmyListSerializer(new StubRepo(unit), WapV2System()).Serialize(list);

        Assert.DoesNotContain("selectedMultiUpgrades", json);
    }

    [Fact]
    public async Task CommandUpgrades_RoundTripThroughExportAndImport()
    {
        var unit = TestHelpers.MakeUnit(name: "Handgunners", points: 8);
        var original = new UnitConfiguration(unit) { HasChampion = true };
        original.SelectCommandUpgrade(1, 0, 2);

        var list = new ArmyList
        {
            Faction = FactionKey.TheEmpire,
            PointsTarget = 2000,
            Units = { original },
        };

        var serializer = new ArmyListSerializer(new StubRepo(unit), new GameSystemService());
        var json = serializer.Serialize(list);
        var result = await serializer.DeserializeAsync(json);

        Assert.True(result.Success);
        var restored = result.List!.Units.Single();
        Assert.Equal(new CommandUpgradePick(1, 0, 2), Assert.Single(restored.SelectedCommandUpgrades));
    }

    [Fact]
    public void Serialize_OmitsCommandUpgrades_WhenNoneSelected()
    {
        var unit = TestHelpers.MakeUnit(name: "Warriors", points: 8);
        var list = new ArmyList
        {
            Faction = FactionKey.Dwarfs,
            PointsTarget = 2000,
            Units = { new UnitConfiguration(unit) },
        };

        var json = new ArmyListSerializer(new StubRepo(unit), new GameSystemService()).Serialize(list);

        Assert.DoesNotContain("commandUpgrades", json);
    }

    [Fact]
    public async Task LegacySingleCharacterOverride_LandsOnSingleUnitMax()
    {
        // A list saved while the cap was still character-only used "singleCharacterMax".
        var unit = TestHelpers.MakeUnit(name: "Warriors", points: 8);
        var json = """
        {
          "schema": "wap-army-list/v1",
          "system": "wap-v2",
          "faction": "dwarfs",
          "pointsTarget": 2000,
          "name": "Legacy List",
          "units": [ { "unitName": "Warriors", "modelCount": 10, "frontage": 5 } ],
          "composition": { "singleCharacterMax": { "value": 400, "unit": "Points" } }
        }
        """;

        var serializer = new ArmyListSerializer(new StubRepo(unit), WapV2System());
        var result = await serializer.DeserializeAsync(json);

        Assert.True(result.Success);
        Assert.Equal(400, result.List!.Overrides.SingleUnitMax!.Value);
        Assert.Equal(LimitUnit.Points, result.List.Overrides.SingleUnitMax.Unit);

        // Re-exporting writes the current name only.
        var rewritten = serializer.Serialize(result.List);
        Assert.Contains("singleUnitMax", rewritten);
        Assert.DoesNotContain("singleCharacterMax", rewritten);
    }

    [Fact]
    public async Task ListSavedWithoutComposition_ImportsWithNoOverrides()
    {
        // A wap-army-list/v1 file written before overrides existed.
        var unit = TestHelpers.MakeUnit(name: "Warriors", points: 8);
        var json = """
        {
          "schema": "wap-army-list/v1",
          "system": "wap-v2",
          "faction": "dwarfs",
          "pointsTarget": 2000,
          "name": "Legacy List",
          "units": [ { "unitName": "Warriors", "modelCount": 10, "frontage": 5 } ]
        }
        """;

        var serializer = new ArmyListSerializer(new StubRepo(unit), WapV2System());
        var result = await serializer.DeserializeAsync(json);

        Assert.True(result.Success);
        Assert.Empty(result.Warnings);
        Assert.True(result.List!.Overrides.IsEmpty);
    }

    [Fact]
    public async Task DeserializeAsync_RoundTripsAllFields()
    {
        var unit = TestHelpers.MakeUnit(name: "Warriors", points: 8, unitSize: "10+");
        var original = new UnitConfiguration(unit)
        {
            ModelCount = 25,
            Frontage = 5,
            HasChampion = true,
            HasMusician = true,
            HasStandardBearer = false,
            Loadout = { WizardLevel = 3, SelectedLore = "Lore of Fire" },
        };
        original.Loadout.SelectedSpells.Add("Fireball");
        original.Loadout.SelectedSpells.Add("Flame Storm");

        var list = new ArmyList
        {
            Faction = FactionKey.Dwarfs,
            PointsTarget = 1500,
            Name = "Roundtrip Army",
            Units = { original },
        };

        var serializer = new ArmyListSerializer(new StubRepo(unit), WapV2System());
        var json = serializer.Serialize(list);
        var result = await serializer.DeserializeAsync(json);

        Assert.True(result.Success);
        Assert.Equal(FactionKey.Dwarfs, result.List!.Faction);
        Assert.Equal(1500, result.List.PointsTarget);
        Assert.Equal("Roundtrip Army", result.List.Name);
        Assert.Single(result.List.Units);

        var copy = result.List.Units[0];
        Assert.Equal("Warriors", copy.ResolvedUnit.Name);
        Assert.Equal(25, copy.ModelCount);
        Assert.Equal(5, copy.Frontage);
        Assert.True(copy.HasChampion);
        Assert.True(copy.HasMusician);
        Assert.False(copy.HasStandardBearer);
        Assert.Equal(3, copy.Loadout.WizardLevel);
        Assert.Equal("Lore of Fire", copy.Loadout.SelectedLore);
        Assert.Equal(new[] { "Fireball", "Flame Storm" }, copy.Loadout.SelectedSpells);
    }

    [Fact]
    public async Task DeserializeAsync_InvalidJson_ReturnsError()
    {
        var serializer = new ArmyListSerializer(new StubRepo(), WapV2System());
        var result = await serializer.DeserializeAsync("{ this is not json");

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.StartsWith("Invalid JSON"));
    }

    [Fact]
    public async Task DeserializeAsync_UnknownFaction_ReturnsError()
    {
        var serializer = new ArmyListSerializer(new StubRepo(), WapV2System());
        var json = """{"schema":"wap-army-list/v1","faction":"not-a-faction","pointsTarget":2000,"name":"x","units":[]}""";

        var result = await serializer.DeserializeAsync(json);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("Unknown faction"));
    }

    [Fact]
    public async Task DeserializeAsync_FactionNotInCurrentSystem_ReturnsError()
    {
        var repo = new StubRepo { Factions = [FactionKey.Dwarfs] };
        var serializer = new ArmyListSerializer(repo, WapV2System());
        var json = """{"schema":"wap-army-list/v1","faction":"kislev","pointsTarget":2000,"name":"x","units":[]}""";

        var result = await serializer.DeserializeAsync(json);

        Assert.False(result.Success);
        Assert.Contains(result.Errors, e => e.Contains("not in the current system"));
    }

    [Fact]
    public async Task DeserializeAsync_UnknownUnit_WarnsAndSkips()
    {
        var warriors = TestHelpers.MakeUnit(name: "Warriors", points: 8);
        var serializer = new ArmyListSerializer(new StubRepo(warriors), WapV2System());
        var json = """
        {
          "schema": "wap-army-list/v1",
          "faction": "dwarfs",
          "pointsTarget": 2000,
          "name": "Test",
          "units": [
            { "unitName": "Warriors", "modelCount": 10 },
            { "unitName": "Ghost Unit", "modelCount": 1 }
          ]
        }
        """;

        var result = await serializer.DeserializeAsync(json);

        Assert.True(result.Success);
        Assert.Single(result.List!.Units);
        Assert.Equal("Warriors", result.List.Units[0].ResolvedUnit.Name);
        Assert.Contains(result.Warnings, w => w.Contains("Ghost Unit"));
    }

    [Fact]
    public async Task DeserializeAsync_SchemaMismatch_WarnsButContinues()
    {
        var warriors = TestHelpers.MakeUnit(name: "Warriors", points: 8);
        var serializer = new ArmyListSerializer(new StubRepo(warriors), WapV2System());
        var json = """
        {"schema":"wap-army-list/v0","faction":"dwarfs","pointsTarget":1000,"name":"Old","units":[]}
        """;

        var result = await serializer.DeserializeAsync(json);

        Assert.True(result.Success);
        Assert.Contains(result.Warnings, w => w.Contains("Schema"));
    }

    [Fact]
    public void Serialize_IncludesCurrentSystem()
    {
        var unit = TestHelpers.MakeUnit(name: "Warriors", points: 8);
        var list = new ArmyList
        {
            Faction = FactionKey.Dwarfs,
            PointsTarget = 2000,
            Units = { new UnitConfiguration(unit) },
        };

        var serializer = new ArmyListSerializer(new StubRepo(unit), WapV2System());
        var json = serializer.Serialize(list);

        Assert.Contains("\"system\": \"wap-v2\"", json);
    }

    [Fact]
    public async Task DeserializeAsync_MissingSystemField_TreatedAsWapV2()
    {
        // Exports from before multi-system support have no "system" property.
        var serializer = new ArmyListSerializer(new StubRepo(), WapV2System());
        var json = """{"schema":"wap-army-list/v1","faction":"dwarfs","pointsTarget":2000,"name":"Legacy","units":[]}""";

        var result = await serializer.DeserializeAsync(json);

        Assert.True(result.Success);
        Assert.DoesNotContain(result.Warnings, w => w.Contains("system"));
    }

    [Fact]
    public async Task DeserializeAsync_MissingSystemField_UnderWar_WarnsItWasSavedForWapV2()
    {
        // A pre-multi-system export stays a wap-v2 list even now that WAR is the default.
        var war = new GameSystemService();
        war.Initialize(GameSystems.War);
        var serializer = new ArmyListSerializer(new StubRepo(), war);
        var json = """{"schema":"wap-army-list/v1","faction":"dwarfs","pointsTarget":2000,"name":"Legacy","units":[]}""";

        var result = await serializer.DeserializeAsync(json);

        Assert.True(result.Success);
        Assert.Contains(result.Warnings, w => w.Contains("saved for system 'wap-v2'"));
    }

    [Fact]
    public async Task DeserializeAsync_DifferentSystem_WarnsButContinues()
    {
        var serializer = new ArmyListSerializer(new StubRepo(), WapV2System());
        var json = """{"schema":"wap-army-list/v1","system":"old-world","faction":"dwarfs","pointsTarget":2000,"name":"X","units":[]}""";

        var result = await serializer.DeserializeAsync(json);

        Assert.True(result.Success);
        Assert.Contains(result.Warnings, w => w.Contains("saved for system 'old-world'"));
    }

    [Fact]
    public async Task DeserializeAsync_FactionUpgrades_ResolvesCostsFromExtras()
    {
        // Saved lists store upgrade names only; costs are re-resolved from faction data.
        var warriors = TestHelpers.MakeUnit(name: "Warriors", points: 8);
        var repo = new StubRepo(warriors)
        {
            Extras = new FactionExtrasData
            {
                FactionUpgrades = new Dictionary<string, List<UpgradeEntry>>
                {
                    ["blessed_spawnings"] =
                    [
                        new UpgradeEntry { Name = "Blessed Spawning Of Chotec", Points = "10" },
                        new UpgradeEntry { Name = "Blessed Spawning Of Itzl", Points = "5" },
                    ],
                },
            },
        };
        var serializer = new ArmyListSerializer(repo, WapV2System());
        var json = """
        {
          "schema": "wap-army-list/v1",
          "faction": "dwarfs",
          "pointsTarget": 2000,
          "name": "Legacy",
          "units": [
            {
              "unitName": "Warriors",
              "modelCount": 10,
              "selectedFactionUpgrades": { "blessed_spawnings": ["Blessed Spawning Of Itzl"] }
            }
          ]
        }
        """;

        var result = await serializer.DeserializeAsync(json);

        Assert.True(result.Success);
        var picks = result.List!.Units[0].Loadout.SelectedFactionUpgrades["blessed_spawnings"];
        Assert.Equal("Blessed Spawning Of Itzl", Assert.Single(picks).Name);
        Assert.Equal(5, picks[0].PointsCost);
    }

    [Fact]
    public async Task DeserializeAsync_FactionUpgrades_UnknownName_ImportsAtZeroCost()
    {
        var warriors = TestHelpers.MakeUnit(name: "Warriors", points: 8);
        var serializer = new ArmyListSerializer(new StubRepo(warriors), WapV2System());
        var json = """
        {
          "schema": "wap-army-list/v1",
          "faction": "dwarfs",
          "pointsTarget": 2000,
          "name": "Legacy",
          "units": [
            {
              "unitName": "Warriors",
              "modelCount": 10,
              "selectedFactionUpgrades": { "blessed_spawnings": ["Retired Spawning"] }
            }
          ]
        }
        """;

        var result = await serializer.DeserializeAsync(json);

        Assert.True(result.Success);
        var picks = result.List!.Units[0].Loadout.SelectedFactionUpgrades["blessed_spawnings"];
        Assert.Equal(0, Assert.Single(picks).PointsCost);
    }

    [Fact]
    public async Task DeserializeAsync_FactionUpgrades_TieredPoints_ResolveForTheUnitsTroopType()
    {
        // A Knightly Order's price depends on who takes it; cavalry pay the per-model line.
        var knights = TestHelpers.MakeUnit(name: "Knights", troopType: "Cavalry", points: 20,
            options: [new UnitOption { Type = "faction_upgrade", FactionUpgrade = "knightly_orders" }]);
        var repo = new StubRepo(knights)
        {
            Extras = new FactionExtrasData
            {
                FactionUpgrades = new Dictionary<string, List<UpgradeEntry>>
                {
                    ["knightly_orders"] =
                    [
                        new UpgradeEntry
                        {
                            Name = "Knights Of The Twin-Tailed Orb",
                            Points = "Characters 15 points\nCavalry 2 points per model",
                        },
                    ],
                },
            },
        };
        var serializer = new ArmyListSerializer(repo, WapV2System());
        var json = """
        {
          "schema": "wap-army-list/v1",
          "faction": "the-empire",
          "pointsTarget": 2000,
          "name": "Orb",
          "units": [
            {
              "unitName": "Knights",
              "modelCount": 5,
              "selectedFactionUpgrades": { "knightly_orders": ["Knights Of The Twin-Tailed Orb"] }
            }
          ]
        }
        """;

        var result = await serializer.DeserializeAsync(json);

        Assert.True(result.Success);
        var unit = result.List!.Units[0];
        var pick = Assert.Single(unit.Loadout.SelectedFactionUpgrades["knightly_orders"]);
        Assert.Equal(2, pick.PointsCost);
        Assert.True(pick.PerModel);
        Assert.Equal(10, unit.FactionUpgradeCost);
    }

    /// <summary>A unit offering <paramref name="category"/> through a book line worded <paramref name="raw"/>.</summary>
    private static ArmyListSerializer SerializerForUpgradeLine(string category, string raw)
    {
        var unit = TestHelpers.MakeUnit(name: "Knights", troopType: "Cavalry", points: 20,
            options: [new UnitOption { Type = "faction_upgrade", FactionUpgrade = category, Raw = raw }]);
        var repo = new StubRepo(unit)
        {
            Extras = new FactionExtrasData
            {
                FactionUpgrades = new Dictionary<string, List<UpgradeEntry>>
                {
                    [category] =
                    [
                        new UpgradeEntry { Name = "First", Points = "5" },
                        new UpgradeEntry { Name = "Second", Points = "10" },
                        new UpgradeEntry { Name = "Third", Points = "15" },
                    ],
                },
            },
        };
        return new ArmyListSerializer(repo, WapV2System());
    }

    /// <summary>A list saving <paramref name="picks"/> (by default First and Second) on the stub unit.</summary>
    private static string ListWithUpgrades(string category, params string[] picks) => $$"""
        {
          "schema": "wap-army-list/v1",
          "faction": "the-empire",
          "pointsTarget": 2000,
          "name": "Picks",
          "units": [
            {
              "unitName": "Knights",
              "modelCount": 5,
              "selectedFactionUpgrades": { "{{category}}": [{{string.Join(", ", (picks.Length > 0 ? picks : ["First", "Second"]).Select(p => $"\"{p}\""))}}] }
            }
          ]
        }
        """;

    [Fact]
    public async Task DeserializeAsync_SingleChoiceCategory_KeepsTheFirstPick_AndWarns()
    {
        var serializer = SerializerForUpgradeLine("knightly_orders", "May be upgraded to a Knightly Order no points limit");

        var result = await serializer.DeserializeAsync(ListWithUpgrades("knightly_orders"));

        Assert.True(result.Success);
        var pick = Assert.Single(result.List!.Units[0].Loadout.SelectedFactionUpgrades["knightly_orders"]);
        Assert.Equal("First", pick.Name);
        var warning = Assert.Single(result.Warnings);
        Assert.Contains("Knights", warning);
        Assert.Contains("knightly orders", warning);
        Assert.Contains("'Second'", warning);
    }

    [Fact]
    public async Task DeserializeAsync_MultiPickCategory_KeepsEveryPick_WithoutWarning()
    {
        var serializer = SerializerForUpgradeLine("quirks_of_character", "May take Quirks of Character no points limit");

        var result = await serializer.DeserializeAsync(ListWithUpgrades("quirks_of_character"));

        Assert.True(result.Success);
        Assert.Equal(["First", "Second"],
            result.List!.Units[0].Loadout.SelectedFactionUpgrades["quirks_of_character"].Select(p => p.Name));
        Assert.Empty(result.Warnings);
    }

    // ─── Cumulative runes: n copies saved as the name n times ───────

    private const string AnyRunes = "A Thane may take Magic Items and/or Runic Items up to a total of 50 points";

    /// <summary>A Thane offering runic_items through the book line <paramref name="raw"/>.</summary>
    private static Unit ThaneOffering(string raw) => TestHelpers.MakeUnit(name: "Thane", troopType: "Infantry (Character, Dwarf)",
        points: 60, unitSize: "1",
        options: [new UnitOption { Type = "faction_upgrade", FactionUpgrade = "runic_items", Raw = raw }]);

    private static readonly Unit Thane = ThaneOffering(AnyRunes);

    private static ArmyListSerializer RuneSerializer(string raw = AnyRunes) => new(new StubRepo(ThaneOffering(raw))
    {
        Extras = new FactionExtrasData
        {
            FactionUpgrades = new Dictionary<string, List<UpgradeEntry>>
            {
                ["runic_items"] =
                [
                    new UpgradeEntry { Name = "RUNE OF FURY", Points = "15/25/50" },
                    new UpgradeEntry { Name = "MASTER RUNE OF SMITING", Points = "35" },
                ],
            },
        },
    }, WapV2System());

    private static string ThaneWithRunes(params string[] names)
    {
        var saved = string.Join(", ", names.Select(n => $"\"{n}\""));
        return $$"""
            {
              "schema": "wap-army-list/v1",
              "faction": "dwarfs",
              "pointsTarget": 2000,
              "name": "Runes",
              "units": [
                {
                  "unitName": "Thane",
                  "modelCount": 1,
                  "selectedFactionUpgrades": { "runic_items": [{{saved}}] }
                }
              ]
            }
            """;
    }

    [Fact]
    public async Task CumulativeRune_RoundTrips_AsItsNameOncePerCopy()
    {
        var config = new UnitConfiguration(Thane);
        config.SetFactionUpgradeCopies("runic_items", "RUNE OF FURY", 3, "15/25/50");
        var list = new ArmyList { Faction = FactionKey.Dwarfs, PointsTarget = 2000, Units = { config } };
        var serializer = RuneSerializer();

        var json = serializer.Serialize(list);
        var result = await serializer.DeserializeAsync(json);

        Assert.Equal(3, json.Split("\"RUNE OF FURY\"").Length - 1);
        Assert.True(result.Success);
        Assert.Empty(result.Warnings);
        var unit = result.List!.Units[0];
        var pick = Assert.Single(unit.Loadout.SelectedFactionUpgrades["runic_items"]);
        Assert.Equal(3, pick.Copies);
        Assert.Equal(90, pick.PointsCost);
        Assert.Equal(90, unit.FactionUpgradeCost);
    }

    [Fact]
    public async Task CumulativeRune_SavedOnce_ImportsAsOneCopy()
    {
        var result = await RuneSerializer().DeserializeAsync(ThaneWithRunes("RUNE OF FURY", "MASTER RUNE OF SMITING"));

        Assert.True(result.Success);
        var picks = result.List!.Units[0].Loadout.SelectedFactionUpgrades["runic_items"];
        Assert.Equal([("RUNE OF FURY", 1, 15d), ("MASTER RUNE OF SMITING", 1, 35d)],
            picks.Select(p => (p.Name, p.Copies, p.PointsCost)));
    }

    [Fact]
    public async Task CumulativeRune_RepeatedNames_GroupCaseInsensitively_InFirstSeenOrder()
    {
        var result = await RuneSerializer().DeserializeAsync(
            ThaneWithRunes("MASTER RUNE OF SMITING", "Rune Of Fury", "RUNE OF FURY"));

        Assert.True(result.Success);
        Assert.Empty(result.Warnings);
        var picks = result.List!.Units[0].Loadout.SelectedFactionUpgrades["runic_items"];
        Assert.Equal([("MASTER RUNE OF SMITING", 1, 35d), ("RUNE OF FURY", 2, 40d)],
            picks.Select(p => (p.Name, p.Copies, p.PointsCost)));
    }

    [Fact]
    public async Task CumulativeRune_MoreCopiesThanFigures_ClampsToTheMost_AndWarns()
    {
        var result = await RuneSerializer().DeserializeAsync(
            ThaneWithRunes("RUNE OF FURY", "RUNE OF FURY", "RUNE OF FURY", "RUNE OF FURY"));

        Assert.True(result.Success);
        var pick = Assert.Single(result.List!.Units[0].Loadout.SelectedFactionUpgrades["runic_items"]);
        Assert.Equal(3, pick.Copies);
        Assert.Equal(90, pick.PointsCost);
        var warning = Assert.Single(result.Warnings);
        Assert.Contains("Thane", warning);
        Assert.Contains("'RUNE OF FURY'", warning);
        Assert.Contains("3", warning);
    }

    [Fact]
    public async Task CumulativeRune_Repeated_InAOnePickCategory_IsOnePick_WithoutWarning()
    {
        var result = await RuneSerializer("May take a Runic Item").DeserializeAsync(
            ThaneWithRunes("RUNE OF FURY", "RUNE OF FURY"));

        Assert.True(result.Success);
        var pick = Assert.Single(result.List!.Units[0].Loadout.SelectedFactionUpgrades["runic_items"]);
        Assert.Equal(("RUNE OF FURY", 2, 40d), (pick.Name, pick.Copies, pick.PointsCost));
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public async Task OnePickCategory_ASecondRune_IsDropped_KeepingTheFirstRunesCopies()
    {
        var result = await RuneSerializer("May take a Runic Item").DeserializeAsync(
            ThaneWithRunes("RUNE OF FURY", "RUNE OF FURY", "MASTER RUNE OF SMITING"));

        Assert.True(result.Success);
        var pick = Assert.Single(result.List!.Units[0].Loadout.SelectedFactionUpgrades["runic_items"]);
        Assert.Equal(("RUNE OF FURY", 2), (pick.Name, pick.Copies));
        var warning = Assert.Single(result.Warnings);
        Assert.Contains("kept 'RUNE OF FURY', dropped 'MASTER RUNE OF SMITING'", warning);
    }

    [Fact]
    public async Task NonCumulativeName_Repeated_InAMultiPickCategory_KeepsEachPick()
    {
        var result = await RuneSerializer().DeserializeAsync(
            ThaneWithRunes("MASTER RUNE OF SMITING", "MASTER RUNE OF SMITING"));

        Assert.True(result.Success);
        var picks = result.List!.Units[0].Loadout.SelectedFactionUpgrades["runic_items"];
        Assert.Equal([("MASTER RUNE OF SMITING", 1, 35d), ("MASTER RUNE OF SMITING", 1, 35d)],
            picks.Select(p => (p.Name, p.Copies, p.PointsCost)));
    }

    [Fact]
    public async Task DeserializeAsync_ThreeSpawningsOnACoreUnit_KeepsTheFirstTwo_AndWarns()
    {
        var serializer = SerializerForUpgradeLine("blessed_spawnings", "May take a Blessed Spawning +1 point/model");

        var result = await serializer.DeserializeAsync(ListWithUpgrades("blessed_spawnings", "First", "Second", "Third"));

        Assert.True(result.Success);
        Assert.Equal(["First", "Second"],
            result.List!.Units[0].Loadout.SelectedFactionUpgrades["blessed_spawnings"].Select(p => p.Name));
        var warning = Assert.Single(result.Warnings);
        Assert.Contains("may take only 2 blessed spawnings", warning);
        Assert.Contains("dropped 'Third'", warning);
    }

    [Fact]
    public async Task DeserializeAsync_TwoSpawningsOnACoreUnit_KeepsBoth_WithoutWarning()
    {
        var serializer = SerializerForUpgradeLine("blessed_spawnings", "May take a Blessed Spawning +1 point/model");

        var result = await serializer.DeserializeAsync(ListWithUpgrades("blessed_spawnings", "First", "Second"));

        Assert.True(result.Success);
        Assert.Equal(["First", "Second"],
            result.List!.Units[0].Loadout.SelectedFactionUpgrades["blessed_spawnings"].Select(p => p.Name));
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Serialize_FactionUpgrades_WritesNamesOnly()
    {
        var unit = TestHelpers.MakeUnit(name: "Warriors", points: 8);
        var config = new UnitConfiguration(unit) { ModelCount = 10 };
        config.Loadout.SelectedFactionUpgrades["blessed_spawnings"] =
        [
            new SelectedFactionUpgrade("Blessed Spawning Of Chotec", 10),
        ];
        var list = new ArmyList
        {
            Faction = FactionKey.Dwarfs,
            PointsTarget = 2000,
            Units = { config },
        };

        var json = new ArmyListSerializer(new StubRepo(unit), WapV2System()).Serialize(list);

        Assert.Contains("\"Blessed Spawning Of Chotec\"", json);
        Assert.DoesNotContain("pointsCost", json);
    }

    [Fact]
    public async Task DeserializeAsync_RoundTripsCustomName()
    {
        var unit = TestHelpers.MakeUnit(name: "Empire Captain", points: 65);
        var config = new UnitConfiguration(unit)
        {
            ModelCount = 1,
            Loadout = { CustomName = "Aldric the Bold" },
        };
        var list = new ArmyList
        {
            Faction = FactionKey.Dwarfs,
            PointsTarget = 2000,
            Units = { config },
        };

        var serializer = new ArmyListSerializer(new StubRepo(unit), WapV2System());
        var json = serializer.Serialize(list);
        Assert.Contains("Aldric the Bold", json);

        var result = await serializer.DeserializeAsync(json);
        Assert.True(result.Success);
        Assert.Equal("Aldric the Bold", result.List!.Units[0].Loadout.CustomName);
    }

    [Fact]
    public void Serialize_OmitsCustomNameWhenNullOrBlank()
    {
        var unit = TestHelpers.MakeUnit(name: "Empire Captain", points: 65);
        var list = new ArmyList
        {
            Faction = FactionKey.Dwarfs,
            PointsTarget = 2000,
            Units = { new UnitConfiguration(unit) { Loadout = { CustomName = "   " } } },
        };

        var serializer = new ArmyListSerializer(new StubRepo(unit), WapV2System());
        var json = serializer.Serialize(list);

        Assert.DoesNotContain("customName", json);
    }

    [Fact]
    public void Serialize_IncludesBannerWhenPresent()
    {
        var warriors = TestHelpers.MakeUnit(name: "Warriors", points: 8);
        var config = new UnitConfiguration(warriors)
        {
            ModelCount = 20,
            Loadout =
            {
                SelectedBanner = new SelectedMagicItem
                {
                    Name = "Razor Standard",
                    Category = "magic_standard",
                    PointsCost = 45,
                },
            },
        };
        var list = new ArmyList
        {
            Faction = FactionKey.Dwarfs,
            PointsTarget = 2000,
            Units = { config },
        };

        var serializer = new ArmyListSerializer(new StubRepo(warriors), WapV2System());
        var json = serializer.Serialize(list);

        Assert.Contains("Razor Standard", json);
        Assert.Contains("magic_standard", json);
    }

    // ─── Names saved in another spelling take the data's ───────────

    [Fact]
    public async Task DeserializeAsync_FactionUpgradesSavedInCapitals_TakeTheDataSpelling()
    {
        var serializer = new ArmyListSerializer(new StubRepo(Thane)
        {
            Extras = new FactionExtrasData
            {
                FactionUpgrades = new Dictionary<string, List<UpgradeEntry>>
                {
                    ["runic_items"] =
                    [
                        new UpgradeEntry { Name = "Rune of Fury", Points = "15/25/50" },
                        new UpgradeEntry { Name = "Master Rune of Smiting", Points = "35" },
                    ],
                },
            },
        }, WapV2System());

        var result = await serializer.DeserializeAsync(
            ThaneWithRunes("RUNE OF FURY", "MASTER RUNE OF SMITING", "RUNE OF FURY"));

        Assert.True(result.Success);
        Assert.Empty(result.Warnings);
        var unit = result.List!.Units[0];
        Assert.Equal([("Rune of Fury", 2, 40d), ("Master Rune of Smiting", 1, 35d)],
            unit.Loadout.SelectedFactionUpgrades["runic_items"].Select(p => (p.Name, p.Copies, p.PointsCost)));
        Assert.Equal(75, unit.FactionUpgradeCost);
    }

    [Fact]
    public async Task DeserializeAsync_FactionUpgradeSavedUnderAnExactName_KeepsIt_ElseTakesTheFirstMatchInDataOrder()
    {
        var serializer = new ArmyListSerializer(new StubRepo(Thane)
        {
            Extras = new FactionExtrasData
            {
                FactionUpgrades = new Dictionary<string, List<UpgradeEntry>>
                {
                    ["runic_items"] =
                    [
                        new UpgradeEntry { Name = "Rune of Fury", Points = "10" },
                        new UpgradeEntry { Name = "Rune Of Fury", Points = "20" },
                    ],
                },
            },
        }, WapV2System());

        var result = await serializer.DeserializeAsync(ThaneWithRunes("Rune Of Fury", "RUNE OF FURY", "Rune of Fury"));

        Assert.True(result.Success);
        Assert.Empty(result.Warnings);
        Assert.Equal([("Rune Of Fury", 20d), ("Rune of Fury", 10d), ("Rune of Fury", 10d)],
            result.List!.Units[0].Loadout.SelectedFactionUpgrades["runic_items"].Select(p => (p.Name, p.PointsCost)));
    }

    private static readonly Unit ItemBearer = TestHelpers.MakeUnit(name: "Warriors", points: 8);

    private static MagicItemEntry Item(string name, string category, string points) =>
        new() { Name = name, Category = category, Points = points };

    /// <summary>A serializer whose faction offers <paramref name="faction"/> and whose system offers <paramref name="common"/>.</summary>
    private static ArmyListSerializer ItemSerializer(MagicItemEntry[] faction, MagicItemEntry[]? common = null) =>
        new(new StubRepo(ItemBearer)
        {
            Extras = new FactionExtrasData { MagicItems = [.. faction] },
            CommonItems = common ?? [],
        }, WapV2System());

    /// <summary>A list saving <paramref name="items"/> and <paramref name="banner"/> on the stub unit, exported as the Builder does.</summary>
    private static string ListWithItems(SelectedMagicItem[] items, SelectedMagicItem? banner = null)
    {
        var config = new UnitConfiguration(ItemBearer) { Loadout = { SelectedBanner = banner } };
        config.SelectedMagicItems.AddRange(items);
        var list = new ArmyList { Faction = FactionKey.Dwarfs, PointsTarget = 2000, Units = { config } };
        return new ArmyListSerializer(new StubRepo(ItemBearer), WapV2System()).Serialize(list);
    }

    [Fact]
    public async Task DeserializeAsync_ItemAndBannerSavedInCapitals_TakeTheFactionSpelling_KeepingTheRestAsSaved()
    {
        var modifier = new UnitModifier { Label = "SWORD OF MIGHT", Source = "Magic Item", StrengthBonus = 1 };
        var json = ListWithItems(
            [new SelectedMagicItem { Name = "SWORD OF MIGHT", Category = MagicItemCategories.MagicWeapon, PointsCost = 40, Modifier = modifier }],
            new SelectedMagicItem { Name = "RAZOR STANDARD", Category = MagicItemCategories.MagicStandard, PointsCost = 45 });
        var serializer = ItemSerializer(
        [
            Item("Sword of Might", MagicItemCategories.MagicWeapon, "45"),
            Item("Razor Standard", MagicItemCategories.MagicStandard, "50"),
        ]);

        var result = await serializer.DeserializeAsync(json);

        Assert.True(result.Success);
        var unit = result.List!.Units[0];
        var item = Assert.Single(unit.SelectedMagicItems);
        Assert.Equal(("Sword of Might", MagicItemCategories.MagicWeapon, 40d), (item.Name, item.Category, item.PointsCost));
        Assert.Equal(modifier, item.Modifier);
        var banner = unit.Loadout.SelectedBanner!;
        Assert.Equal(("Razor Standard", MagicItemCategories.MagicStandard, 45d), (banner.Name, banner.Category, banner.PointsCost));
    }

    [Fact]
    public async Task DeserializeAsync_ItemSavedUnderAnExactName_KeepsIt_ElseTakesTheCommonSpellingBeforeTheFactions()
    {
        var json = ListWithItems(
        [
            new SelectedMagicItem { Name = "GIANT BLADE", Category = MagicItemCategories.MagicWeapon, PointsCost = 60 },
            new SelectedMagicItem { Name = "SWORD OF MIGHT", Category = MagicItemCategories.MagicWeapon, PointsCost = 40 },
            new SelectedMagicItem { Name = "Sword Of Might", Category = MagicItemCategories.MagicWeapon, PointsCost = 40 },
            new SelectedMagicItem { Name = "Sword of Might", Category = MagicItemCategories.MagicWeapon, PointsCost = 40 },
        ]);
        var serializer = ItemSerializer(
            [Item("Sword Of Might", MagicItemCategories.MagicWeapon, "40")],
            [Item("Giant Blade", MagicItemCategories.MagicWeapon, "60"), Item("Sword of Might", MagicItemCategories.MagicWeapon, "40")]);

        var result = await serializer.DeserializeAsync(json);

        Assert.True(result.Success);
        Assert.Equal(["Giant Blade", "Sword of Might", "Sword Of Might", "Sword of Might"],
            result.List!.Units[0].SelectedMagicItems.Select(i => i.Name));
    }

    [Fact]
    public async Task DeserializeAsync_ItemMatchingNoData_KeepsItsSavedName()
    {
        var json = ListWithItems(
            [new SelectedMagicItem { Name = "RETIRED BLADE", Category = MagicItemCategories.MagicWeapon, PointsCost = 20 }]);
        var serializer = ItemSerializer(
            [Item("Sword of Might", MagicItemCategories.MagicWeapon, "40")],
            [Item("Giant Blade", MagicItemCategories.MagicWeapon, "60")]);

        var result = await serializer.DeserializeAsync(json);

        Assert.True(result.Success);
        Assert.Equal("RETIRED BLADE", Assert.Single(result.List!.Units[0].SelectedMagicItems).Name);
    }

    // ─── Null names in saved faction upgrades are skipped ───────────

    /// <summary>The list the serializer saves for a Thane with one Rune of Fury, its unit then edited as no export would.</summary>
    private static string ThaneListEdited(Action<JsonObject> editUnit)
    {
        var config = new UnitConfiguration(Thane);
        config.SetFactionUpgradeCopies("runic_items", "RUNE OF FURY", 1, "15/25/50");
        var list = new ArmyList { Faction = FactionKey.Dwarfs, PointsTarget = 2000, Units = { config } };
        var root = JsonNode.Parse(RuneSerializer().Serialize(list))!;
        editUnit(root["units"]![0]!.AsObject());
        return root.ToJsonString();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task DeserializeAsync_FactionUpgradePickWithNoName_IsSkipped_WithAWarning(string? blank)
    {
        var json = ThaneListEdited(unit =>
            unit["selectedFactionUpgrades"]!["runic_items"] = new JsonArray(JsonValue.Create(blank), "RUNE OF FURY"));

        var result = await RuneSerializer().DeserializeAsync(json);

        Assert.True(result.Success);
        var pick = Assert.Single(result.List!.Units[0].Loadout.SelectedFactionUpgrades["runic_items"]);
        Assert.Equal(("RUNE OF FURY", 1, 15d), (pick.Name, pick.Copies, pick.PointsCost));
        var warning = Assert.Single(result.Warnings);
        Assert.Contains("'Thane'", warning);
        Assert.Contains("runic items", warning);
    }

    [Fact]
    public async Task DeserializeAsync_FactionUpgradeListNull_ImportsNoPicksForIt_WithAWarning()
    {
        var json = ThaneListEdited(unit => unit["selectedFactionUpgrades"]!["runic_items"] = null);

        var result = await RuneSerializer().DeserializeAsync(json);

        Assert.True(result.Success);
        Assert.Empty(result.List!.Units[0].Loadout.SelectedFactionUpgrades);
        var warning = Assert.Single(result.Warnings);
        Assert.Contains("'Thane'", warning);
        Assert.Contains("runic items", warning);
    }

    [Fact]
    public async Task DeserializeAsync_SelectedFactionUpgradesNull_ImportsTheUnitWithoutPicks()
    {
        var json = ThaneListEdited(unit => unit["selectedFactionUpgrades"] = null);

        var result = await RuneSerializer().DeserializeAsync(json);

        Assert.True(result.Success);
        Assert.Empty(Assert.Single(result.List!.Units).Loadout.SelectedFactionUpgrades);
        Assert.Empty(result.Warnings);
    }

    // ─── Duplicate unit names ───────────────────────────────────────

    [Fact]
    public async Task DeserializeAsync_DuplicateUnitNames_PrefersTheNonMountEntry()
    {
        // High Elves list a Great Eagle both as a character mount and as a Rare unit.
        var mount = TestHelpers.MakeUnit(name: "Great Eagle", points: null) with { Category = UnitCategory.CharacterMounts };
        var rare = TestHelpers.MakeUnit(name: "Great Eagle", points: 50) with { Category = UnitCategory.Rare };
        var list = new ArmyList
        {
            Faction = FactionKey.HighElves,
            PointsTarget = 2000,
            Units = { new UnitConfiguration(rare) { ModelCount = 1 } },
        };

        var serializer = new ArmyListSerializer(new StubRepo(mount, rare), WapV2System());
        var result = await serializer.DeserializeAsync(serializer.Serialize(list));

        Assert.True(result.Success);
        var imported = Assert.Single(result.List!.Units);
        Assert.Equal(UnitCategory.Rare, imported.ResolvedUnit.Category);
    }

    /// <summary>
    /// Every unit a list can hold must survive export and import against the shipped data, so a
    /// faction whose roster repeats a name cannot fault the Builder's autosave restore.
    /// </summary>
    [Theory]
    [InlineData(GameSystems.WapV2)]
    [InlineData(GameSystems.WapV3)]
    [InlineData(GameSystems.War)]
    public async Task DeserializeAsync_EveryFactionInEverySystem_ImportsEveryUnit(string system)
    {
        var repo = TestHelpers.RepoFor(system);
        var systemService = new GameSystemService();
        systemService.Initialize(system);
        var serializer = new ArmyListSerializer(repo, systemService);
        var failures = new List<string>();

        foreach (var faction in repo.AllFactions)
        {
            var units = await repo.GetUnitsAsync(faction);
            var list = new ArmyList { Faction = faction, PointsTarget = 2000, Name = "Every unit" };
            foreach (var unit in units.Where(u => u.Category != UnitCategory.CharacterMounts))
                list.Units.Add(new UnitConfiguration(unit));

            ImportResult result;
            try
            {
                result = await serializer.DeserializeAsync(serializer.Serialize(list));
            }
            catch (Exception ex)
            {
                failures.Add($"{faction}: {ex.GetType().Name}: {ex.Message}");
                continue;
            }

            if (!result.Success)
                failures.Add($"{faction}: import failed: {string.Join("; ", result.Errors)}");
            else if (result.List!.Units.Count != list.Units.Count)
                failures.Add($"{faction}: imported {result.List.Units.Count} of {list.Units.Count} units");
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }
}
