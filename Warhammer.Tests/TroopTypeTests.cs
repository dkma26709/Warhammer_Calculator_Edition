using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;

namespace Warhammer.Tests;

/// <summary>
/// Troop types as WAR's core-rules.json states them: the figures, the rules each grants every
/// model, and Unit Strength. Every figure below is read off the file's <c>troop-types</c>.
/// </summary>
public class TroopTypeTests
{
    private static TroopTypeInfo War(string? troopType) =>
        TroopTypeInfo.Parse(troopType, TestHelpers.TroopTypeRulesFor(GameSystems.War));

    [Fact]
    public void Parse_Infantry_ReturnsCorrectProperties()
    {
        var info = War("Infantry");
        Assert.Equal(BaseTroopType.Infantry, info.BaseType);
        Assert.Equal(new UnitStrengthRule(UnitStrengthKind.Value, 1), info.UnitStrength);
        Assert.True(info.FormsRanks);
        Assert.Equal(5, info.MinRankWidth);
        Assert.Equal(1, info.MaxSupportingAttacks);
        Assert.Equal(SplitProfileKind.No, info.SplitProfile);
        Assert.False(info.IsCharacter);
    }

    /// <summary>Not a WAR troop type: one entry still names it, and it falls to Infantry.</summary>
    [Fact]
    public void Parse_LargeInfantry_FallsBackToInfantry()
    {
        Assert.Equal(BaseTroopType.Infantry, War("Large Infantry").BaseType);
    }

    [Fact]
    public void Parse_MonstrousInfantry_ReturnsCorrectProperties()
    {
        var info = War("Monstrous Infantry");
        Assert.Equal(BaseTroopType.MonstrousInfantry, info.BaseType);
        Assert.Equal(new UnitStrengthRule(UnitStrengthKind.Value, 2), info.UnitStrength);
        Assert.Equal(3, info.MinRankWidth);
        Assert.Equal(3, info.MaxSupportingAttacks);
        Assert.Equal(SplitProfileKind.No, info.SplitProfile);
    }

    [Fact]
    public void Parse_Cavalry_ReturnsSplitProfile()
    {
        var info = War("Cavalry");
        Assert.Equal(BaseTroopType.Cavalry, info.BaseType);
        Assert.Equal(new UnitStrengthRule(UnitStrengthKind.Value, 2), info.UnitStrength);
        Assert.Equal(5, info.MinRankWidth);
        Assert.Equal(SplitProfileKind.Yes, info.SplitProfile);
    }

    [Fact]
    public void Parse_MonstrousCavalry_ReturnsSplitProfile()
    {
        var info = War("Monstrous Cavalry");
        Assert.Equal(BaseTroopType.MonstrousCavalry, info.BaseType);
        Assert.Equal(new UnitStrengthRule(UnitStrengthKind.Value, 3), info.UnitStrength);
        Assert.Equal(3, info.MinRankWidth);
        // "one supporting attack from the rider. Mounts are not allowed to make supporting
        // attacks", and three without a split profile.
        Assert.Equal(1, info.MaxSupportingAttacks);
        Assert.Equal(0, info.MountSupportingAttacks);
        Assert.Equal(3, info.NonSplitSupportingAttacks);
        Assert.Equal(SplitProfileKind.Yes, info.SplitProfile);
    }

    [Fact]
    public void Parse_WarBeasts_ReturnsCorrectProperties()
    {
        var info = War("War Beasts");
        Assert.Equal(BaseTroopType.WarBeasts, info.BaseType);
        Assert.Equal(new UnitStrengthRule(UnitStrengthKind.Value, 1), info.UnitStrength);
        Assert.Equal(5, info.MinRankWidth);
    }

    [Fact]
    public void Parse_MonstrousBeast_ReturnsCorrectProperties()
    {
        var info = War("Monstrous Beast");
        Assert.Equal(BaseTroopType.MonstrousBeasts, info.BaseType);
        Assert.Equal(new UnitStrengthRule(UnitStrengthKind.Value, 2), info.UnitStrength);
        Assert.Equal(3, info.MinRankWidth);
    }

