using System.Text.Json;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;
using Warhammer.Services;

namespace Warhammer.Tests;

/// <summary>
/// WAR's weapons, armour and common magic items as the repository reads them from
/// core-rules.json, whose items have names rather than keys and whose text is a list of blocks.
/// The expected figures are the rulebook's, as the app's earlier WAR files held them.
/// </summary>
public class WarCoreRulesTests
{
    private static GameDataRepository Repo => TestHelpers.RepoFor(GameSystems.War);

    // ─── Weapons and armour, by name ─────────────────────────────

    [Fact]
    public void EveryCloseCombatWeapon_MapsToAKey()
    {
        var unmapped = TestHelpers.CoreData.Weapons!.CloseCombat.Items
            .Where(i => !CloseCombatWeaponKeyExtensions.TryFromName(i.Name, out _))
            .Select(i => i.Name);

        Assert.Empty(unmapped);
        Assert.All(Enum.GetValues<CloseCombatWeaponKey>(), key => Assert.NotNull(Repo.GetWeapon(key)));
    }

    [Fact]
    public void EveryArmour_MapsToAKey()
    {
        var unmapped = TestHelpers.CoreData.Weapons!.Armour.Items
            .Where(i => !ArmourKeyExtensions.TryFromName(i.Name, out _))
            .Select(i => i.Name);

        Assert.Empty(unmapped);
        Assert.All(Enum.GetValues<ArmourKey>(), key => Assert.NotNull(Repo.GetArmour(key)));
    }

    [Fact]
    public void TheHandWeapon_IsAsUserWithNoRules()
    {
        var hand = Repo.GetHandWeapon();

        Assert.Equal("HAND WEAPON", hand.Name);
        Assert.Equal(new WeaponStrength.AsUser(), hand.Strength);
        Assert.Equal(new ParsedWeaponRules(), hand.Rules);
    }

    [Fact]
    public void TheGreatWeapon_IsAsUserPlusOne_WithMightyBlowAndMinusTwoInitiative()
    {
        var great = Repo.GetWeapon(CloseCombatWeaponKey.GreatWeapon)!;

        Assert.Equal(new WeaponStrength.Modifier(1), great.Strength);
        Assert.Equal(1, great.Rules.MightyBlow);
        Assert.Equal(WeaponCondition.Always, great.Rules.MightyBlowCondition);
        Assert.True(great.Rules.RequiresTwoHands);
        Assert.Equal(-2, great.Rules.InitiativeMod);
        Assert.Equal(WeaponCondition.Always, great.Rules.InitiativeModCondition);
    }

    [Fact]
    public void TheSpear_TakesItsConditionsFromTheMarkedRules()
    {
        // "Mighty Blow (1)*": the asterisk ties it to the note about holding a charge to the front.
        var spear = Repo.GetWeapon(CloseCombatWeaponKey.Spear)!;

        Assert.Equal(new WeaponStrength.AsUser(), spear.Strength);
        Assert.Equal(1, spear.Rules.FightInExtraRanks);
        Assert.Equal(1, spear.Rules.MightyBlow);
        Assert.Equal(WeaponCondition.WhenBeingCharged, spear.Rules.MightyBlowCondition);
        Assert.True(spear.Rules.MightyBlowExcludesLightTargets);
        Assert.Equal(1, spear.Rules.InitiativeMod);
        Assert.Equal(WeaponCondition.FirstRound, spear.Rules.InitiativeModCondition);
    }

    [Fact]
    public void ThePike_TakesEachConditionFromItsOwnFootnote()
    {
        // "Initiative (+2)**" and "Mighty Blow (1)*": each takes the footnote with as many asterisks.
        var pike = Repo.GetWeapon(CloseCombatWeaponKey.Pike)!;

        Assert.Equal(new WeaponStrength.AsUser(), pike.Strength);
        Assert.Equal(3, pike.Rules.FightInExtraRanks);
        Assert.Equal(2, pike.Rules.InitiativeMod);
        Assert.Equal(WeaponCondition.FirstRound, pike.Rules.InitiativeModCondition);
        Assert.Equal(1, pike.Rules.MightyBlow);
        Assert.Equal(WeaponCondition.WhenBeingCharged, pike.Rules.MightyBlowCondition);
        Assert.True(pike.Rules.MightyBlowExcludesLightTargets);
    }

