using Warhammer.Models.Domain;
using Warhammer.Models.Json;

namespace Warhammer.Tests;

/// <summary>
/// The slot rules of the Armoury window: one item per printed category, arcane items for
/// wizards only, the banner where the unit has a standard bearer with a banner allowance.
/// </summary>
public class ArmouryTests
{
    private static readonly List<MagicItemEntry> Items =
    [
        Item("Sword of Battle", "25", MagicItemCategories.MagicWeapon),
        Item("Sword of Might", "20", MagicItemCategories.MagicWeapon),
        Item("Biting Blade", "10", MagicItemCategories.MagicWeapon),
        Item("axe of Ages", "20", MagicItemCategories.MagicWeapon),
        Item("Enchanted Shield", "10", MagicItemCategories.MagicArmour),
        Item("Talisman of Protection", "15", MagicItemCategories.Talisman),
        Item("Ruby Ring", "30", MagicItemCategories.EnchantedItem),
        Item("Power Stone", "25", MagicItemCategories.ArcaneItem),
        Item("War Banner", "25", MagicItemCategories.MagicStandard),
        Item("Banner of Might", "50", MagicItemCategories.MagicStandard),
    ];

    private static MagicItemEntry Item(string name, string points, string category) =>
        new() { Name = name, Points = points, Category = category };

    private static MagicItemEntry Named(string name) => Items.Single(i => i.Name == name);

    /// <summary>A character with a magic item allowance of <paramref name="allowance"/> and <paramref name="extra"/> options.</summary>
    private static UnitConfiguration Character(int allowance = 50, string? magic = null, params UnitOption[] extra)
    {
        var options = new List<UnitOption> { new() { Type = "magic_items", PointsLimit = allowance } };
        options.AddRange(extra);
        var unit = TestHelpers.MakeUnit(name: "Captain", troopType: "Infantry (Character)", options: options);
        return new UnitConfiguration(unit with { RawEntry = unit.RawEntry with { Magic = magic } });
    }

    private static UnitOption WizardUpgrade => new() { Type = "wizard_upgrade", Points = 35 };
    private static UnitOption BattleStandard => new() { Type = "battle_standard", Points = 25 };

    /// <summary>A unit whose standard bearer may carry a magic standard of up to 50 points.</summary>
    private static UnitConfiguration UnitWithStandard()
    {
        var unit = TestHelpers.MakeUnit(options:
        [
            new()
            {
                Type = "command",
                Role = "Standard Bearer",
                Points = 10,
                SubOptions = [new() { Type = "magic_standard", PointsLimit = 50 }],
            },
        ]);
        return new UnitConfiguration(unit) { HasStandardBearer = true };
    }

    // ─── Slots ───────────────────────────────────────────────────

    [Fact]
    public void ArmourySlots_MapEachSlotToItsCategoryAndBack()
    {
        Assert.Equal(Enum.GetValues<ArmourySlot>(), ArmourySlots.All);
        foreach (var slot in ArmourySlots.All)
            Assert.Equal(slot, ArmourySlots.FromCategory(ArmourySlots.CategoryOf(slot)));

        Assert.Null(ArmourySlots.FromCategory(MagicItemCategories.WeaponRune));
        Assert.Null(ArmourySlots.FromCategory("quirks_of_character"));
        Assert.Equal("Enchanted item", ArmourySlots.Label(ArmourySlot.Enchanted));
        Assert.Equal([true, true, true, true, true, false], ArmourySlots.All.Select(ArmourySlots.HasPin));
    }

    [Fact]
    public void Slots_AreTheSixInEnumOrder()
    {
        Assert.Equal(ArmourySlots.All, Armoury.Slots(Character()).Select(s => s.Slot));
    }

    [Fact]
    public void Arcane_LockedForAUnitWithNeitherWizardUpgradeNorMagicText()
    {
        var config = Character();

        var arcane = Armoury.Slot(config, ArmourySlot.Arcane);

        Assert.False(config.CanCarryArcaneItems);
        Assert.Equal("Only a Wizard may carry an arcane item.", arcane.LockReason);
        Assert.Equal(ArmourySlotStatus.Locked, arcane.Status);
    }

