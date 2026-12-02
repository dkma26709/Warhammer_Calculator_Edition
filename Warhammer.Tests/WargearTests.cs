using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;

namespace Warhammer.Tests;

/// <summary>
/// The bought-gear side of the Armoury: the weapon, armour and mount options the Builder's editor
/// shows, written with its semantics, and the bought gear a magic weapon, suit or shield leaves unused.
/// </summary>
public class WargearTests
{
    /// <summary>The wap-v3 Empire General as shipped: hand weapon, weapon, missile, armour, shield and mount options.</summary>
    private static async Task<UnitConfiguration> GeneralAsync()
    {
        var units = await TestHelpers.RepoFor(GameSystems.WapV3).GetUnitsAsync(FactionKey.TheEmpire);
        return new UnitConfiguration(units.First(u => u.Name == "General"));
    }

    private static async Task<MagicItemEntry> EmpireItemAsync(string name) =>
        (await TestHelpers.RepoFor(GameSystems.WapV3).GetFactionExtrasAsync(FactionKey.TheEmpire)).MagicItems.Single(i => i.Name == name);

    private static async Task<MagicItemEntry> CommonItemAsync(string name) =>
        (await TestHelpers.RepoFor(GameSystems.WapV3).GetCommonMagicItemsAsync()).Single(i => i.Name == name);

    private static WargearGroup GroupLabelled(UnitConfiguration config, OptionSection section, string label) =>
        Wargear.Groups(config, section).Single(g => g.Label == label);

    /// <summary>Select the choice named <paramref name="choice"/> in the group labelled <paramref name="label"/>.</summary>
    private static void Buy(UnitConfiguration config, OptionSection section, string label, string choice)
    {
        var group = GroupLabelled(config, section, label);
        Assert.True(Wargear.Set(config, group.OptionIndex, group.Choices.Single(c => c.Name == choice).ChoiceIndex, true));
    }

    private static WargearChoice ChoiceNamed(UnitConfiguration config, OptionSection section, string label, string choice) =>
        GroupLabelled(config, section, label).Choices.Single(c => c.Name == choice);

    // ─── Groups ──────────────────────────────────────────────────

    [Fact]
    public async Task Groups_OfTheGeneral_Weapons_AreACloseCombatAndAMissileDropdown()
    {
        var groups = Wargear.Groups(await GeneralAsync(), OptionSection.Weapons);

        Assert.Equal(["Close combat weapon", "Missile weapon"], groups.Select(g => g.Label));
        Assert.All(groups, g => Assert.Equal(WargearControl.Pick, g.Control));
        Assert.All(groups, g => Assert.Equal(6, g.Choices.Count));
        Assert.Equal(
            ["Additional hand weapon", "Spear", "Light lance", "Heavy lance", "Polearm", "Great weapon"],
            groups[0].Choices.Select(c => c.Name));
        Assert.Equal([5.0, 5, 5, 10, 10, 15], groups[0].Choices.Select(c => c.Points));
        Assert.All(groups.SelectMany(g => g.Choices), c => Assert.False(c.IsSelected || c.PerModel));
    }

    [Fact]
    public async Task Groups_OfTheGeneral_Armour_AreASuitDropdownAndAShieldCheckbox()
    {
        var groups = Wargear.Groups(await GeneralAsync(), OptionSection.Armour);

        Assert.Equal(["Armour", "Shield"], groups.Select(g => g.Label));
        Assert.Equal([WargearControl.Pick, WargearControl.Checkbox], groups.Select(g => g.Control));
        Assert.Equal(["Light armour", "Medium armour", "Heavy armour"], groups[0].Choices.Select(c => c.Name));
        Assert.Equal([3.0, 9, 18], groups[0].Choices.Select(c => c.Points));
        Assert.Equal(5, Assert.Single(groups[1].Choices).Points);
    }