    [Fact]
    public void Parse_Swarms_ReturnsCorrectProperties()
    {
        var info = War("Swarms");
        Assert.Equal(BaseTroopType.Swarms, info.BaseType);
        Assert.Equal(new UnitStrengthRule(UnitStrengthKind.Value, 3), info.UnitStrength);
        Assert.Equal(3, info.MinRankWidth);
        Assert.Equal(5, info.MaxSupportingAttacks);
    }

    [Fact]
    public void Parse_Monster_ReturnsCorrectProperties()
    {
        var info = War("Monster");
        Assert.Equal(BaseTroopType.Monster, info.BaseType);
        Assert.Equal(new UnitStrengthRule(UnitStrengthKind.PerWound, 2, PlusRiders: true), info.UnitStrength);
        Assert.False(info.FormsRanks);
        Assert.Equal(1, info.MinRankWidth);
        Assert.Equal(0, info.MaxSupportingAttacks);
        Assert.Equal(SplitProfileKind.Ridden, info.SplitProfile);
    }

    [Theory]
    [InlineData("Monstrous Creature (Chimeric)")]
    [InlineData("Monstrous Creature (Character, Daemon)")]
    [InlineData("Monstrous Creatures")]
    public void Parse_MonstrousCreature_IsItsOwnType(string raw)
    {
        var info = War(raw);
        Assert.Equal(BaseTroopType.MonstrousCreature, info.BaseType);
        Assert.Equal(new UnitStrengthRule(UnitStrengthKind.Value, 4, PlusRiders: true), info.UnitStrength);
        Assert.False(info.FormsRanks);
    }

    [Fact]
    public void Parse_Chariot_ReturnsCorrectProperties()
    {
        var info = War("Chariot");
        Assert.Equal(BaseTroopType.Chariot, info.BaseType);
        Assert.Equal(new UnitStrengthRule(UnitStrengthKind.PerWound, 1, PlusCrew: true), info.UnitStrength);
        Assert.Equal(3, info.MinRankWidth);
        Assert.Equal(0, info.MaxSupportingAttacks);
    }

    [Fact]
    public void Parse_Shrine_ReturnsCorrectProperties()
    {
        var info = War("Shrine");
        Assert.Equal(BaseTroopType.Shrine, info.BaseType);
        Assert.Equal(new UnitStrengthRule(UnitStrengthKind.PerWound, 1), info.UnitStrength);
        Assert.False(info.FormsRanks);
    }

    [Fact]
    public void Parse_Typo_MosntrousBeast_IsCorrected()
    {
        var info = War("Mosntrous Beast");
        Assert.Equal(BaseTroopType.MonstrousBeasts, info.BaseType);
    }

    [Fact]
    public void Parse_CharacterFlag_SetsIsCharacter()
    {
        var info = War("Infantry (Character, Human)");
        Assert.Equal(BaseTroopType.Infantry, info.BaseType);
        Assert.True(info.IsCharacter);
    }

    [Fact]
    public void Parse_ArmourSaveFlag_SetsIntrinsicArmour()
    {
        var info = War("Chariot (Armour Save 4+)");
        Assert.Equal(BaseTroopType.Chariot, info.BaseType);
        Assert.Equal(4, info.IntrinsicArmourSave);
    }

    [Fact]
    public void Parse_NullOrEmpty_ReturnsDefaultInfantry()
    {
        var info1 = War(null);
        Assert.Equal(BaseTroopType.Infantry, info1.BaseType);

        var info2 = War("");
        Assert.Equal(BaseTroopType.Infantry, info2.BaseType);

        var info3 = War("  ");
        Assert.Equal(BaseTroopType.Infantry, info3.BaseType);
    }

    [Fact]
    public void Parse_WarMachine_ReturnsCorrectProperties()
    {
        var info = War("War Machine");
        Assert.Equal(BaseTroopType.WarMachine, info.BaseType);
        Assert.Equal(new UnitStrengthRule(UnitStrengthKind.PerCrew, 1), info.UnitStrength);
        Assert.False(info.FormsRanks);
        Assert.Equal(1, info.MinRankWidth);
    }