    [Fact]
    public void ThePolearm_IsAsUserPlusOne_WithAFirstRoundInitiativeBonus()
    {
        var polearm = Repo.GetWeapon(CloseCombatWeaponKey.Polearm)!;

        Assert.Equal(new WeaponStrength.Modifier(1), polearm.Strength);
        Assert.Equal(1, polearm.Rules.InitiativeMod);
        Assert.Equal(WeaponCondition.FirstRound, polearm.Rules.InitiativeModCondition);
        Assert.True(polearm.Rules.RequiresTwoHands);
    }

    [Fact]
    public void TwoHandWeapons_GiveAnExtraAttackAndParry()
    {
        var weapons = Repo.GetWeapon(CloseCombatWeaponKey.TwoAdditionalHandWeapons)!;

        Assert.Equal(1, weapons.Rules.ExtraAttacks);
        Assert.Equal(6, weapons.Rules.Parry);
    }

    [Fact]
    public void TheHeavyLance_BitesOnlyOnTheCharge()
    {
        var lance = Repo.GetWeapon(CloseCombatWeaponKey.HeavyLance)!;

        Assert.Equal(new WeaponStrength.AsUser(), lance.Strength);
        Assert.Equal(2, lance.Rules.MightyBlow);
        Assert.Equal(WeaponCondition.WhenCharging, lance.Rules.MightyBlowCondition);
        Assert.Equal(2, lance.Rules.InitiativeMod);
        Assert.Equal(WeaponCondition.WhenCharging, lance.Rules.InitiativeModCondition);
    }

    [Fact]
    public void TheLightLance_BitesOnlyOnTheCharge()
    {
        var lance = Repo.GetWeapon(CloseCombatWeaponKey.LightLance)!;

        Assert.Equal(new WeaponStrength.AsUser(), lance.Strength);
        Assert.Equal(1, lance.Rules.MightyBlow);
        Assert.Equal(WeaponCondition.WhenCharging, lance.Rules.MightyBlowCondition);
        Assert.Equal(1, lance.Rules.InitiativeMod);
        Assert.Equal(WeaponCondition.WhenCharging, lance.Rules.InitiativeModCondition);
    }

    [Fact]
    public void TheFlail_IsMightyBlowTwo_Always()
    {
        var flail = Repo.GetWeapon(CloseCombatWeaponKey.Flail)!;

        Assert.Equal(2, flail.Rules.MightyBlow);
        Assert.Equal(WeaponCondition.Always, flail.Rules.MightyBlowCondition);
        Assert.True(flail.Rules.RequiresTwoHands);
        Assert.Equal(0, flail.Rules.InitiativeMod);
    }

    [Fact]
    public void Shields_ArePlusOneForASixPlus_AndParry()
    {
        // "+1/6+" in both columns, and Parry (6+).
        Assert.Equal(new Armour
        {
            Key = ArmourKey.Shields,
            Name = "SHIELDS",
            CombatSaveModifier = 1,
            CombatStandaloneSave = 6,
            MissileSaveModifier = 1,
            MissileStandaloneSave = 6,
            ParryValue = 6,
        }, Repo.GetArmour(ArmourKey.Shields));
    }

    [Fact]
    public void HeavyArmour_IsPlusThreeForAFourPlus()
    {
        Assert.Equal(new Armour
        {
            Key = ArmourKey.HeavyArmour,
            Name = "HEAVY ARMOUR",
            CombatSaveModifier = 3,
            CombatStandaloneSave = 4,
            MissileSaveModifier = 3,
            MissileStandaloneSave = 4,
            ParryValue = null,
        }, Repo.GetArmour(ArmourKey.HeavyArmour));
    }

    // ─── Common magic items ──────────────────────────────────────

    private static Task<IReadOnlyList<MagicItemEntry>> CommonItems() => Repo.GetCommonMagicItemsAsync();

    [Fact]
    public async Task TheRulebookHasEightyTwoCommonItems_InSixCategories()
    {
        var items = await CommonItems();

        Assert.Equal(82, items.Count);
        Assert.Equal(
            ["magic_weapon", "magic_armour", "talisman", "arcane_item", "enchanted_item", "magic_standard"],
            items.Select(i => i.Category).Distinct());
    }