    [Fact]
    public void Arcane_OpenForAWizardUpgradeUnit()
    {
        var arcane = Armoury.Slot(Character(extra: WizardUpgrade), ArmourySlot.Arcane);

        Assert.False(arcane.IsLocked);
        Assert.Equal(ArmourySlotStatus.Empty, arcane.Status);
    }

    [Fact]
    public void Arcane_OpenForAnInnateWizardWithOnlyAMagicText()
    {
        var config = Character(magic: "Level 4 Wizard. Uses the Lore of Tzeentch.");

        Assert.False(config.IsWizardCapable);
        Assert.True(config.CanCarryArcaneItems);
        Assert.False(Armoury.Slot(config, ArmourySlot.Arcane).IsLocked);
    }

    [Theory]
    [InlineData(ArmourySlot.Weapon)]
    [InlineData(ArmourySlot.Armour)]
    [InlineData(ArmourySlot.Talisman)]
    [InlineData(ArmourySlot.Enchanted)]
    public void ItemSlots_AreNeverLocked(ArmourySlot slot)
    {
        Assert.Null(Armoury.Slot(Character(), slot).LockReason);
    }

    [Fact]
    public void Banner_OpenForAStandardBearerWithABannerBudget()
    {
        var banner = Armoury.Slot(UnitWithStandard(), ArmourySlot.Banner);

        Assert.Null(banner.LockReason);
        Assert.Equal(ArmourySlotStatus.Empty, banner.Status);
    }

    [Fact]
    public void Banner_LockedForTheBattleStandardBearer()
    {
        var config = Character(extra: BattleStandard);
        config.Loadout.IsBattleStandardBearer = true;

        Assert.Equal("The builder can't give the Battle Standard Bearer a magic standard yet.",
            Armoury.Slot(config, ArmourySlot.Banner).LockReason);
    }

    [Fact]
    public void Banner_LockedForACharacterWhoCouldCarryTheBattleStandard()
    {
        Assert.Equal("Only the Battle Standard Bearer may carry a magic standard.",
            Armoury.Slot(Character(extra: BattleStandard), ArmourySlot.Banner).LockReason);
    }

    [Fact]
    public void Banner_LockedForACharacterWithNoBanner()
    {
        Assert.Equal("This character can't carry a magic standard.",
            Armoury.Slot(Character(), ArmourySlot.Banner).LockReason);
    }

    [Fact]
    public void Banner_LockedWhenTheStandardBearerIsNotTaken()
    {
        var config = UnitWithStandard();
        config.HasStandardBearer = false;

        Assert.Equal("This character can't carry a magic standard.",
            Armoury.Slot(config, ArmourySlot.Banner).LockReason);
    }

    [Fact]
    public void LockedSlot_StillReportsTheItemALoadedListCarries()
    {
        var config = Character();
        config.SelectedMagicItems.Add(new SelectedMagicItem
        {
            Name = "Power Stone", Category = MagicItemCategories.ArcaneItem, PointsCost = 25,
        });

        var arcane = Armoury.Slot(config, ArmourySlot.Arcane);

        Assert.Equal("Power Stone", arcane.Item?.Name);
        Assert.True(arcane.IsLocked);
        Assert.Equal(ArmourySlotStatus.Equipped, arcane.Status);
    }

    // ─── Choices ─────────────────────────────────────────────────

    [Fact]
    public void Choices_AreTheSlotsCategoryOnly_CheapestFirstThenByName()
    {
        var choices = Armoury.Choices(Character(), Items, ArmourySlot.Weapon);

        Assert.Equal(["Biting Blade", "axe of Ages", "Sword of Might", "Sword of Battle"],
            choices.Select(c => c.Entry.Name));
        Assert.Equal([10.0, 20, 20, 25], choices.Select(c => c.Cost));
        Assert.All(choices, c => Assert.True(c.IsAffordable));
        Assert.All(choices, c => Assert.False(c.IsEquipped));
    }