    [Theory]
    [InlineData("Monster (Hydra) \nHANDLERS: 2 Beastmaster Apprentices (Dark Elf)", BaseTroopType.Monster)]
    [InlineData("Monstrous Infantry (Skaven, Clan Moulder) \nHANDLERS: 1 Packmaster (Skaven)",
        BaseTroopType.MonstrousInfantry)]
    [InlineData("Monster (Daemon) \nHANDLER: 3 (Chaos Dwarf)", BaseTroopType.Monster)]
    [InlineData("War Beast (Saurian) \nHANDLER: 3 Skinks (Lizardman, Skink)", BaseTroopType.WarBeasts)]
    public void Parse_HandlerLineAfterANewline_ReadsTheFirstLineOnly(string raw, BaseTroopType expected)
    {
        // The pattern cannot cross a newline, so the whole match used to fail and these fell back
        // to Infantry with unit strength 1 — a War Hydra fighting as a footsoldier.
        var info = War(raw);

        Assert.Equal(expected, info.BaseType);
    }

    /// <summary>
    /// The shipped data rather than a hand-typed string: every unit must resolve
    /// to the base type its own first line names. This is the guard that would have caught the
    /// newline, which no unit test written against a tidy string could.
    /// </summary>
    [Theory]
    [MemberData(nameof(FactionDeserializationTests.SystemFactions), MemberType = typeof(FactionDeserializationTests))]
    public async Task EveryShippedTroopType_ResolvesToItsOwnFirstLine(string systemKey, string faction)
    {
        Assert.True(FactionKeyExtensions.TryFromJsonKey(faction, out var factionKey), faction);

        var repo = TestHelpers.RepoFor(systemKey);
        var units = await repo.GetUnitsAsync(factionKey);

        var wrong = new List<string>();
        foreach (var unit in units)
        {
            var raw = unit.RawEntry.TroopType;
            if (string.IsNullOrWhiteSpace(raw) || !raw.Contains('\n')) continue;

            var expected = TroopTypeInfo.Parse(
                raw.Split('\n')[0], TestHelpers.TroopTypeRulesFor(systemKey)).BaseType;

            if (unit.BaseModel.TroopType.BaseType != expected)
                wrong.Add($"{unit.Name}: expected {expected}, got {unit.BaseModel.TroopType.BaseType}");
        }

        Assert.Empty(wrong);
    }

    // ─── Every type, and a gap is loud ─────────────────────────────

    [Fact]
    public void EveryBaseTroopType_HasItsFigures()
    {
        var rules = TestHelpers.TroopTypeRulesFor(GameSystems.War);
        foreach (var type in Enum.GetValues<BaseTroopType>())
            Assert.NotNull(rules(type));
    }

    [Fact]
    public async Task ATroopTypeTheEngineDoesNotKnow_FailsOnLoad()
    {
        var repo = CoreRulesEdits.Repository(root =>
            TypeNamed(root, "SHRINES")["name"] = "TEMPLES");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(repo.EnsureLoadedAsync);

        Assert.Contains("core-rules.json", error.Message);
        Assert.Contains(GameSystems.War, error.Message);
        Assert.Contains("TEMPLES", error.Message);
    }

    [Fact]
    public async Task ATroopTypeTheFileLacks_FailsOnLoad()
    {
        var repo = CoreRulesEdits.Repository(root =>
            root["troop-types"]!["types"]!.AsArray().Remove(TypeNamed(root, "MONSTROUS CREATURES")));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(repo.EnsureLoadedAsync);

        Assert.Contains("core-rules.json", error.Message);
        Assert.Contains(GameSystems.War, error.Message);
        Assert.Contains("MONSTROUS CREATURES", error.Message);
    }