    [Fact]
    public async Task Groups_OfTheGeneral_Mount_IsOneDropdownOfFour()
    {
        var group = Assert.Single(Wargear.Groups(await GeneralAsync(), OptionSection.Mount));

        Assert.Equal("Mount", group.Label);
        Assert.Equal(WargearControl.Pick, group.Control);
        Assert.Equal(
            ["Warhorse", "Pegasus", "Griffon (General only)", "Imperial Griffon (General only)"],
            group.Choices.Select(c => c.Name));
        Assert.Equal([15.0, 25, 125, 175], group.Choices.Select(c => c.Points));
    }

    [Theory]
    [InlineData(OptionSection.Equipment)]
    [InlineData(OptionSection.Upgrades)]
    public async Task Groups_OfOtherSections_AreEmpty(OptionSection section)
    {
        Assert.Empty(Wargear.Groups(await GeneralAsync(), section));
    }

    [Fact]
    public void Groups_ShowAFlatUpgradeNamingAWeapon_AsACheckbox()
    {
        var unit = TestHelpers.MakeUnit(options: [new() { Type = "upgrade", Upgrade = "Great weapon", Points = 2, PerModel = true }]);

        var group = Assert.Single(Wargear.Groups(new UnitConfiguration(unit), OptionSection.Weapons));

        Assert.Equal(WargearControl.Checkbox, group.Control);
        var choice = Assert.Single(group.Choices);
        Assert.Equal(("Great weapon", 2.0, true), (choice.Name, choice.Points, choice.PerModel));
    }

    // ─── Set ─────────────────────────────────────────────────────

    [Fact]
    public async Task Set_BuysAGreatWeapon_AndTheGeneralFightsWithIt()
    {
        var config = await GeneralAsync();
        var weapons = GroupLabelled(config, OptionSection.Weapons, "Close combat weapon");

        Assert.True(Wargear.Set(config, weapons.OptionIndex, 5, true));
        Assert.Equal(5, config.SelectedUpgrades[weapons.OptionIndex]);
        Assert.Equal(CloseCombatWeaponKey.GreatWeapon, config.SelectedWeapon);
        Assert.False(Wargear.Set(config, weapons.OptionIndex, 5, true));

        Assert.True(Wargear.Set(config, weapons.OptionIndex, 4, true));
        Assert.Equal(CloseCombatWeaponKey.Polearm, config.SelectedWeapon);

        Assert.False(Wargear.Set(config, weapons.OptionIndex, 5, false));
        Assert.True(Wargear.Set(config, weapons.OptionIndex, 4, false));
        Assert.False(config.SelectedUpgrades.ContainsKey(weapons.OptionIndex));
        Assert.Equal(CloseCombatWeaponKey.HandWeapon, config.SelectedWeapon);
    }

    [Fact]
    public async Task Set_OnArmourAndShield_WritesTheEditorsPicks_AndLeavesTheWeaponAlone()
    {
        var config = await GeneralAsync();
        config.SelectedWeapon = CloseCombatWeaponKey.Spear;
        var armour = GroupLabelled(config, OptionSection.Armour, "Armour");
        var shield = GroupLabelled(config, OptionSection.Armour, "Shield");

        Assert.True(Wargear.Set(config, armour.OptionIndex, 2, true));
        Assert.True(Wargear.Set(config, armour.OptionIndex, 1, true));
        Assert.True(Wargear.Set(config, shield.OptionIndex, 0, true));

        Assert.Equal(1, config.SelectedUpgrades[armour.OptionIndex]);
        Assert.Equal(0, config.SelectedUpgrades[shield.OptionIndex]);
        Assert.Equal([ArmourKey.MediumArmour, ArmourKey.Shields], config.EffectiveArmour);
        Assert.Equal(CloseCombatWeaponKey.Spear, config.SelectedWeapon);

        Assert.True(Wargear.Set(config, shield.OptionIndex, 0, false));
        Assert.False(config.SelectedUpgrades.ContainsKey(shield.OptionIndex));
    }