    [Theory]
    [InlineData(ArmourySlot.Weapon)]
    [InlineData(ArmourySlot.Armour)]
    [InlineData(ArmourySlot.Talisman)]
    [InlineData(ArmourySlot.Enchanted)]
    public void Choices_ForAnItemSlot_NeverOfferAMagicStandard(ArmourySlot slot)
    {
        Assert.DoesNotContain(Armoury.Choices(Character(), Items, slot),
            c => c.Entry.Category == MagicItemCategories.MagicStandard);
    }

    [Fact]
    public void Choices_ForTheBanner_ArePricedAgainstTheBannerBudget()
    {
        var choices = Armoury.Choices(UnitWithStandard(), Items, ArmourySlot.Banner);

        Assert.Equal(["War Banner", "Banner of Might"], choices.Select(c => c.Entry.Name));
        Assert.Equal([25.0, 50], choices.Select(c => c.Cost));
        Assert.All(choices, c => Assert.True(c.IsAffordable));
    }

    [Fact]
    public void Choices_MarkTheEquippedItemAndWhatTheAllowanceStillCovers()
    {
        var config = Character(allowance: 50);
        Assert.True(Armoury.Equip(config, ArmourySlot.Enchanted, Named("Ruby Ring")));

        var choices = Armoury.Choices(config, Items, ArmourySlot.Weapon).ToDictionary(c => c.Entry.Name);

        Assert.True(choices["Sword of Might"].IsAffordable);
        Assert.False(choices["Sword of Battle"].IsAffordable);
        Assert.True(Armoury.Choices(config, Items, ArmourySlot.Enchanted).Single().IsEquipped);
    }

    [Fact]
    public void Choices_OnALockedSlot_AreAllUnaffordable()
    {
        var choices = Armoury.Choices(Character(), Items, ArmourySlot.Arcane);

        Assert.Equal("Power Stone", Assert.Single(choices).Entry.Name);
        Assert.All(choices, c => Assert.False(c.IsAffordable));
    }

    // ─── Equip / Clear ───────────────────────────────────────────

    [Fact]
    public void Equip_ChargesTheCost_AndReplacesTheItemInTheSameSlot()
    {
        var config = Character(allowance: 50);

        Assert.True(Armoury.Equip(config, ArmourySlot.Weapon, Named("Sword of Might")));
        Assert.Equal(20, config.MagicItemAllowanceSpent);

        Assert.True(Armoury.Equip(config, ArmourySlot.Weapon, Named("Biting Blade")));
        var weapon = Assert.Single(config.SelectedMagicItems);
        Assert.Equal("Biting Blade", weapon.Name);
        Assert.Equal(10, weapon.PointsCost);
        Assert.Equal(10, config.MagicItemAllowanceSpent);
    }

    [Fact]
    public void Equip_TheBanner_SetsTheSelectedBanner()
    {
        var config = UnitWithStandard();

        Assert.True(Armoury.Equip(config, ArmourySlot.Banner, Named("War Banner")));

        Assert.Equal("War Banner", config.Loadout.SelectedBanner?.Name);
        Assert.Equal(25, config.Loadout.SelectedBanner?.PointsCost);
        Assert.Empty(config.SelectedMagicItems);
    }

    [Fact]
    public void Equip_RefusedWhenUnaffordable()
    {
        var config = Character(allowance: 50);
        Armoury.Equip(config, ArmourySlot.Enchanted, Named("Ruby Ring"));

        Assert.False(Armoury.Equip(config, ArmourySlot.Weapon, Named("Sword of Battle")));
        Assert.Equal(["Ruby Ring"], config.SelectedMagicItems.Select(i => i.Name));
    }