    private static System.Text.Json.Nodes.JsonNode TypeNamed(System.Text.Json.Nodes.JsonNode root, string name) =>
        root["troop-types"]!["types"]!.AsArray().Single(t => (string?)t!["name"] == name)!;

    // ─── Rules the type grants every model ─────────────────────────

    private static ParsedSpecialRules EffectiveRules(string troopType, string? specialRules = null) =>
        new UnitConfiguration(TestHelpers.MakeUnit(troopType: troopType, specialRules: specialRules))
            .EffectiveSpecialRules;

    [Fact]
    public void AChariot_HasImpactHitsD6()
    {
        Assert.Equal("D6", EffectiveRules("Chariot (Armour Save 5+)").ImpactHitsRoll);
    }

    [Fact]
    public void AMonster_HasTerrorAndStompD6()
    {
        var rules = EffectiveRules("Monster");
        Assert.True(rules.Terror);
        Assert.Equal("D6", rules.StompRoll);
    }

    [Fact]
    public void AMonstrousCreature_HasTerrorAndStompD3()
    {
        var rules = EffectiveRules("Monstrous Creature (Chimeric)");
        Assert.True(rules.Terror);
        Assert.Equal("D3", rules.StompRoll);
    }

    [Fact]
    public void MonstrousInfantry_CauseFear()
    {
        Assert.True(EffectiveRules("Monstrous Infantry").Fear);
        Assert.False(EffectiveRules("Infantry").Fear);
    }

    [Fact]
    public void GrantedRules_AddToTheUnitsOwn()
    {
        var rules = EffectiveRules("Monstrous Infantry", "Hatred");
        Assert.True(rules.Fear);
        Assert.True(rules.Hatred);
    }

    [Fact]
    public void GrantedRules_AreNotTheUnitsOwnRules()
    {
        // The unit's own list stays as its entry has it; UnitRules, which the roster prints, adds the type's.
        var config = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Monster"));
        Assert.False(config.SpecialRules.Terror);
        Assert.True(config.EffectiveSpecialRules.Terror);
    }

    /// <summary>A rule both the entry and its troop type give is listed once, where it is shown.</summary>
    [Theory]
    [InlineData("Be'lakor", "Terror")]       // MONSTROUS CREATURES: Independent, Stomp (D3), Terror
    [InlineData("Karanak", "Independent")]   // WAR BEASTS: Expendable, Independent, Vanguard
    public async Task ARuleTheEntryAndItsTypeBothGive_IsListedOnce(string name, string rule)
    {
        var unit = (await TestHelpers.RepoFor(GameSystems.War).GetUnitsAsync(FactionKey.DaemonsOfChaos))
            .Single(u => u.Name == name);

        Assert.Contains(rule, unit.BaseModel.SpecialRules.AllRuleNames);
        Assert.Contains(rule, unit.BaseModel.TroopType.GrantedRules.AllRuleNames);
        Assert.Single(new UnitConfiguration(unit).EffectiveSpecialRules.AllRuleNames, n => n == rule);
    }