    /// <summary>Entries as the earlier common-magic-items.json had them, field for field.</summary>
    [Theory]
    [InlineData(0, "Giant Blade", "45", "magic_weapon", "The wielder gains +3 Strength.", null)]
    [InlineData(8, "Headsman's Axe", "15", "magic_weapon", "The wielder gains the Killing Blow special rule.", null)]
    [InlineData(22, "Trickster's Helm", "30", "magic_armour",
        "The helmet gives the wearer a 6+ armour save. Any successful roll To Wound made against the wearer of the Trickster's Helm must be re-rolled.",
        "Infantry, Monstrous Infantry or Cavalry")]
    [InlineData(61, "Ruby Ring of Ruin", "35", "enchanted_item",
        "The Ruby Ring of Ruin contains the Fireball spell from the Lore of Fire.", null)]
    [InlineData(62, "Boots of Flight", "20", "enchanted_item",
        "The Boots of Flight give the wearer the Movement 10 and the Strider special rule.", "Infantry")]
    public async Task ACommonItem_IsAsTheBuilderHadIt(
        int index, string name, string points, string category, string description, string? restriction)
    {
        var expected = new MagicItemEntry
        {
            Name = name, Points = points, Category = category, Description = description, Restriction = restriction,
        };

        Assert.Equal(expected, (await CommonItems())[index]);
    }

    [Theory]
    [InlineData("GIANT BLADE", "Giant Blade")]
    [InlineData("SHIELD OF THE WARRIOR TRUE", "Shield of the Warrior True")]      // small words
    [InlineData("THE BANNER OF THE XII LEGIONS", "The Banner of the XII Legions")] // opens on one; a numeral
    [InlineData("RUNE OF FURY II", "Rune of Fury II")]
    [InlineData("WAR-HORN OF KARAK", "War-Horn of Karak")]                         // after a hyphen
    [InlineData("HEADSMAN'S AXE", "Headsman's Axe")]                               // not after an apostrophe
    [InlineData("'ARD BOYZ", "'Ard Boyz")]                                         // past an opening one
    [InlineData("SWORD (OF) STRIFE", "Sword (of) Strife")]                         // a small word in brackets
    [InlineData("BOOTS/GLOVES OF FLIGHT", "Boots/Gloves of Flight")]
    [InlineData("LICHE-LORD'S IV CROWN", "Liche-Lord's IV Crown")]
    public void ANameInCapitals_IsTitleCasedByTheBuildersRule(string printed, string expected)
    {
        Assert.Equal(expected, CoreRulesService.ItemName(printed));
    }

    [Fact]
    public void ANameAlreadyInNormalCase_IsKeptAsPrinted()
    {
        Assert.Equal("Sword OF might", CoreRulesService.ItemName("Sword OF might"));
    }

    [Theory]
    [InlineData("45", "45")]
    [InlineData("null", "0")]
    [InlineData("[5, 35, 55]", "5/35/55")]
    [InlineData("2.5", "2.5")]
    [InlineData("""[["Characters", "free"], ["Cavalry/Infantry", "1 point per model"]]""",
        "Characters free\nCavalry/Infantry 1 point per model")]
    public void ACost_IsWrittenAsTheBuildersString(string json, string expected)
    {
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(expected, CoreRulesService.CostText(doc.RootElement));
    }

    // ─── Text blocks ─────────────────────────────────────────────

    private static string Flatten(string blocksJson)
    {
        var blocks = JsonSerializer.Deserialize<List<JsonElement>>(blocksJson)!;
        return CoreRulesService.FlattenText(blocks);
    }

    [Fact]
    public void Text_StringsAndRuns_AreOneLineEach()
    {
        Assert.Equal("Plain.\nThe Fireball spell, from the Lore of Fire.",
            Flatten("""["Plain.", ["The ", {"emph": "Fireball"}, " spell, from the ", {"strong": "Lore of Fire"}, "."]]"""));
    }

    [Fact]
    public void Text_HeadsAndNotes_AreTheirText()
    {
        Assert.Equal("RANKS\n*Only on foot.", Flatten("""[{"head": "RANKS"}, {"note": "*Only on foot."}]"""));
    }

    [Fact]
    public void Text_ListsAreOneItemALine()
    {
        Assert.Equal("Rules:\n- Fear\n- Two Handed Mighty",
            Flatten("""["Rules:", {"list": ["Fear", ["Two Handed ", {"emph": "Mighty"}]]}]"""));
        Assert.Equal("- Fly\n- Swiftstride", Flatten("""[{"whole-model": ["Fly", "Swiftstride"]}]"""));
    }

    [Fact]
    public void Text_ChartsAreOneRowALine_AndDiagramsAreDropped()
    {
        Assert.Equal("Roll | Result\n1 | Nothing\nAfter.",
            Flatten("""[{"chart": [["Roll", "Result"], ["1", "Nothing"]]}, {"diagram": "x.png", "fraction": 0.5}, "After."]"""));
    }

    [Fact]
    public void Text_NoneIsEmpty()
    {
        Assert.Equal("", CoreRulesService.FlattenText(null));
    }
}