    [Fact]
    public void Equip_Replacing_CountsTheCurrentItemsCostAsFreed()
    {
        var config = Character(allowance: 50);
        Armoury.Equip(config, ArmourySlot.Enchanted, Named("Ruby Ring"));
        Armoury.Equip(config, ArmourySlot.Weapon, Named("Sword of Might"));
        Assert.Equal(0, config.MagicItemAllowanceRemaining);

        Assert.True(Armoury.Equip(config, ArmourySlot.Weapon, Named("axe of Ages")));
        Assert.False(Armoury.Equip(config, ArmourySlot.Weapon, Named("Sword of Battle")));

        Assert.Equal(["Ruby Ring", "axe of Ages"], config.SelectedMagicItems.Select(i => i.Name));
        Assert.Equal(0, config.MagicItemAllowanceRemaining);
    }

    [Fact]
    public void Equip_TheItemAlreadyInTheSlot_KeepsItsModifier()
    {
        var config = Character();
        Armoury.Equip(config, ArmourySlot.Weapon, Named("Sword of Might"));
        config.SelectedMagicItems[0] = config.SelectedMagicItems[0] with { Modifier = new UnitModifier { StrengthBonus = 1 } };

        Assert.True(Armoury.Equip(config, ArmourySlot.Weapon, Named("Sword of Might")));

        Assert.Equal(1, Assert.Single(config.SelectedMagicItems).Modifier.StrengthBonus);
    }

    [Fact]
    public void Equip_RefusedOnALockedSlot()
    {
        var config = Character();

        Assert.False(Armoury.Equip(config, ArmourySlot.Arcane, Named("Power Stone")));
        Assert.False(Armoury.Equip(config, ArmourySlot.Banner, Named("War Banner")));

        Assert.Empty(config.SelectedMagicItems);
        Assert.Null(config.Loadout.SelectedBanner);
    }

    [Fact]
    public void Equip_RefusedForAnItemOfAnotherCategory()
    {
        var config = Character();

        Assert.False(Armoury.Equip(config, ArmourySlot.Weapon, Named("Enchanted Shield")));
        Assert.False(Armoury.Equip(config, ArmourySlot.Weapon, Named("War Banner")));
        Assert.Empty(config.SelectedMagicItems);
    }

    [Fact]
    public void Clear_RemovesTheSlotsItemOnly()
    {
        var config = Character();
        Armoury.Equip(config, ArmourySlot.Weapon, Named("Sword of Might"));
        Armoury.Equip(config, ArmourySlot.Armour, Named("Enchanted Shield"));

        Assert.True(Armoury.Clear(config, ArmourySlot.Weapon));
        Assert.False(Armoury.Clear(config, ArmourySlot.Weapon));

        Assert.Equal(["Enchanted Shield"], config.SelectedMagicItems.Select(i => i.Name));
        Assert.Equal(ArmourySlotStatus.Empty, Armoury.Slot(config, ArmourySlot.Weapon).Status);
    }

    [Fact]
    public void Clear_RemovesTheBanner()
    {
        var config = UnitWithStandard();
        Armoury.Equip(config, ArmourySlot.Banner, Named("War Banner"));

        Assert.True(Armoury.Clear(config, ArmourySlot.Banner));
        Assert.Null(config.Loadout.SelectedBanner);
        Assert.False(Armoury.Clear(config, ArmourySlot.Banner));
    }

    [Fact]
    public void Clear_WorksOnALockedSlot()
    {
        var config = Character();
        config.SelectedMagicItems.Add(new SelectedMagicItem
        {
            Name = "Power Stone", Category = MagicItemCategories.ArcaneItem, PointsCost = 25,
        });

        Assert.True(Armoury.Clear(config, ArmourySlot.Arcane));
        Assert.Empty(config.SelectedMagicItems);
    }

    // ─── Rune lists ──────────────────────────────────────────────

    [Fact]
    public void UsesRunePicker_TrueForAListWithAWeaponRune()
    {
        Assert.True(Armoury.UsesRunePicker([.. Items, Item("Rune of Fury", "25", MagicItemCategories.WeaponRune)]));
    }

    [Fact]
    public void UsesRunePicker_FalseForTheSixPrintedCategories()
    {
        Assert.Equal(6, Items.Select(i => i.Category).Distinct().Count());
        Assert.False(Armoury.UsesRunePicker(Items));
    }
}