    [Fact]
    public async Task Set_OnTheMount_PicksOneOrNone_AndLeavesTheWeaponAlone()
    {
        var config = await GeneralAsync();
        var mount = Assert.Single(Wargear.Groups(config, OptionSection.Mount));

        Assert.True(Wargear.Set(config, mount.OptionIndex, 0, true));
        Assert.True(Wargear.Set(config, mount.OptionIndex, 1, true));
        Assert.Equal(1, config.SelectedUpgrades[mount.OptionIndex]);
        Assert.Equal(CloseCombatWeaponKey.HandWeapon, config.SelectedWeapon);

        Assert.True(Wargear.Set(config, mount.OptionIndex, 1, false));
        Assert.False(config.SelectedUpgrades.ContainsKey(mount.OptionIndex));
    }

    /// <summary>The Spear of the Hierophant is a "Light lance/spear": the General fights with whichever fits, live.</summary>
    [Fact]
    public async Task ASplitMagicSpear_IsASpearOnFoot_AndALightLanceOnAWarhorse()
    {
        var config = await GeneralAsync();
        var extras = await TestHelpers.RepoFor(GameSystems.WapV3).GetFactionExtrasAsync(FactionKey.TheEmpire);
        Assert.True(Armoury.Equip(config, ArmourySlot.Weapon, extras.MagicItems.Single(i => i.Name == "Spear Of The Hierophant")));
        var mount = Assert.Single(Wargear.Groups(config, OptionSection.Mount));

        Assert.False(config.IsMounted);
        Assert.Equal(CloseCombatWeaponKey.Spear, config.FightingWeapon);

        Assert.True(Wargear.Set(config, mount.OptionIndex, mount.Choices.Single(c => c.Name == "Warhorse").ChoiceIndex, true));
        Assert.True(config.IsMounted);
        Assert.Equal(CloseCombatWeaponKey.LightLance, config.FightingWeapon);
        Assert.Equal(CloseCombatWeaponKey.LightLance, Warhammer.Calculator.CombatResolver.ResolveWeapon(config, TestHelpers.RepoFor(GameSystems.WapV3)).Key);

        Assert.True(Wargear.Set(config, mount.OptionIndex, mount.Choices.Single(c => c.Name == "Warhorse").ChoiceIndex, false));
        Assert.False(config.IsMounted);
        Assert.Equal(CloseCombatWeaponKey.Spear, config.FightingWeapon);
    }

    [Fact]
    public async Task Set_RefusesOptionsOutsideTheArmoury_AndChoicesOutOfRange()
    {
        var config = await GeneralAsync();
        var options = config.UnitEntry.Options!;
        int battleStandard = options.FindIndex(o => o.IsType(OptionType.BattleStandard));
        var weapons = GroupLabelled(config, OptionSection.Weapons, "Close combat weapon");

        Assert.False(Wargear.Set(config, battleStandard, 0, true));
        Assert.False(Wargear.Set(config, weapons.OptionIndex, 6, true));
        Assert.False(Wargear.Set(config, -1, 0, true));
        Assert.False(Wargear.Set(config, options.Count, 0, true));
        Assert.Empty(config.SelectedUpgrades);
    }

    [Fact]
    public void Set_InAChooseAnyGroup_TogglesEachChoice_AbsorbingADropdownPick()
    {
        var unit = TestHelpers.MakeUnit(options:
        [
            new()
            {
                Type = "equipment",
                Action = "choose",
                Raw = "May choose any of the following:",
                Choices =
                [
                    new OptionChoice { Name = ["Additional hand weapons"], Points = 1, PerModel = true },
                    new OptionChoice { Name = ["Great weapons"], Points = 2, PerModel = true },
                ],
            },
        ]);
        var config = new UnitConfiguration(unit);
        config.SelectedUpgrades[0] = 0;

        Assert.Equal(WargearControl.Many, Assert.Single(Wargear.Groups(config, OptionSection.Weapons)).Control);
        Assert.True(Wargear.Set(config, 0, 1, true));

        Assert.Equal([0, 1], config.SelectedMultiUpgrades[0]);
        Assert.False(config.SelectedUpgrades.ContainsKey(0));

        Assert.Equal(CloseCombatWeaponKey.HandWeapon, config.SelectedWeapon);

        config.SelectedWeapon = CloseCombatWeaponKey.TwoAdditionalHandWeapons;
        Assert.True(Wargear.Set(config, 0, 0, false));
        Assert.Equal([1], config.SelectedMultiUpgrades[0]);
        Assert.Equal(CloseCombatWeaponKey.GreatWeapon, config.SelectedWeapon);
    }