    /// <summary>
    /// A rule the entry states with its own value replaces the one its type grants, name and all:
    /// the Rhinox Chariot's Impact Hits (D3), not the CHARIOTS type's Impact Hits (D6) beside it.
    /// </summary>
    [Fact]
    public async Task ARuleTheEntryStatesWithItsOwnValue_ReplacesItsTypesInTheList()
    {
        var unit = (await TestHelpers.RepoFor(GameSystems.War).GetUnitsAsync(FactionKey.OgreKingdoms))
            .Single(u => u.Name == "Rhinox Chariot");

        Assert.Contains("Impact Hits (D6)", unit.BaseModel.TroopType.GrantedRules.AllRuleNames);
        var impactHits = Assert.Single(new UnitConfiguration(unit).EffectiveSpecialRules.AllRuleNames,
            n => n.StartsWith("Impact Hits", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Impact Hits (D3)", impactHits);
    }

    [Fact]
    public void ARuleTheBookScopesToOneModel_DoesNotReplaceTheOneItsTypeGrantsEveryModel()
    {
        var rules = EffectiveRules("Monster", "Terror (Rider only)");
        Assert.Contains("Terror", rules.AllRuleNames);
        Assert.Contains("Terror (Rider only)", rules.AllRuleNames);
    }

    // ─── Line of Sight ─────────────────────────────────────────────

    [Theory]
    [InlineData("Infantry", 1, 1)]
    [InlineData("Swarms", 0, 0)]
    [InlineData("Monstrous Infantry", 2, 2)]
    [InlineData("Monstrous Creature", 3, 4)]   // {value: 3, ridden: 4}
    [InlineData("Monster", 5, 5)]
    public void LineOfSight_IsTheTypes_AndRiddenFallsBackToIt(string troopType, int value, int ridden)
    {
        var info = War(troopType);
        Assert.Equal(value, info.LineOfSight);
        Assert.Equal(ridden, info.RiddenLineOfSight);
    }

    // ─── Unit Strength and ranks ───────────────────────────────────

    [Fact]
    public void AMonster_HasTwiceItsWoundsInUnitStrength()
    {
        // MONSTERS: per-wound 2, plus riders.
        var monster = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Monster", w: 6, unitSize: "1"));
        Assert.Equal(12, monster.UnitStrengthPerModel);
    }

    [Fact]
    public void ARiddenMonster_CountsTheLargerWoundsAndAddsItsRider()
    {
        var beast = new ProfileEntry { Name = "Dragon", M = 6, WS = 6, S = 6, T = 6, W = 6, I = 3, A = 5 };
        var ridden = new UnitConfiguration(TestHelpers.MakeUnit(
            troopType: "Monster", w: 3, unitSize: "1", mountProfile: beast, mount: "Dragon"));

        Assert.True(ridden.HasMount);
        Assert.Equal(2 * 6 + 1, ridden.UnitStrengthPerModel);
    }

    [Fact]
    public void AMonstrousCreature_HasItsValue_PlusARider()
    {
        var mount = new ProfileEntry { Name = "Manticore", M = 6, WS = 5, S = 5, T = 5, W = 4, I = 5, A = 4 };
        Assert.Equal(4, new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Monstrous Creature"))
            .UnitStrengthPerModel);
        Assert.Equal(5, new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Monstrous Creature", mountProfile: mount, mount: "Manticore"))
            .UnitStrengthPerModel);
    }

    [Fact]
    public void ATypeThatFormsNoRanks_GetsNoRankBonus()
    {
        var monsters = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Monster", unitSize: "1+"))
        {
            ModelCount = 3,
            Frontage = 1,
        };

        Assert.Equal(3, monsters.Ranks);
        Assert.Equal(0, monsters.CompleteRanks(3));
        Assert.Equal(0, monsters.RankBonus);
    }

    [Fact]
    public void Infantry_StillGetTheirRankBonus()
    {
        var infantry = new UnitConfiguration(TestHelpers.MakeUnit()) { ModelCount = 15, Frontage = 5 };
        Assert.Equal(2, infantry.RankBonus);
    }

    // ─── Through the engine ────────────────────────────────────────

    [Fact]
    public void MountsMakeNoSupportingAttacks()
    {
        // CAVALRY: "Mounts are not allowed to make supporting attacks."
        var horse = new ProfileEntry { Name = "Warhorse", M = 8, WS = 3, S = 3, T = 3, W = 1, I = 3, A = 1 };
        var knights = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Cavalry", mountProfile: horse))
        {
            ModelCount = 10,
            Frontage = 5,
        };

        Assert.Equal(5, knights.MountAttacks());
    }

    [Fact]
    public void MonstrousInfantry_SupportWithUpToThreeAttacks()
    {
        // Six models three wide, A3: the second rank supports with all three of its attacks.
        var ogres = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Monstrous Infantry", a: 3))
        {
            ModelCount = 6,
            Frontage = 3,
        };

        Assert.Equal(3 * 3 + 3 * 3, ogres.TotalAttacks(isCharging: false, combatRound: 1));
    }
}
