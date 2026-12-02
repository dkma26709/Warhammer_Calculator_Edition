using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;

namespace Warhammer.Tests;

/// <summary>
/// The slot rules of the Armoury window: one item per printed category, arcane items for
/// wizards only, the banner where the unit has a standard bearer with a banner allowance or is
/// a Battle Standard Bearer whose WAR note grants a magic standard.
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

    /// <summary>A character named <paramref name="name"/> with a magic item allowance of <paramref name="allowance"/> and <paramref name="extra"/> options.</summary>
    private static UnitConfiguration Character(int allowance = 50, string? magic = null, string name = "Captain", params UnitOption[] extra)
    {
        var options = new List<UnitOption> { new() { Type = "magic_items", PointsLimit = allowance } };
        options.AddRange(extra);
        var unit = TestHelpers.MakeUnit(name: name, troopType: "Infantry (Character)", options: options);
        return new UnitConfiguration(unit with { RawEntry = unit.RawEntry with { Magic = magic } });
    }

    private static UnitOption WizardUpgrade => new() { Type = "wizard_upgrade", Points = 35 };
    private static UnitOption BattleStandard => new() { Type = "battle_standard", Points = 25 };

    /// <summary>A character who may carry the Battle Standard and whose WAR note grants its BSB a magic standard with no points limit.</summary>
    private static UnitConfiguration StandardCarrier(int allowance = 50) =>
        new(Character(allowance, extra: BattleStandard).ResolvedUnit with { BattleStandardMagicStandard = true });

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

    private static readonly ArmourySlot[] ItemSlots =
        [ArmourySlot.Weapon, ArmourySlot.Armour, ArmourySlot.Talisman, ArmourySlot.Enchanted, ArmourySlot.Arcane];

    [Fact]
    public void Slots_OfAPlainCharacter_AreTheFiveItemSlots_WithoutTheBanner()
    {
        var config = Character(extra: BattleStandard);

        Assert.Equal(ItemSlots, Armoury.Slots(config).Select(s => s.Slot));
        Assert.All(ItemSlots, slot => Assert.True(Armoury.IsShown(config, slot)));
        Assert.False(Armoury.IsShown(config, ArmourySlot.Banner));
        Assert.False(Armoury.IsShown(Character(), ArmourySlot.Banner));
    }

    [Fact]
    public void Slots_OfTheBattleStandardBearer_ShowTheBannerLockedNotYet()
    {
        var config = Character(extra: BattleStandard);
        config.Loadout.IsBattleStandardBearer = true;

        Assert.True(Armoury.IsShown(config, ArmourySlot.Banner));
        Assert.Equal(ArmourySlots.All, Armoury.Slots(config).Select(s => s.Slot));
        Assert.Equal("The builder can't give the Battle Standard Bearer a magic standard yet.",
            Armoury.Slots(config).Last().LockReason);
    }

    [Fact]
    public void Slots_OfAUnitWithAStandardAllowance_ShowTheBanner_EvenWithoutTheStandardBearer()
    {
        var config = UnitWithStandard();
        Assert.True(Armoury.IsShown(config, ArmourySlot.Banner));
        Assert.Equal(ArmourySlots.All, Armoury.Slots(config).Select(s => s.Slot));

        config.HasStandardBearer = false;
        Assert.True(Armoury.IsShown(config, ArmourySlot.Banner));
    }

    [Fact]
    public void Slots_OfAPlainCharacterHoldingAStandard_ShowTheBannerWithTheStray()
    {
        var config = Character();
        config.SelectedMagicItems.Add(new SelectedMagicItem
        {
            Name = "War Banner", Category = MagicItemCategories.MagicStandard, PointsCost = 25,
        });

        Assert.True(Armoury.IsShown(config, ArmourySlot.Banner));
        var banner = Armoury.Slots(config).Last();
        Assert.Equal(ArmourySlot.Banner, banner.Slot);
        Assert.Equal("War Banner", banner.Item?.Name);
        Assert.Equal("This character can't carry a magic standard.", banner.LockReason);
    }

    [Fact]
    public void Slot_TheBanner_IsReportedEvenWhereItIsNotShown()
    {
        var config = Character();

        Assert.False(Armoury.IsShown(config, ArmourySlot.Banner));
        Assert.Equal(ArmourySlot.Banner, Armoury.Slot(config, ArmourySlot.Banner).Slot);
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
        var config = Character(magic: "A Lord of Change is a Level 2 Wizard who chooses spells from the Lore of Tzeentch.", name: "Lord of Change");

        Assert.False(config.IsWizardCapable);
        Assert.True(config.CanCarryArcaneItems);
        Assert.False(Armoury.Slot(config, ArmourySlot.Arcane).IsLocked);
    }

    /// <summary>A flat wizard_upgrade, as WAR prints each level: taken as choice 0 of option 1.</summary>
    private static UnitOption FlatWizardLevel => new()
    {
        Type = "wizard_upgrade", Upgrade = "Level 1 Wizard", Points = 35, Raw = "Level 1 Wizard +35 points",
    };

    [Theory]
    [InlineData("A von Carstein who is a Wizard uses one of the following Lores of Magic:")]
    [InlineData("A Daemon Prince that is a Wizard uses one of the following Lores of Magic:")]
    public void Arcane_ForAWizardUpgradeOnAModelWhoIsAWizard_OpensOnlyWhileALevelIsTaken(string magic)
    {
        var config = Character(magic: magic, name: "Count", extra: FlatWizardLevel);
        Assert.True(config.IsWizardCapable);
        Assert.False(config.CanCarryArcaneItems);
        Assert.True(Armoury.Slot(config, ArmourySlot.Arcane).IsLocked);

        config.SelectedUpgrades[1] = 0;
        Assert.True(config.CanCarryArcaneItems);
        Assert.False(Armoury.Slot(config, ArmourySlot.Arcane).IsLocked);

        config.SelectedUpgrades.Remove(1);
        Assert.False(config.CanCarryArcaneItems);
    }

    [Theory]
    [InlineData("Warlock Engineer", false)]
    [InlineData("Warlock Master", true)]
    public void Arcane_MagicLineStatingALevel_OpensOnlyTheModelItNames(string name, bool open)
    {
        var config = Character(magic: "A Warlock Master is a Level 3 Wizard who chooses spells from the Lore of Ruin.", name: name);

        Assert.Equal(open, config.CanCarryArcaneItems);
        Assert.Equal(!open, Armoury.Slot(config, ArmourySlot.Arcane).IsLocked);
    }

    [Fact]
    public void Arcane_MagicLineStatingALevel_AfterABulletListOfLores_IsRead()
    {
        var config = Character(magic: "• Beasts\n• Heavens\nA Skink Priest is a Level 1 Wizard.", name: "Skink Priest");

        Assert.True(config.CanCarryArcaneItems);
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
                : option.Choices != null ? option.Choices.Select(c => c.DisplayName).ToList()
                // A flat option (WAR's "Level 1 Wizard +35 points") is taken as choice 0.
                : option.SubOptions == null ? [$"{option.Upgrade} {option.Raw}"]
                : [];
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
    [InlineData(GameSystems.WapV2, "vampire-counts", "Blood Dragon Vampire")]
    [InlineData(GameSystems.WapV2, "vampire-counts", "Strigoi Vampire")]
    [InlineData(GameSystems.WapV2, "wood-elves", "Shadowdancer")]
    [InlineData(GameSystems.WapV3, "wood-elves", "Shadowdancer")]
    [InlineData(GameSystems.War, "vampire-counts", "Count")]
    [InlineData(GameSystems.War, "vampire-counts", "Scion")]
    [InlineData(GameSystems.War, "vampire-counts", "Lady")]
    [InlineData(GameSystems.War, "vampire-counts", "Courtesan")]
    [InlineData(GameSystems.War, "vampire-counts", "Lord")]
    [InlineData(GameSystems.War, "vampire-counts", "Kastellan")]
    [InlineData(GameSystems.War, "vampire-counts", "Ghoul King")]
    [InlineData(GameSystems.War, "vampire-counts", "Ghoul Prince")]
    [InlineData(GameSystems.War, "daemons-of-chaos", "DAEMON PRINCE")]
    [InlineData(GameSystems.War, "daemons-of-chaos", "EXALTED DAEMON")]
    [InlineData(GameSystems.War, "daemons-of-chaos", "POXBRINGER")]
    [InlineData(GameSystems.War, "daemons-of-chaos", "VICELEADER")]
    [InlineData(GameSystems.War, "warriors-of-chaos", "DAEMON PRINCE")]
    [InlineData(GameSystems.War, "chaos-dwarfs", "DAEMONSMITH")]
    [InlineData(GameSystems.War, "wood-elves", "SHADOWDANCER")]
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

    /// <summary>Innate wizards whose magic line is a bare list of lores and whose only option buys an additional level.</summary>
    [Theory]
    [InlineData(GameSystems.WapV3, "high-elves", "Arch Mage")]
    [InlineData(GameSystems.WapV3, "vampire-counts", "Master")]
    [InlineData(GameSystems.WapV3, "warriors-of-chaos", "Soulflayer")]
    public async Task Arcane_ShippedInnateWizardsWhoMayBuyAnotherLevel_AreOpenWithNothingTaken(string system, string faction, string name)
    {
        var config = await Shipped(system, faction, name);

        Assert.True(config.IsWizardCapable);
        Assert.False(Armoury.Slot(config, ArmourySlot.Arcane).IsLocked);
    }

    /// <summary>wap-v3 and WAR print the Warlock Master's line on the Engineer too; wap-v2 gives the Engineer its own.</summary>
    [Theory]
    [InlineData(GameSystems.WapV2, "Warlock Engineer", true)]
    [InlineData(GameSystems.WapV3, "Warlock Engineer", false)]
    [InlineData(GameSystems.War, "Warlock Engineer", false)]
    [InlineData(GameSystems.War, "Warlock Master", true)]
    public async Task Arcane_ShippedWarlocks_OpenOnlyWhereTheMagicLineNamesThem(string system, string name, bool open)
    {
        var config = await Shipped(system, "skaven", name);

        Assert.Equal(!open, Armoury.Slot(config, ArmourySlot.Arcane).IsLocked);
    }

    public static TheoryData<string, string> SystemFactions() => FactionDeserializationTests.SystemFactions();

    /// <summary>Characters whose magic line states another model's level, so they rightly never open.</summary>
    private static readonly HashSet<(string System, string Faction, string Name)> MagicLineOfAnotherModel =
    [
        // "A Warlock Master is a Level 3 Wizard": the line is the Master's, printed on the Engineer too.
        (GameSystems.WapV3, "skaven", "Warlock Engineer"),
        (GameSystems.War, "skaven", "Warlock Engineer"),
    ];

    /// <summary>
    /// A character with an allowance and a wizard_upgrade or a magic line is open, or opens on one
    /// pick; one that never opens is a wizard the rule misses, to be raised rather than special-cased,
    /// unless its magic line is another model's (<see cref="MagicLineOfAnotherModel"/>).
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
            if (!config.IsWizardCapable && string.IsNullOrWhiteSpace(unit.RawEntry.Magic)) continue;
            if (config.CanCarryArcaneItems || OpensOnOnePick(unit)) continue;
            if (!MagicLineOfAnotherModel.Contains((system, faction, unit.Name))) never.Add(unit.Name);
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
    public void Banner_OpenForABattleStandardBearerWhoseNoteGrantsAStandard()
    {
        var config = StandardCarrier();
        config.Loadout.IsBattleStandardBearer = true;

        var banner = Armoury.Slot(config, ArmourySlot.Banner);

        Assert.Null(banner.LockReason);
        Assert.Equal(ArmourySlotStatus.Empty, banner.Status);
        Assert.True(Armoury.IsShown(config, ArmourySlot.Banner));
    }

    [Fact]
    public void Banner_WhereTheNoteGrantsAStandard_StaysLockedOffTheBsb_AndWithoutTheNoteOnTheBsb()
    {
        Assert.Equal("Only the Battle Standard Bearer may carry a magic standard.",
            Armoury.Slot(StandardCarrier(), ArmourySlot.Banner).LockReason);

        var unflagged = Character(extra: BattleStandard);
        unflagged.Loadout.IsBattleStandardBearer = true;
        Assert.Equal("The builder can't give the Battle Standard Bearer a magic standard yet.",
            Armoury.Slot(unflagged, ArmourySlot.Banner).LockReason);
    }

    [Fact]
    public void Banner_WhereTheNoteGrantsAStandard_StaysLockedOnABsbWithoutTheBattleStandardOption()
    {
        // WAR prints the note on lords who share the page but may not carry the Battle Standard.
        var config = new UnitConfiguration(Character().ResolvedUnit with { BattleStandardMagicStandard = true });
        config.Loadout.IsBattleStandardBearer = true;

        Assert.Equal("The builder can't give the Battle Standard Bearer a magic standard yet.",
            Armoury.Slot(config, ArmourySlot.Banner).LockReason);
        Assert.False(Armoury.Equip(config, ArmourySlot.Banner, Named("War Banner")));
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
    public void Choices_ForTheBsbsStandard_HaveNoPointsLimit_EvenWithTheAllowanceSpent()
    {
        var config = StandardCarrier(allowance: 20);
        config.Loadout.IsBattleStandardBearer = true;
        Assert.True(Armoury.Equip(config, ArmourySlot.Weapon, Named("Sword of Might")));
        Assert.Equal(0, config.MagicItemAllowanceRemaining);

        var choices = Armoury.Choices(config, Items, ArmourySlot.Banner);

        Assert.Equal(["War Banner", "Banner of Might"], choices.Select(c => c.Entry.Name));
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
    public void Equip_CarriesTheGearTheItemCountsAs()
    {
        var config = Character(allowance: 100);
        var maul = Item("Black Maul", "30", MagicItemCategories.MagicWeapon) with { Description = "Great weapon. Crush." };
        var plate = Item("Plate of Fate", "30", MagicItemCategories.MagicArmour) with { Description = "Heavy armour. Fate." };

        Assert.True(Armoury.Equip(config, ArmourySlot.Weapon, maul));
        Assert.True(Armoury.Equip(config, ArmourySlot.Armour, plate));

        Assert.Equal(CloseCombatWeaponKey.GreatWeapon, config.MagicWeapon?.CountsAs);
        Assert.Equal(MagicArmourKind.HeavyArmour, config.MagicBodyArmour?.ArmourKind);
        Assert.Equal(CloseCombatWeaponKey.GreatWeapon, config.FightingWeapon);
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
    public void Equip_TheBsbsStandard_CostsPoints_ButNotTheMagicItemAllowance()
    {
        var config = StandardCarrier(allowance: 20);
        config.Loadout.IsBattleStandardBearer = true;
        Armoury.Equip(config, ArmourySlot.Weapon, Named("Sword of Might"));
        var spent = config.MagicItemAllowanceSpent;
        var total = config.TotalPointsCost;

        Assert.True(Armoury.Equip(config, ArmourySlot.Banner, Named("Banner of Might")));

        Assert.Equal("Banner of Might", config.Loadout.SelectedBanner?.Name);
        Assert.Equal(["Sword of Might"], config.SelectedMagicItems.Select(i => i.Name));
        Assert.Equal(spent, config.MagicItemAllowanceSpent);
        Assert.Equal(total + 50, config.TotalPointsCost);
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

    // ─── Profile ─────────────────────────────────────────────────

    /// <summary>Hold an item whose effect the user configured as <paramref name="modifier"/>.</summary>
    private static SelectedMagicItem HoldWith(UnitConfiguration config, string name, string category, double cost, UnitModifier modifier)
    {
        var item = new SelectedMagicItem { Name = name, Category = category, PointsCost = cost, Modifier = modifier };
        config.SelectedMagicItems.Add(item);
        return item;
    }

    [Fact]
    public void Profile_AddsTheBonusesOfTheAllowedItems_ToTheNineStats()
    {
        var config = Character(allowance: 100);
        HoldWith(config, "Sword of Might", MagicItemCategories.MagicWeapon, 20, new UnitModifier { StrengthBonus = 1, AttacksBonus = 1 });
        HoldWith(config, "Enchanted Shield", MagicItemCategories.MagicArmour, 10, new UnitModifier { ToughnessBonus = 1, StrengthBonus = 1 });
        HoldWith(config, "Ruby Ring", MagicItemCategories.EnchantedItem, 30, new UnitModifier { WeaponSkillBonus = 2, WoundsBonus = 1, InitiativeBonus = -1 });

        var profile = Armoury.Profile(config);

        // MakeUnit's model: M4 WS4 BS3 S3 T3 W1 I3 A1 Ld7.
        Assert.Equal(["M", "WS", "BS", "S", "T", "W", "I", "A", "Ld"], profile.Select(s => s.Key));
        Assert.Equal([0, 2, 0, 2, 1, 1, -1, 1, 0], profile.Select(s => s.Delta));
        Assert.Equal<int?>([4, 6, 3, 5, 4, 2, 2, 2, 7], profile.Select(s => s.Value));
    }

    [Fact]
    public void Profile_LeavesOutExtras_ItemsInALockedSlot_AndAStandardTakenAsAnItem()
    {
        var config = Character(allowance: 200);
        HoldWith(config, "Sword of Might", MagicItemCategories.MagicWeapon, 20, new UnitModifier { StrengthBonus = 1 });
        HoldWith(config, "Biting Blade", MagicItemCategories.MagicWeapon, 10, new UnitModifier { StrengthBonus = 2, AttacksBonus = 1 });
        HoldWith(config, "Power Stone", MagicItemCategories.ArcaneItem, 25, new UnitModifier { WeaponSkillBonus = 1 });
        HoldWith(config, "War Banner", MagicItemCategories.MagicStandard, 25, new UnitModifier { ToughnessBonus = 1 });

        var deltas = Armoury.Profile(config).ToDictionary(s => s.Key, s => s.Delta);

        Assert.Equal(1, deltas["S"]);
        Assert.All(deltas.Where(d => d.Key != "S"), d => Assert.Equal(0, d.Value));
    }

    [Fact]
    public void Profile_LeavesOutTheSelectedBanner()
    {
        var config = UnitWithStandard();
        config.Loadout.SelectedBanner = new SelectedMagicItem
        {
            Name = "War Banner", Category = MagicItemCategories.MagicStandard, PointsCost = 25,
            Modifier = new UnitModifier { StrengthBonus = 1 },
        };

        Assert.All(Armoury.Profile(config), s => Assert.Equal(0, s.Delta));
    }

    [Fact]
    public void Profile_KeepsAStatTheBookLeavesBlank_Null()
    {
        var unit = TestHelpers.MakeUnit(name: "Captain", troopType: "Infantry (Character)",
            options: [new() { Type = "magic_items", PointsLimit = 50 }]);
        var config = new UnitConfiguration(unit with { BaseModel = unit.BaseModel with { Stats = unit.BaseModel.Stats with { A = null } } });
        HoldWith(config, "Sword of Might", MagicItemCategories.MagicWeapon, 20, new UnitModifier { AttacksBonus = 1 });

        var attacks = Armoury.Profile(config).Single(s => s.Key == "A");

        Assert.Null(attacks.Value);
        Assert.Equal(1, attacks.Delta);
    }

    // ─── Wording ─────────────────────────────────────────────────

    [Fact]
    public void EffectText_IsNull_WhenNothingIsSet()
    {
        Assert.Null(Armoury.EffectText(new UnitModifier { AttacksBonus = 0 }));
    }

    [Fact]
    public void EffectText_JoinsEveryPartSet_WithATrueMinus()
    {
        var modifier = new UnitModifier
        {
            WeaponSkillBonus = 1, StrengthBonus = 2, InitiativeBonus = -1, AttacksBonus = 0,
            ArmourSaveBonus = 1, ToHitModifier = -1, FixedToWound = 4,
            RerollFailedToHit = true, RuleOverrides = ParsedSpecialRules.Parse("Hatred"),
        };

        Assert.Equal("+1 WS · +2 S · −1 I · +1 armour save · −1 to hit · wounds on 4+ · re-roll failed hits · special rules",
            Armoury.EffectText(modifier));
    }

    [Fact]
    public void OverText_ForTheBanner_NamesTheStandardAllowance()
    {
        var choice = Armoury.Choices(UnitWithStandard(), Items, ArmourySlot.Banner)[0];

        Assert.Equal("Over the 50 pts standard allowance", Armoury.OverText(UnitWithStandard(), ArmourySlot.Banner, choice));
        Assert.Equal("Over the standard allowance", Armoury.OverText(Character(), ArmourySlot.Banner, choice));
    }

    [Fact]
    public void OverText_ForAnItem_CountsWhatTheSlotHoldsAsFreed()
    {
        // 50 allowance, 25 in the weapon slot and 20 elsewhere: 5 left, 30 once the weapon is given back.
        var config = Character(allowance: 50);
        Hold(config, "Sword of Battle", MagicItemCategories.MagicWeapon, 25);
        Hold(config, "Talisman of Protection", MagicItemCategories.Talisman, 20);
        var choice = Assert.Single(Armoury.Choices(config, [Item("Ogre Blade", "40", MagicItemCategories.MagicWeapon)], ArmourySlot.Weapon));
        Assert.False(choice.IsAffordable);

        Assert.Equal("Needs 10 more pts than you have left", Armoury.OverText(config, ArmourySlot.Weapon, choice));
    }

    [Theory]
    [InlineData(2.5, "2.5")]
    [InlineData(3, "3")]
    public void Points_PrintsAtMostOneDecimal(double points, string expected)
    {
        Assert.Equal(expected, Armoury.Points(points));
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

    // ─── Who opens the window ────────────────────────────────────

    [Fact]
    public void UsesWindow_TrueForACharacterWithAnAllowance()
    {
        Assert.True(Armoury.UsesWindow(Character(), Items));
    }

    [Fact]
    public void UsesWindow_FalseWithoutAMagicItemAllowance()
    {
        Assert.False(Armoury.UsesWindow(UnitWithStandard(), Items));
    }

    [Fact]
    public void UsesWindow_FalseWhenTheArmyHasNoItems()
    {
        Assert.False(Armoury.UsesWindow(Character(), []));
    }

    [Fact]
    public void UsesWindow_FalseForARuneList()
    {
        Assert.False(Armoury.UsesWindow(Character(), [.. Items, Item("Rune of Fury", "25", MagicItemCategories.WeaponRune)]));
    }
}