    // ─── Set and the weapon the calculator fights with ───────────

    /// <summary>Buying a pistol in the window from the Matchup page must not undo its "Fight with" pick.</summary>
    [Fact]
    public async Task Set_OnAMissileWeapon_LeavesTheFightWithPickAlone()
    {
        var config = await GeneralAsync();
        Buy(config, OptionSection.Weapons, "Close combat weapon", "Great weapon");
        config.SelectedWeapon = CloseCombatWeaponKey.HandWeapon;

        Buy(config, OptionSection.Weapons, "Missile weapon", "Pistol");

        Assert.Equal(CloseCombatWeaponKey.HandWeapon, config.SelectedWeapon);
    }

    [Fact]
    public async Task Set_TurningAGreatWeaponOn_FightsWithIt()
    {
        var config = await GeneralAsync();
        config.SelectedWeapon = CloseCombatWeaponKey.HandWeapon;

        Buy(config, OptionSection.Weapons, "Close combat weapon", "Great weapon");

        Assert.Equal(CloseCombatWeaponKey.GreatWeapon, config.SelectedWeapon);
    }

    [Fact]
    public async Task Set_TurningAWeaponOff_KeepsAWeaponStillCarried_ElseFightsWithTheListedOne()
    {
        var config = await GeneralAsync();
        var weapons = GroupLabelled(config, OptionSection.Weapons, "Close combat weapon");
        Buy(config, OptionSection.Weapons, "Close combat weapon", "Great weapon");

        config.SelectedWeapon = CloseCombatWeaponKey.HandWeapon;
        Assert.True(Wargear.Set(config, weapons.OptionIndex, 5, false));
        Assert.Equal(CloseCombatWeaponKey.HandWeapon, config.SelectedWeapon);

        Buy(config, OptionSection.Weapons, "Close combat weapon", "Polearm");
        Assert.True(Wargear.Set(config, weapons.OptionIndex, 4, false));
        Assert.Equal(CloseCombatWeaponKey.HandWeapon, config.SelectedWeapon);
    }

    // ─── Not used beside magic gear ──────────────────────────────

    [Fact]
    public async Task SwordOfMight_LeavesTheBoughtGreatWeaponUnused()
    {
        var config = await GeneralAsync();
        Buy(config, OptionSection.Weapons, "Close combat weapon", "Great weapon");
        Assert.True(Armoury.Equip(config, ArmourySlot.Weapon, await CommonItemAsync("Sword of Might")));

        Assert.Equal(CloseCombatWeaponKey.HandWeapon, config.FightingWeapon);
        Assert.Equal(CloseCombatWeaponKey.GreatWeapon, config.SelectedWeapon);
        Assert.Equal("Not used in combat: the model fights with the Sword of Might.",
            ChoiceNamed(config, OptionSection.Weapons, "Close combat weapon", "Great weapon").NotUsedReason);
        Assert.Null(ChoiceNamed(config, OptionSection.Weapons, "Close combat weapon", "Polearm").NotUsedReason);

        var unused = Assert.Single(Wargear.Unused(config));
        Assert.Equal("Great weapon", unused.Choice.Name);
        Assert.Equal("Close combat weapon", unused.Group.Label);
    }

    [Fact]
    public async Task AMagicWeapon_LeavesAMissileWeaponInUse()
    {
        var config = await GeneralAsync();
        Buy(config, OptionSection.Weapons, "Missile weapon", "Pistol");
        Armoury.Equip(config, ArmourySlot.Weapon, await CommonItemAsync("Sword of Might"));

        Assert.Empty(Wargear.Unused(config));
    }

