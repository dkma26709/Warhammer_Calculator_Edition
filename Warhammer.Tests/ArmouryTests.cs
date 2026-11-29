using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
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
    public void Arcane_OpenForAnInnateWizardWhoseMagicLineStatesALevel()
    {
        var config = Character(magic: "A Lord of Change is a Level 2 Wizard who chooses spells from the Lore of Tzeentch.");

        Assert.False(config.IsWizardCapable);
        Assert.True(config.CanCarryArcaneItems);
        Assert.False(Armoury.Slot(config, ArmourySlot.Arcane).IsLocked);
    }

    [Theory]
    [InlineData("A Daemon Prince who is a Wizard chooses spells from one of the following Lores of Magic:")]
    [InlineData("A Poxbringer who is a Wizard who chooses spells from the Lore of Nurgle.")]
    [InlineData("A von Carstein Vampire who is a Wizard chooses spells from one of the following Lores of Magic:")]
    [InlineData("• Death\n• Necromancy\n• Shadow")]
    public void Arcane_LockedForAMagicLineThatStatesNoLevel(string magic)
    {
        var config = Character(magic: magic);

        Assert.False(config.CanCarryArcaneItems);
        Assert.Equal("Only a Wizard may carry an arcane item.", Armoury.Slot(config, ArmourySlot.Arcane).LockReason);
    }

    /// <summary>The Daemon Prince's "May be upgraded to one of the following": one sub-option per level.</summary>
    private static UnitOption WizardLevels => new()
    {
        Type = "upgrade",
        Upgrade = "one of the following:",
        Raw = "May be upgraded to one of the following:",
        SubOptions =
        [
            new() { Type = "equipment", Action = "add", Choices = [new() { Name = ["Level 1 Wizard"], Points = 35 }], Raw = "Level 1 Wizard +35 points" },
            new() { Type = "equipment", Action = "add", Choices = [new() { Name = ["Level 2 Wizard"], Points = 70 }], Raw = "Level 2 Wizard +70 points" },
        ],
    };

    [Fact]
    public void Arcane_OpensWhenAWizardLevelSubOptionIsTaken()
    {
        var config = Character(magic: "A Daemon Prince who is a Wizard chooses spells from the Lore of Chaos.", extra: WizardLevels);
        Assert.False(config.CanCarryArcaneItems);

        config.SelectedUpgrades[1] = 1;
        Assert.True(config.CanCarryArcaneItems);
        Assert.False(Armoury.Slot(config, ArmourySlot.Arcane).IsLocked);

        config.SelectedUpgrades.Remove(1);
        Assert.False(config.CanCarryArcaneItems);
    }

    [Theory]
    [InlineData("Upgrade to a Level 1 Wizard")]
    [InlineData("up to four Wizard Levels (except Daemon Princes of Khorne)")]
    public void Arcane_OpensWhenAWizardLevelChoiceIsTaken(string choice)
    {
        var levels = new UnitOption
        {
            Type = "equipment",
            Action = "choose",
            Choices = [new() { Name = ["great weapon"], Points = 9 }, new() { Name = [choice], Points = 35 }],
            Raw = "May choose one of the following:",
        };
        var config = Character(extra: levels);

        config.SelectedUpgrades[1] = 0;
        Assert.False(config.CanCarryArcaneItems);

        config.SelectedUpgrades[1] = 1;
        Assert.True(config.CanCarryArcaneItems);
    }

    // ─── Arcane slot against the shipped data ────────────────────

    private static async Task<UnitConfiguration> Shipped(string system, string faction, string name)
    {
        Assert.True(FactionKeyExtensions.TryFromJsonKey(faction, out var key));
        var units = await TestHelpers.RepoFor(system).GetUnitsAsync(key);
        return new UnitConfiguration(units.Single(u => u.Name == name));
    }

    /// <summary>Take the first option, sub-option or choice whose wording names a Wizard, as the options editor stores it.</summary>
    private static void TakeWizardLevel(UnitConfiguration config)
    {
        var options = config.UnitEntry.Options ?? [];
        for (int i = 0; i < options.Count; i++)
        {
            var option = options[i];
            var picks = option.IsType(OptionType.Upgrade) && option.SubOptions != null
                ? option.SubOptions.Select(s => s.Raw ?? s.Upgrade ?? "").ToList()
                : (option.Choices ?? []).Select(c => c.DisplayName).ToList();
            var pick = picks.FindIndex(t => t.Contains("Wizard", StringComparison.OrdinalIgnoreCase));
            if (pick < 0) continue;
            config.SelectedUpgrades[i] = pick;
            return;
        }
        Assert.Fail($"{config.ResolvedUnit.Name} offers no wizard level");
    }

    [Theory]
    [InlineData(GameSystems.WapV2, "warriors-of-chaos", "Daemon Prince")]
    [InlineData(GameSystems.WapV2, "daemons-of-chaos", "Daemon Prince")]
    [InlineData(GameSystems.WapV2, "daemons-of-chaos", "Exalted Daemon")]
    [InlineData(GameSystems.WapV2, "daemons-of-chaos", "Poxbringer")]
    [InlineData(GameSystems.WapV2, "daemons-of-chaos", "Viceleader")]
    [InlineData(GameSystems.WapV2, "vampire-counts", "Lahmian Vampire")]
    [InlineData(GameSystems.WapV2, "vampire-counts", "Von Carstein Vampire")]
    [InlineData(GameSystems.WapV3, "warriors-of-chaos", "Daemon Prince")]
    [InlineData(GameSystems.WapV3, "daemons-of-chaos", "Daemon Prince")]
    [InlineData(GameSystems.WapV3, "daemons-of-chaos", "Exalted Daemon")]
    [InlineData(GameSystems.WapV3, "daemons-of-chaos", "Poxbringer")]
    [InlineData(GameSystems.WapV3, "daemons-of-chaos", "Viceleader")]
    [InlineData(GameSystems.WapV3, "vampire-counts", "Count")]
    [InlineData(GameSystems.WapV3, "vampire-counts", "Scion")]
    [InlineData(GameSystems.WapV3, "vampire-counts", "Lady")]
    [InlineData(GameSystems.WapV3, "vampire-counts", "Courtesan")]
    [InlineData(GameSystems.WapV3, "vampire-counts", "Lord")]
    [InlineData(GameSystems.WapV3, "vampire-counts", "Kastellan")]
    [InlineData(GameSystems.WapV3, "vampire-counts", "Ghoul King")]
    [InlineData(GameSystems.WapV3, "vampire-counts", "Ghoul Prince")]
    public async Task Arcane_ShippedModelsWhoAreWizardsOnlyByBuyingALevel_OpenWhenTheyBuyOne(string system, string faction, string name)
    {
        var config = await Shipped(system, faction, name);
        Assert.True(Armoury.Slot(config, ArmourySlot.Arcane).IsLocked, $"{name} is open with no level taken");

        TakeWizardLevel(config);

        Assert.False(Armoury.Slot(config, ArmourySlot.Arcane).IsLocked, $"{name} stays locked with a level taken");
    }

    [Theory]
    [InlineData(GameSystems.WapV2, "lizardmen", "Slann Mage-priest")]
    [InlineData(GameSystems.WapV3, "lizardmen", "Slann Mage-priest")]
    [InlineData(GameSystems.War, "lizardmen", "SLANN MAGE-PRIEST")]
    [InlineData(GameSystems.WapV2, "daemons-of-chaos", "Lord of Change")]
    [InlineData(GameSystems.WapV3, "daemons-of-chaos", "Lord of Change")]
    [InlineData(GameSystems.WapV2, "skaven", "Grey Seer")]
    [InlineData(GameSystems.War, "skaven", "GREY SEER")]
    [InlineData(GameSystems.WapV2, "vampire-counts", "Liche Lord")]
    [InlineData(GameSystems.War, "vampire-counts", "LICHE LORD")]
    [InlineData(GameSystems.WapV2, "lizardmen", "Skink High Priest")]
    [InlineData(GameSystems.WapV2, "wood-elves", "Warsong Revenant")]
    [InlineData(GameSystems.WapV2, "high-elves", "Loremaster of Hoeth")]
    [InlineData(GameSystems.War, "high-elves", "LOREMASTERS OF HOETH")]
    [InlineData(GameSystems.WapV3, "lizardmen", "High Priest")]
    [InlineData(GameSystems.WapV3, "lizardmen", "Priest")]
    public async Task Arcane_ShippedInnateWizards_AreOpen(string system, string faction, string name)
    {
        var config = await Shipped(system, faction, name);

        Assert.False(config.IsWizardCapable);
        Assert.False(Armoury.Slot(config, ArmourySlot.Arcane).IsLocked);
    }

    public static TheoryData<string, string> SystemFactions() => FactionDeserializationTests.SystemFactions();

    /// <summary>
    /// A character with an allowance and a wizard_upgrade or a magic line is open, or opens on one
    /// pick; one that never opens is a wizard the rule misses, to be raised rather than special-cased.
    /// </summary>
    [Theory]
    [MemberData(nameof(SystemFactions))]
    public async Task Arcane_EveryShippedCharacterThatCanBeAWizard_IsOpenOrOpensOnOnePick(string system, string faction)
    {
        Assert.True(FactionKeyExtensions.TryFromJsonKey(faction, out var key));
        var never = new List<string>();

        foreach (var unit in await TestHelpers.RepoFor(system).GetUnitsAsync(key))
        {
            if (!unit.Category.IsCharacterCategory() || unit.MagicItemAllowance is null) continue;
            var config = new UnitConfiguration(unit);
            if (config.IsWizardCapable)
            {
                Assert.True(config.CanCarryArcaneItems, $"{unit.Name} has a wizard_upgrade but is locked");
                continue;
            }
            if (string.IsNullOrWhiteSpace(unit.RawEntry.Magic) || config.CanCarryArcaneItems) continue;
            if (!OpensOnOnePick(unit)) never.Add(unit.Name);
        }

        Assert.True(never.Count == 0, $"{system}/{faction}: never open: {string.Join(", ", never)}");
    }

    /// <summary>Whether taking a single option, sub-option or choice opens the arcane slot.</summary>
    private static bool OpensOnOnePick(Unit unit)
    {
        var options = unit.RawEntry.Options ?? [];
        for (int i = 0; i < options.Count; i++)
        {
            int picks = Math.Max(1, options[i].SubOptions?.Count ?? options[i].Choices?.Count ?? 1);
            for (int pick = 0; pick < picks; pick++)
            {
                var config = new UnitConfiguration(unit);
                config.SelectedUpgrades[i] = pick;
                if (config.CanCarryArcaneItems) return true;
            }
        }
        return false;
    }

    [Fact]
    public void Arcane_OpensWhenAFlatWizardUpgradeIsTaken()
    {
        var config = Character(extra: new UnitOption { Type = "upgrade", Upgrade = "Level 1 Wizard", Points = 35, Raw = "May be upgraded to a Level 1 Wizard +35 points" });
        Assert.False(config.CanCarryArcaneItems);

        config.SelectedUpgrades[1] = 0;
        Assert.True(config.CanCarryArcaneItems);
    }

    [Fact]
    public void Arcane_OpenWithNothingTaken_WhenTheLowestLevelOfferedIsAboveOne()
    {
        // "A Skink Priest may be upgraded to Level 2 Wizard": the Priest is already Level 1.
        var priest = new UnitOption
        {
            Type = "equipment",
            Action = "add",
            Choices = [new() { Name = ["Skink Priest may be upgraded to Level 2 Wizard"], Points = 35 }],
            Raw = "A Skink Priest may be upgraded to Level 2 Wizard +35 points",
        };

        Assert.True(Character(magic: "• Beasts\n• Heavens", extra: priest).CanCarryArcaneItems);
    }

    [Fact]
    public void Arcane_LockedWithNothingTaken_WhenAnyOptionOffersLevelOne()
    {
        var higher = new UnitOption
        {
            Type = "equipment",
            Action = "add",
            Choices = [new() { Name = ["Level 3 Wizard"], Points = 105 }],
            Raw = "Level 3 Wizard +105 points",
        };

        Assert.False(Character(extra: [WizardLevels, higher]).CanCarryArcaneItems);
        Assert.False(Character(extra: new UnitOption
        {
            Type = "equipment",
            Action = "add",
            Choices = [new() { Name = ["up to four Wizard Levels"], Points = 35 }],
            Raw = "May take up to four Wizard Levels +35 points/level",
        }).CanCarryArcaneItems);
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

        Assert.Equal("Take the Standard Bearer to carry a magic standard.",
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

    // ─── Lists saved by the old pickers ──────────────────────────

    /// <summary>Add an item straight to the unit, as a list saved by the old pickers holds it.</summary>
    private static SelectedMagicItem Hold(UnitConfiguration config, string name, string category, double cost)
    {
        var item = new SelectedMagicItem { Name = name, Category = category, PointsCost = cost };
        config.SelectedMagicItems.Add(item);
        return item;
    }

    [Fact]
    public void Slot_ReportsFurtherItemsOfItsCategoryAsExtras_InListOrder()
    {
        var config = Character(allowance: 100);
        var might = Hold(config, "Sword of Might", MagicItemCategories.MagicWeapon, 20);
        Hold(config, "Enchanted Shield", MagicItemCategories.MagicArmour, 10);
        var biting = Hold(config, "Biting Blade", MagicItemCategories.MagicWeapon, 10);
        var battle = Hold(config, "Sword of Battle", MagicItemCategories.MagicWeapon, 25);

        var weapon = Armoury.Slot(config, ArmourySlot.Weapon);

        Assert.Same(might, weapon.Item);
        Assert.Equal([biting, battle], weapon.Extras);
        Assert.Empty(Armoury.Slot(config, ArmourySlot.Armour).Extras);
        Assert.Empty(Armoury.Slot(config, ArmourySlot.Talisman).Extras);
    }

    [Fact]
    public void NotAllowedReason_IsNull_ForTheSlotsOneItem()
    {
        var config = Character();
        var might = Hold(config, "Sword of Might", MagicItemCategories.MagicWeapon, 20);

        Assert.Null(Armoury.NotAllowedReason(config, Armoury.Slot(config, ArmourySlot.Weapon), might));
    }

    [Fact]
    public void NotAllowedReason_ForAnExtra_SaysOnePerModel()
    {
        var config = Character(allowance: 100);
        Hold(config, "Sword of Might", MagicItemCategories.MagicWeapon, 20);
        var biting = Hold(config, "Biting Blade", MagicItemCategories.MagicWeapon, 10);

        Assert.Equal("Only one magic weapon per model.",
            Armoury.NotAllowedReason(config, Armoury.Slot(config, ArmourySlot.Weapon), biting));
    }

    [Fact]
    public void NotAllowedReason_InALockedSlot_IsTheLockReason()
    {
        var config = Character();
        var scroll = Hold(config, "Dispel Scroll", MagicItemCategories.ArcaneItem, 25);

        Assert.Equal("Only a Wizard may carry an arcane item.",
            Armoury.NotAllowedReason(config, Armoury.Slot(config, ArmourySlot.Arcane), scroll));
    }

    [Fact]
    public void NotAllowedReason_ForAStandardTakenAsAnItem_EvenWhereTheBannerIsOpen()
    {
        var config = UnitWithStandard();
        var stray = Hold(config, "War Banner", MagicItemCategories.MagicStandard, 25);
        var banner = new SelectedMagicItem { Name = "Banner of Might", Category = MagicItemCategories.MagicStandard, PointsCost = 50 };
        config.Loadout.SelectedBanner = banner;
        var state = Armoury.Slot(config, ArmourySlot.Banner);

        Assert.Null(Armoury.NotAllowedReason(config, state, banner));
        Assert.Equal("A magic standard is taken in the banner slot, not as a magic item.",
            Armoury.NotAllowedReason(config, state, stray));
    }

    [Fact]
    public void Banner_ReportsStandardsTakenAsItems_AfterTheSelectedBanner()
    {
        var config = UnitWithStandard();
        var stray = Hold(config, "War Banner", MagicItemCategories.MagicStandard, 25);
        var second = Hold(config, "Banner of Might", MagicItemCategories.MagicStandard, 50);

        var strays = Armoury.Slot(config, ArmourySlot.Banner);
        Assert.Same(stray, strays.Item);
        Assert.Equal([second], strays.Extras);

        var banner = new SelectedMagicItem { Name = "Banner of Might", Category = MagicItemCategories.MagicStandard, PointsCost = 50 };
        config.Loadout.SelectedBanner = banner;

        var withBanner = Armoury.Slot(config, ArmourySlot.Banner);
        Assert.Same(banner, withBanner.Item);
        Assert.Equal([stray, second], withBanner.Extras);
        Assert.Empty(Armoury.Slot(config, ArmourySlot.Weapon).Extras);
    }

    [Fact]
    public void Clear_RemovesTheItemAndEveryExtra()
    {
        var config = Character(allowance: 100);
        Hold(config, "Sword of Might", MagicItemCategories.MagicWeapon, 20);
        Hold(config, "Biting Blade", MagicItemCategories.MagicWeapon, 10);
        Hold(config, "Enchanted Shield", MagicItemCategories.MagicArmour, 10);

        Assert.True(Armoury.Clear(config, ArmourySlot.Weapon));

        Assert.Equal(["Enchanted Shield"], config.SelectedMagicItems.Select(i => i.Name));
        Assert.Empty(Armoury.Slot(config, ArmourySlot.Weapon).Extras);
    }

    [Fact]
    public void Clear_TheBanner_RemovesTheBannerAndEveryStrayStandard()
    {
        var config = UnitWithStandard();
        Armoury.Equip(config, ArmourySlot.Banner, Named("War Banner"));
        Hold(config, "Banner of Might", MagicItemCategories.MagicStandard, 50);
        Hold(config, "Sword of Might", MagicItemCategories.MagicWeapon, 20);

        Assert.True(Armoury.Clear(config, ArmourySlot.Banner));

        Assert.Null(config.Loadout.SelectedBanner);
        Assert.Equal(["Sword of Might"], config.SelectedMagicItems.Select(i => i.Name));
        Assert.Equal(ArmourySlotStatus.Empty, Armoury.Slot(config, ArmourySlot.Banner).Status);
    }

    [Fact]
    public void Clear_TheBanner_IsTrueWhenItHeldOnlyAStray()
    {
        var config = Character();
        Hold(config, "War Banner", MagicItemCategories.MagicStandard, 25);

        Assert.True(Armoury.Clear(config, ArmourySlot.Banner));
        Assert.Empty(config.SelectedMagicItems);
        Assert.False(Armoury.Clear(config, ArmourySlot.Banner));
    }

    [Fact]
    public void Remove_TakesOffThatInstanceOnly_EvenBesideAnEqualCopy()
    {
        var config = Character(allowance: 100);
        var first = Hold(config, "Sword of Might", MagicItemCategories.MagicWeapon, 20);
        var copy = Hold(config, "Sword of Might", MagicItemCategories.MagicWeapon, 20);
        Assert.Equal(first, copy);

        Assert.True(Armoury.Remove(config, copy));

        Assert.Same(first, Assert.Single(config.SelectedMagicItems));
        Assert.False(Armoury.Remove(config, copy));
        Assert.False(Armoury.Remove(config, first with { }));
    }

    [Fact]
    public void Remove_TakesOffTheSelectedBanner()
    {
        var config = UnitWithStandard();
        Armoury.Equip(config, ArmourySlot.Banner, Named("War Banner"));
        var stray = Hold(config, "War Banner", MagicItemCategories.MagicStandard, 25);

        Assert.True(Armoury.Remove(config, config.Loadout.SelectedBanner!));

        Assert.Null(config.Loadout.SelectedBanner);
        Assert.Same(stray, Armoury.Slot(config, ArmourySlot.Banner).Item);
        Assert.True(Armoury.Remove(config, stray));
        Assert.Empty(config.SelectedMagicItems);
    }

    [Fact]
    public void Equip_ReplacesTheItemAndEveryExtra()
    {
        var config = Character(allowance: 100);
        Hold(config, "Sword of Might", MagicItemCategories.MagicWeapon, 20);
        Hold(config, "Enchanted Shield", MagicItemCategories.MagicArmour, 10);
        Hold(config, "Biting Blade", MagicItemCategories.MagicWeapon, 10);

        Assert.True(Armoury.Equip(config, ArmourySlot.Weapon, Named("Sword of Battle")));

        Assert.Equal(["Enchanted Shield", "Sword of Battle"], config.SelectedMagicItems.Select(i => i.Name));
        Assert.Empty(Armoury.Slot(config, ArmourySlot.Weapon).Extras);
    }

    [Fact]
    public void Equip_TheItemAlreadyInTheSlot_KeepsItsModifier_AndDropsTheExtras()
    {
        var config = Character(allowance: 100);
        var might = Hold(config, "Sword of Might", MagicItemCategories.MagicWeapon, 20) with { Modifier = new UnitModifier { StrengthBonus = 1 } };
        config.SelectedMagicItems[0] = might;
        Hold(config, "Biting Blade", MagicItemCategories.MagicWeapon, 10);

        Assert.True(Armoury.Equip(config, ArmourySlot.Weapon, Named("Sword of Might")));

        Assert.Same(might, Assert.Single(config.SelectedMagicItems));
    }

    [Fact]
    public void Equip_TheBanner_RemovesStrayStandards()
    {
        var config = UnitWithStandard();
        Hold(config, "Banner of Might", MagicItemCategories.MagicStandard, 50);
        Hold(config, "Sword of Might", MagicItemCategories.MagicWeapon, 20);

        Assert.True(Armoury.Equip(config, ArmourySlot.Banner, Named("War Banner")));

        Assert.Equal("War Banner", config.Loadout.SelectedBanner?.Name);
        Assert.Equal(["Sword of Might"], config.SelectedMagicItems.Select(i => i.Name));
        Assert.Empty(Armoury.Slot(config, ArmourySlot.Banner).Extras);
    }

    [Fact]
    public void Equip_TheBanner_SameAsAStray_MovesItIntoTheBannerWithItsModifier()
    {
        var config = UnitWithStandard();
        var stray = Hold(config, "War Banner", MagicItemCategories.MagicStandard, 25) with { Modifier = new UnitModifier { StrengthBonus = 1 } };
        config.SelectedMagicItems[0] = stray;

        Assert.True(Armoury.Equip(config, ArmourySlot.Banner, Named("War Banner")));

        Assert.Same(stray, config.Loadout.SelectedBanner);
        Assert.Empty(config.SelectedMagicItems);
    }

    [Fact]
    public void Affordability_CreditsTheItemAndEveryExtra()
    {
        // 50 allowance: Biting Blade 10 + Sword of Might 20 + Talisman 15 leaves 5.
        var config = Character(allowance: 50);
        Hold(config, "Biting Blade", MagicItemCategories.MagicWeapon, 10);
        Hold(config, "Sword of Might", MagicItemCategories.MagicWeapon, 20);
        Hold(config, "Talisman of Protection", MagicItemCategories.Talisman, 15);
        Assert.Equal(5, config.MagicItemAllowanceRemaining);

        // 25 fits only with both weapons given back: 5 + 10 + 20.
        Assert.True(Armoury.Choices(config, Items, ArmourySlot.Weapon).Single(c => c.Entry.Name == "Sword of Battle").IsAffordable);
        Assert.True(Armoury.Equip(config, ArmourySlot.Weapon, Named("Sword of Battle")));

        Assert.Equal(["Talisman of Protection", "Sword of Battle"], config.SelectedMagicItems.Select(i => i.Name));
        Assert.Equal(10, config.MagicItemAllowanceRemaining);
    }

    [Fact]
    public void Cost_OfACumulativeItem_LeavesOutEveryCopyTheSlotHolds()
    {
        var config = Character(allowance: 100);
        Hold(config, "Blade of Ages", MagicItemCategories.MagicWeapon, 10);
        Hold(config, "Blade of Ages", MagicItemCategories.MagicWeapon, 20);

        var choice = Assert.Single(Armoury.Choices(config, [Item("Blade of Ages", "10/20", MagicItemCategories.MagicWeapon)], ArmourySlot.Weapon));

        Assert.Equal(10, choice.Cost);
    }

    // ─── One name, two prices (Warriors of Chaos: Berserker Sword at 10 and 30) ─

    private static readonly MagicItemEntry CommonBerserker = Item("Berserker Sword", "10", MagicItemCategories.MagicWeapon);
    private static readonly MagicItemEntry FactionBerserker = Item("Berserker Sword", "30", MagicItemCategories.MagicWeapon);

    [Fact]
    public void Choices_MarkOnlyTheSameNamedEntryAtTheHeldPriceAsEquipped()
    {
        var config = Character(allowance: 50);
        Assert.True(Armoury.Equip(config, ArmourySlot.Weapon, FactionBerserker));

        var choices = Armoury.Choices(config, [CommonBerserker, FactionBerserker], ArmourySlot.Weapon);

        Assert.Equal([false, true], choices.Select(c => c.IsEquipped));
        Assert.Equal([10.0, 30], choices.Select(c => c.Cost));
    }

    [Fact]
    public void Equip_ASameNamedEntryAtAnotherPrice_ReplacesTheItem()
    {
        var config = Character(allowance: 50);
        Armoury.Equip(config, ArmourySlot.Weapon, FactionBerserker);
        config.SelectedMagicItems[0] = config.SelectedMagicItems[0] with { Modifier = new UnitModifier { StrengthBonus = 1 } };

        Assert.True(Armoury.Equip(config, ArmourySlot.Weapon, CommonBerserker));

        var weapon = Assert.Single(config.SelectedMagicItems);
        Assert.Equal(("Berserker Sword", 10.0), (weapon.Name, weapon.PointsCost));
        Assert.Null(weapon.Modifier.StrengthBonus);
        Assert.Equal(40, config.MagicItemAllowanceRemaining);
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