    [Fact]
    public async Task AMagicMissileWeapon_LeavesTheBoughtGreatWeaponInUse()
    {
        var config = await GeneralAsync();
        Buy(config, OptionSection.Weapons, "Close combat weapon", "Great weapon");
        var arquebus = await EmpireItemAsync("Von Trickschotte'S Wondrous Arquebus");

        Assert.Empty(Wargear.Displaced(config, arquebus));
        Assert.True(Armoury.Equip(config, ArmourySlot.Weapon, arquebus));

        Assert.True(config.SelectedMagicItems.Single().IsMissile);
        Assert.Null(config.MagicWeapon);
        Assert.Equal(CloseCombatWeaponKey.GreatWeapon, config.FightingWeapon);
        Assert.Empty(Wargear.Unused(config));
    }

    /// <summary>The calculator's "Magic weapon fights as" pick lasts until another magic weapon replaces the item.</summary>
    [Fact]
    public async Task ACountsAsPick_GivesWayToTheNextMagicWeaponsOwnType()
    {
        var config = await GeneralAsync();
        Armoury.Equip(config, ArmourySlot.Weapon, await CommonItemAsync("Sword of Might"));
        Assert.True(config.SetMagicWeaponCountsAs(CloseCombatWeaponKey.GreatWeapon));
        Assert.Equal(CloseCombatWeaponKey.GreatWeapon, config.FightingWeapon);

        Assert.True(Armoury.Equip(config, ArmourySlot.Weapon, await CommonItemAsync("Sword of Battle")));
        Assert.Equal(CloseCombatWeaponKey.HandWeapon, config.FightingWeapon);

        Assert.True(Armoury.Equip(config, ArmourySlot.Weapon, await EmpireItemAsync("Spear Of The Hierophant")));
        Assert.Equal(CloseCombatWeaponKey.Spear, config.FightingWeapon);
    }

    [Fact]
    public async Task ArmourOfFortune_ReplacesBoughtHeavyArmour()
    {
        var config = await GeneralAsync();
        Buy(config, OptionSection.Armour, "Armour", "Heavy armour");
        Assert.Equal(4, Wargear.ArmourSave(config));

        Assert.True(Armoury.Equip(config, ArmourySlot.Armour, await CommonItemAsync("Armour of Fortune")));

        Assert.Equal([ArmourKey.MediumArmour], config.EffectiveArmour);
        Assert.Equal(5, Wargear.ArmourSave(config));
        Assert.Equal("Replaced by the Armour of Fortune: a model wears one suit of armour.",
            ChoiceNamed(config, OptionSection.Armour, "Armour", "Heavy armour").NotUsedReason);
    }

    [Fact]
    public async Task ArmourOfDestiny_Alone_GivesAFourPlusSave()
    {
        var config = await GeneralAsync();
        Assert.Null(Wargear.ArmourSave(config));

        Armoury.Equip(config, ArmourySlot.Armour, await CommonItemAsync("Armour of Destiny"));

        Assert.Equal(4, Wargear.ArmourSave(config));
        Assert.Empty(Wargear.Unused(config));
    }

    [Fact]
    public async Task EnchantedShield_ReplacesTheBoughtShield()
    {
        var config = await GeneralAsync();
        Buy(config, OptionSection.Armour, "Shield", "Shield");
        Armoury.Equip(config, ArmourySlot.Armour, await CommonItemAsync("Enchanted Shield"));

        Assert.Single(config.EffectiveArmour, k => k == ArmourKey.Shields);
        Assert.Equal("Replaced by the Enchanted Shield: a model carries one shield.",
            ChoiceNamed(config, OptionSection.Armour, "Shield", "Shield").NotUsedReason);
        Assert.Equal("Shield", Assert.Single(Wargear.Unused(config)).Group.Label);
    }

    [Fact]
    public async Task ADragonhelm_LeavesBoughtArmourInUse()
    {
        var config = await GeneralAsync();
        Buy(config, OptionSection.Armour, "Armour", "Heavy armour");
        Buy(config, OptionSection.Armour, "Shield", "Shield");
        Armoury.Equip(config, ArmourySlot.Armour, await CommonItemAsync("Dragonhelm"));

        Assert.Empty(Wargear.Unused(config));
        Assert.Equal(3, Wargear.ArmourSave(config));
    }

    [Fact]
    public async Task AnItemNamedWithItsArticle_IsNotGivenASecondOne()
    {
        var config = await GeneralAsync();
        Buy(config, OptionSection.Armour, "Shield", "Shield");
        config.SelectedMagicItems.Add(new SelectedMagicItem
        {
            Name = "The Grail Shield", Category = MagicItemCategories.MagicArmour, PointsCost = 25,
            ArmourKind = MagicArmourKind.Shield,
        });

        Assert.Equal("Replaced by The Grail Shield: a model carries one shield.",
            ChoiceNamed(config, OptionSection.Armour, "Shield", "Shield").NotUsedReason);
    }

    // ─── Points ──────────────────────────────────────────────────

    [Fact]
    public async Task Points_AddUpTheBoughtWeaponsArmourAndMount_AsTheUnitCostDoes()
    {
        var config = await GeneralAsync();
        double before = config.TotalPointsCost;
        Buy(config, OptionSection.Weapons, "Close combat weapon", "Great weapon");
        Buy(config, OptionSection.Weapons, "Missile weapon", "Pistol");
        Buy(config, OptionSection.Armour, "Armour", "Heavy armour");
        Buy(config, OptionSection.Armour, "Shield", "Shield");
        Buy(config, OptionSection.Mount, "Mount", "Pegasus");

        Assert.Equal(15 + 5 + 18 + 5 + 25, Wargear.Points(config));
        Assert.Equal(config.TotalPointsCost - before, Wargear.Points(config));
    }

    [Fact]
    public void Points_PerModelChoices_CountEveryModel()
    {
        var unit = TestHelpers.MakeUnit(options:
        [
            new()
            {
                Type = "equipment",
                Action = "add",
                Choices = [new OptionChoice { Name = ["Shields"], Points = 1, PerModel = true }],
            },
        ]);
        var config = new UnitConfiguration(unit) { ModelCount = 12 };
        Wargear.Set(config, 0, 0, true);

        Assert.Equal(12, Wargear.Points(config));
        Assert.Equal(config.UpgradeCost, Wargear.Points(config));
    }

    // ─── Displaced by a magic item not yet taken ─────────────────

    [Fact]
    public async Task Displaced_ByAMagicWeapon_IsTheBoughtCloseCombatWeapon_NotTheMissileWeapon()
    {
        var config = await GeneralAsync();
        Buy(config, OptionSection.Weapons, "Close combat weapon", "Great weapon");
        Buy(config, OptionSection.Weapons, "Missile weapon", "Pistol");

        Assert.Equal(["Great weapon"], Wargear.Displaced(config, await CommonItemAsync("Sword of Might")));
    }

    [Fact]
    public async Task Displaced_ByAMagicSuit_IsTheBoughtSuit_AndByAMagicShield_TheBoughtShield()
    {
        var config = await GeneralAsync();
        Buy(config, OptionSection.Armour, "Armour", "Heavy armour");
        Buy(config, OptionSection.Armour, "Shield", "Shield");

        Assert.Equal(["Heavy armour"], Wargear.Displaced(config, await CommonItemAsync("Armour of Fortune")));
        Assert.Equal(["Shield"], Wargear.Displaced(config, await CommonItemAsync("Enchanted Shield")));
    }

    [Fact]
    public async Task Displaced_IsEmpty_ForAHelm_ATalisman_OrNothingBought()
    {
        var config = await GeneralAsync();
        Assert.Empty(Wargear.Displaced(config, await CommonItemAsync("Armour of Fortune")));

        Buy(config, OptionSection.Armour, "Armour", "Heavy armour");
        Assert.Empty(Wargear.Displaced(config, await CommonItemAsync("Dragonhelm")));
        Assert.Empty(Wargear.Displaced(config, await CommonItemAsync("Talisman of Protection")));
    }
}
