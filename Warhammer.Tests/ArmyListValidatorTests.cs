using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;

namespace Warhammer.Tests;

public class ArmyListValidatorTests
{
    private static readonly ArmyListValidatorInvoker V = new();

    // ─── Helpers ────────────────────────────────────────────────────

    private static UnitConfiguration MakeEntry(
        string name,
        UnitCategory category,
        double pointsPerModel,
        int count = 1,
        string? notes = null)
    {
        var unit = TestHelpers.MakeUnit(name: name, points: pointsPerModel);
        unit = unit with
        {
            Category = category,
            RawEntry = unit.RawEntry with
            {
                Category = category.ToJsonKey(),
                Notes = notes,
            },
        };
        return new UnitConfiguration(unit) { ModelCount = count };
    }

    private static ArmyList MakeList(int target, params UnitConfiguration[] units) => new()
    {
        Faction = FactionKey.Dwarfs,
        PointsTarget = target,
        Units = units.ToList(),
    };

    // ─── Happy path ─────────────────────────────────────────────────

    [Fact]
    public void ValidList_ReturnsNoIssues()
    {
        var lord = MakeEntry("Lord", UnitCategory.Lords, 200, 1);
        lord.Loadout.IsGeneral = true;
        var list = MakeList(2000,
            lord,                                                    // 200 (10%)
            MakeEntry("Warriors", UnitCategory.Core, 10, 50),       // 500 (25%)
            MakeEntry("Ironbreakers", UnitCategory.Special, 15, 20) // 300 (15%)
        );

        var issues = V.Validate(list);

        Assert.Empty(issues);
    }

    [Fact]
    public void NoGeneralDesignated_WithCharacter_WarnsNotErrors()
    {
        var list = MakeList(2000,
            MakeEntry("Lord", UnitCategory.Lords, 200, 1),
            MakeEntry("Warriors", UnitCategory.Core, 10, 60));

        var issues = V.Validate(list);

        var general = Assert.Single(issues, i => i.Code == "NO_GENERAL_DESIGNATED");
        Assert.Equal(ValidationSeverity.Warning, general.Severity);
        Assert.DoesNotContain(issues, i => i.Code == "NO_GENERAL");
    }

    [Fact]
    public void MultipleGenerals_FlagsError()
    {
        var lord = MakeEntry("Lord", UnitCategory.Lords, 200, 1);
        lord.Loadout.IsGeneral = true;
        var thane = MakeEntry("Thane", UnitCategory.Heroes, 100, 1);
        thane.Loadout.IsGeneral = true;
        var list = MakeList(2000, lord, thane, MakeEntry("Warriors", UnitCategory.Core, 10, 60));

        var codes = V.Validate(list).Select(i => i.Code).ToList();

        Assert.Contains("MULTIPLE_GENERALS", codes);
    }

    [Fact]
    public void MultipleBsb_FlagsError()
    {
        var lord = MakeEntry("Lord", UnitCategory.Lords, 200, 1);
        lord.Loadout.IsGeneral = true;
        lord.Loadout.IsBattleStandardBearer = true;
        var thane = MakeEntry("Thane", UnitCategory.Heroes, 100, 1);
        thane.Loadout.IsBattleStandardBearer = true;
        var list = MakeList(2000, lord, thane, MakeEntry("Warriors", UnitCategory.Core, 10, 60));

        var codes = V.Validate(list).Select(i => i.Code).ToList();

        Assert.Contains("MULTIPLE_BSB", codes);
    }

    // ─── Invalid target ─────────────────────────────────────────────

    [Fact]
    public void ZeroPointsTarget_ReturnsOnlyInvalidTargetIssue()
    {
        var list = MakeList(0);

        var issues = V.Validate(list);

        Assert.Single(issues);
        Assert.Equal("INVALID_TARGET", issues[0].Code);
    }

    // ─── Percentage caps ────────────────────────────────────────────

    [Fact]
    public void LordsOverCap_FlagsError()
    {
        var list = MakeList(2000,
            MakeEntry("Lord", UnitCategory.Lords, 600, 1),          // 600 > 500 cap
            MakeEntry("Warriors", UnitCategory.Core, 10, 60));

        var codes = V.Validate(list).Select(i => i.Code).ToList();

        Assert.Contains("LORDS_OVER_CAP", codes);
    }

    [Fact]
    public void HeroesOverCap_FlagsError()
    {
        var list = MakeList(2000,
            MakeEntry("Thane", UnitCategory.Heroes, 600, 1),
            MakeEntry("Warriors", UnitCategory.Core, 10, 60));

        var codes = V.Validate(list).Select(i => i.Code).ToList();

        Assert.Contains("HEROES_OVER_CAP", codes);
    }

    [Fact]
    public void CharactersCombinedOverCap_FlagsError()
    {
        // 400 Lords + 400 Heroes = 800 total > 700 cap (35% of 2000).
        // Both individual caps (25% = 500) are respected.
        var list = MakeList(2000,
            MakeEntry("Lord", UnitCategory.Lords, 400, 1),
            MakeEntry("Thane", UnitCategory.Heroes, 400, 1),
            MakeEntry("Warriors", UnitCategory.Core, 10, 60));

        var codes = V.Validate(list).Select(i => i.Code).ToList();

        Assert.Contains("CHARACTERS_OVER_CAP", codes);
        Assert.DoesNotContain("LORDS_OVER_CAP", codes);
        Assert.DoesNotContain("HEROES_OVER_CAP", codes);
    }

    [Fact]
    public void CoreBelowMin_FlagsError()
    {
        // 400 Core at 2000 target → below 500 (25%) min
        var list = MakeList(2000,
            MakeEntry("Lord", UnitCategory.Lords, 200, 1),
            MakeEntry("Warriors", UnitCategory.Core, 10, 40));

        var codes = V.Validate(list).Select(i => i.Code).ToList();

        Assert.Contains("CORE_BELOW_MIN", codes);
    }

    [Fact]
    public void SpecialOverCap_FlagsError()
    {
        var list = MakeList(2000,
            MakeEntry("Lord", UnitCategory.Lords, 200, 1),
            MakeEntry("Warriors", UnitCategory.Core, 10, 60),
            MakeEntry("Ironbreakers", UnitCategory.Special, 15, 80)); // 1200 > 1000

        var codes = V.Validate(list).Select(i => i.Code).ToList();

        Assert.Contains("SPECIAL_OVER_CAP", codes);
    }

    [Fact]
    public void RareOverCap_FlagsError()
    {
        var list = MakeList(2000,
            MakeEntry("Lord", UnitCategory.Lords, 200, 1),
            MakeEntry("Warriors", UnitCategory.Core, 10, 60),
            MakeEntry("Cannon", UnitCategory.Rare, 600, 1)); // 600 > 500

        var codes = V.Validate(list).Select(i => i.Code).ToList();

        Assert.Contains("RARE_OVER_CAP", codes);
    }

    // ─── General requirement ────────────────────────────────────────

    [Fact]
    public void NoCharacter_FlagsNoGeneral()
    {
        var list = MakeList(2000,
            MakeEntry("Warriors", UnitCategory.Core, 10, 60));

        var codes = V.Validate(list).Select(i => i.Code).ToList();

        Assert.Contains("NO_GENERAL", codes);
    }

    [Fact]
    public void EmptyList_FlagsCoreMinAndNoGeneral()
    {
        var list = MakeList(2000);

        var codes = V.Validate(list).Select(i => i.Code).ToList();

        Assert.Contains("CORE_BELOW_MIN", codes);
        Assert.Contains("NO_GENERAL", codes);
    }

    // ─── Total cap ──────────────────────────────────────────────────

    [Fact]
    public void OverPointsTarget_FlagsError()
    {
        var list = MakeList(1000,
            MakeEntry("Lord", UnitCategory.Lords, 200, 1),
            MakeEntry("Warriors", UnitCategory.Core, 10, 100)); // 1000 + 200 = 1200 > 1000

        var codes = V.Validate(list).Select(i => i.Code).ToList();

        Assert.Contains("OVER_POINTS_TARGET", codes);
    }

    // ─── 0-X per army ───────────────────────────────────────────────

    [Fact]
    public void PerArmyLimit_Exceeded_FlagsError()
    {
        var list = MakeList(2000,
            MakeEntry("Lord", UnitCategory.Lords, 200, 1),
            MakeEntry("Warriors", UnitCategory.Core, 10, 60),
            MakeEntry("Shrine", UnitCategory.Rare, 200, 1, notes: "0-1 per army"),
            MakeEntry("Shrine", UnitCategory.Rare, 200, 1, notes: "0-1 per army"));

        var codes = V.Validate(list).Select(i => i.Code).ToList();

        Assert.Contains("PER_ARMY_LIMIT_EXCEEDED", codes);
    }

    [Fact]
    public void PerArmyLimit_AtLimit_DoesNotFlag()
    {
        var list = MakeList(2000,
            MakeEntry("Lord", UnitCategory.Lords, 200, 1),
            MakeEntry("Warriors", UnitCategory.Core, 10, 60),
            MakeEntry("Shrine", UnitCategory.Rare, 200, 1, notes: "0-2 per army"),
            MakeEntry("Shrine", UnitCategory.Rare, 200, 1, notes: "0-2 per army"));

        var codes = V.Validate(list).Select(i => i.Code).ToList();

        Assert.DoesNotContain("PER_ARMY_LIMIT_EXCEEDED", codes);
    }

    // ─── Duplicate limits ───────────────────────────────────────────

    [Fact]
    public void SpecialDuplicates_AboveBracket_FlagsError()
    {
        // At 1500 target, Special cap = 2. Three copies of the same Special triggers error.
        var list = MakeList(1500,
            MakeEntry("Lord", UnitCategory.Lords, 150, 1),
            MakeEntry("Warriors", UnitCategory.Core, 10, 50),
            MakeEntry("Hammerers", UnitCategory.Special, 12, 10),
            MakeEntry("Hammerers", UnitCategory.Special, 12, 10),
            MakeEntry("Hammerers", UnitCategory.Special, 12, 10));

        var codes = V.Validate(list).Select(i => i.Code).ToList();

        Assert.Contains("DUPLICATE_LIMIT_EXCEEDED", codes);
    }

    [Fact]
    public void RareDuplicates_AboveBracket_FlagsError()
    {
        // At 1000 target, Rare cap = 1. Two copies triggers error.
        var list = MakeList(1000,
            MakeEntry("Lord", UnitCategory.Lords, 150, 1),
            MakeEntry("Warriors", UnitCategory.Core, 10, 40),
            MakeEntry("Cannon", UnitCategory.Rare, 100, 1),
            MakeEntry("Cannon", UnitCategory.Rare, 100, 1));

        var codes = V.Validate(list).Select(i => i.Code).ToList();

        Assert.Contains("DUPLICATE_LIMIT_EXCEEDED", codes);
    }

    [Fact]
    public void SpecialDuplicates_DifferentNames_AllowedBeyondCap()
    {
        // Many different Specials is fine — cap is per unit *name*, not total count.
        var list = MakeList(1000,
            MakeEntry("Lord", UnitCategory.Lords, 150, 1),
            MakeEntry("Warriors", UnitCategory.Core, 10, 30),
            MakeEntry("Hammerers", UnitCategory.Special, 100, 1),
            MakeEntry("Ironbreakers", UnitCategory.Special, 100, 1),
            MakeEntry("Miners", UnitCategory.Special, 100, 1));

        var codes = V.Validate(list).Select(i => i.Code).ToList();

        Assert.DoesNotContain("DUPLICATE_LIMIT_EXCEEDED", codes);
    }

    // ─── Magic items ────────────────────────────────────────────────

    private static UnitConfiguration MakeCharacter(string name, int? allowance, int? bannerCap = null, bool wizard = false)
    {
        var options = new List<UnitOption>();
        if (allowance is int limit)
        {
            options.Add(new UnitOption { Type = "magic_items", PointsLimit = limit });
        }
        if (wizard)
        {
            options.Add(new UnitOption { Type = "wizard_upgrade", Points = 35 });
        }
        if (bannerCap is int cap)
        {
            options.Add(new UnitOption
            {
                Type = "command",
                Role = "Standard Bearer",
                Points = 0,
                SubOptions = [new UnitOption { Type = "magic_standard", PointsLimit = cap }],
            });
        }

        var unit = TestHelpers.MakeUnit(name: name, points: 100, options: options);
        unit = unit with
        {
            Category = UnitCategory.Heroes,
            RawEntry = unit.RawEntry with { Category = UnitCategory.Heroes.ToJsonKey() },
        };
        return new UnitConfiguration(unit) { ModelCount = 1 };
    }

    private static void GiveItem(UnitConfiguration unit, string name, string category, double points) =>
        unit.SelectedMagicItems.Add(new SelectedMagicItem
        {
            Name = name,
            Category = category,
            PointsCost = points,
        });

    /// <summary>A list whose only interesting property is the character passed in.</summary>
    private static ArmyList ListWith(params UnitConfiguration[] characters)
    {
        characters[0].Loadout.IsGeneral = true;
        var units = new List<UnitConfiguration>(characters)
        {
            // 500 pts: meets the 25% core minimum and sits exactly on the single-unit cap.
            MakeEntry("Warriors", UnitCategory.Core, 10, 50),
        };
        return MakeList(2000, [.. units]);
    }

    [Fact]
    public void MagicItems_WithinAllowance_NoIssue()
    {
        var captain = MakeCharacter("Captain", allowance: 50);
        GiveItem(captain, "Sword of Might", MagicItemCategories.MagicWeapon, 20);
        GiveItem(captain, "Talisman of Protection", MagicItemCategories.Talisman, 25);

        Assert.Empty(V.Validate(ListWith(captain)));
    }

    [Fact]
    public void MagicItems_OverAllowance_FlagsError()
    {
        var captain = MakeCharacter("Captain", allowance: 50);
        GiveItem(captain, "Giant Blade", MagicItemCategories.MagicWeapon, 45);
        GiveItem(captain, "Talisman of Protection", MagicItemCategories.Talisman, 25);

        var issue = Assert.Single(V.Validate(ListWith(captain)), i => i.Code == "MAGIC_ITEMS_OVER_BUDGET");

        Assert.Equal(ValidationSeverity.Error, issue.Severity);
        Assert.Contains("70", issue.Message);
        Assert.Contains("50", issue.Message);
    }

    [Fact]
    public void MagicItems_OnAnEntryWithNoAllowance_FlagsError()
    {
        var champion = MakeCharacter("Champion", allowance: null);
        GiveItem(champion, "Sword of Might", MagicItemCategories.MagicWeapon, 20);

        var codes = V.Validate(ListWith(champion)).Select(i => i.Code).ToList();

        Assert.Contains("MAGIC_ITEMS_NOT_ALLOWED", codes);
    }

    [Fact]
    public void TwoItemsFromOneCategory_FlagsError()
    {
        var captain = MakeCharacter("Captain", allowance: 100);
        GiveItem(captain, "Sword of Might", MagicItemCategories.MagicWeapon, 20);
        GiveItem(captain, "Sword of Striking", MagicItemCategories.MagicWeapon, 30);

        var issue = Assert.Single(V.Validate(ListWith(captain)),
            i => i.Code == "MAGIC_ITEM_CATEGORY_REPEATED");

        Assert.Equal(ValidationSeverity.Error, issue.Severity);
        Assert.Contains("Sword of Might", issue.Message);
        Assert.Contains("Sword of Striking", issue.Message);
    }

    [Fact]
    public void ItemsFromDifferentCategories_AreFine()
    {
        var wizard = MakeCharacter("Battle Wizard", allowance: 100, wizard: true);
        GiveItem(wizard, "Sword of Might", MagicItemCategories.MagicWeapon, 20);
        GiveItem(wizard, "Enchanted Shield", MagicItemCategories.MagicArmour, 10);
        GiveItem(wizard, "Talisman of Protection", MagicItemCategories.Talisman, 25);
        GiveItem(wizard, "Dispel Scroll", MagicItemCategories.ArcaneItem, 25);

        Assert.Empty(V.Validate(ListWith(wizard)));
    }

    [Fact]
    public void ArcaneItem_OnAnEntryThatIsNotAWizard_FlagsError()
    {
        var captain = MakeCharacter("Captain", allowance: 50);
        GiveItem(captain, "Dispel Scroll", MagicItemCategories.ArcaneItem, 25);

        var issue = Assert.Single(V.Validate(ListWith(captain)), i => i.Code == "ARCANE_ITEM_NOT_ALLOWED");

        Assert.Equal(ValidationSeverity.Error, issue.Severity);
        Assert.Equal("Captain carries Dispel Scroll but only a Wizard may carry an arcane item", issue.Message);
        Assert.Same(captain, issue.RelatedUnit);
    }

    [Fact]
    public void MagicStandard_TakenAsAMagicItem_FlagsError()
    {
        var captain = MakeCharacter("Captain", allowance: 50);
        GiveItem(captain, "War Banner", MagicItemCategories.MagicStandard, 25);

        var issue = Assert.Single(V.Validate(ListWith(captain)), i => i.Code == "MAGIC_STANDARD_AS_ITEM");

        Assert.Equal(ValidationSeverity.Error, issue.Severity);
        Assert.Equal("Captain carries War Banner as a magic item; a magic standard is taken in the banner slot", issue.Message);
    }

    private static void GiveArmour(UnitConfiguration unit, string name, MagicArmourKind kind, int? saveBonus) =>
        unit.SelectedMagicItems.Add(new SelectedMagicItem
        {
            Name = name,
            Category = MagicItemCategories.MagicArmour,
            PointsCost = 25,
            ArmourKind = kind,
            Modifier = new UnitModifier { ArmourSaveBonus = saveBonus },
        });

    /// <summary>A list saved when a magic suit's armour had to be typed in as a bonus now counts that armour twice.</summary>
    [Fact]
    public void AMagicSuit_WithATypedInSaveBonus_Warns()
    {
        var captain = MakeCharacter("Captain", allowance: 100);
        GiveArmour(captain, "Armour of Destiny", MagicArmourKind.HeavyArmour, 3);

        var issue = Assert.Single(V.Validate(ListWith(captain)), i => i.Code == "MAGIC_ARMOUR_SAVE_TWICE");

        Assert.Equal(ValidationSeverity.Warning, issue.Severity);
        Assert.Equal(
            "Captain: Armour of Destiny now counts as heavy armour for the armour save by itself, and the +3 armour " +
            "save in its configured effect counts on top — remove that bonus if it stood for the armour",
            issue.Message);
        Assert.Same(captain, issue.RelatedUnit);
        Assert.Equal(3, captain.SelectedMagicItems[0].Modifier.ArmourSaveBonus);
    }

    [Fact]
    public void AMagicShield_WithATypedInSaveBonus_Warns()
    {
        var captain = MakeCharacter("Captain", allowance: 100);
        GiveArmour(captain, "Enchanted Shield", MagicArmourKind.Shield, 1);

        var issue = Assert.Single(V.Validate(ListWith(captain)), i => i.Code == "MAGIC_ARMOUR_SAVE_TWICE");

        Assert.Contains("Enchanted Shield now counts as a shield", issue.Message);
    }

    [Theory]
    [InlineData(MagicArmourKind.HeavyArmour, null)]
    [InlineData(MagicArmourKind.HeavyArmour, 0)]
    [InlineData(MagicArmourKind.Other, 1)]
    public void MagicArmour_WithoutABonusOrWithoutASuit_DoesNotWarn(MagicArmourKind kind, int? saveBonus)
    {
        var captain = MakeCharacter("Captain", allowance: 100);
        GiveArmour(captain, "Dragonhelm", kind, saveBonus);

        Assert.DoesNotContain(V.Validate(ListWith(captain)), i => i.Code == "MAGIC_ARMOUR_SAVE_TWICE");
    }

    [Fact]
    public void SameItemOnTwoCharacters_Warns()
    {
        var captain = MakeCharacter("Captain", allowance: 50);
        GiveItem(captain, "Sword of Might", MagicItemCategories.MagicWeapon, 20);
        var wizard = MakeCharacter("Battle Wizard", allowance: 50);
        GiveItem(wizard, "Sword of Might", MagicItemCategories.MagicWeapon, 20);

        var issue = Assert.Single(V.Validate(ListWith(captain, wizard)),
            i => i.Code == "DUPLICATE_MAGIC_ITEM");

        Assert.Equal(ValidationSeverity.Warning, issue.Severity);
        Assert.Contains("Sword of Might", issue.Message);
    }

    [Fact]
    public void CustomNamedCharacter_IsIdentifiedByItsOwnName()
    {
        var captain = MakeCharacter("Captain", allowance: 50);
        captain.Loadout.CustomName = "Aldric the Bold";
        GiveItem(captain, "Giant Blade", MagicItemCategories.MagicWeapon, 45);
        GiveItem(captain, "Talisman of Protection", MagicItemCategories.Talisman, 25);

        var issue = Assert.Single(V.Validate(ListWith(captain)), i => i.Code == "MAGIC_ITEMS_OVER_BUDGET");

        Assert.Contains("Aldric the Bold", issue.Message);
        Assert.Contains("Captain", issue.Message);
    }

    // ─── Dwarf runes ─────────────────────────────────────────────
    // "You may inscribe up to three runes onto an item ... Apart from the master runes other
    // runes can be combined as you wish." The one-per-category limit is for the six printed
    // lists; applying it to runes reported a legal Dwarf loadout as illegal.

    [Fact]
    public void TwoRunesOfOneKind_OnOneItem_IsLegal()
    {
        var lord = MakeCharacter("Dwarf Lord", allowance: 100);
        GiveItem(lord, "Rune of Cleaving", MagicItemCategories.WeaponRune, 25);
        GiveItem(lord, "Rune of Fury", MagicItemCategories.WeaponRune, 25);

        Assert.Empty(V.Validate(ListWith(lord)));
    }

    [Fact]
    public void ThreeRunesOfOneKind_IsStillLegal()
    {
        var lord = MakeCharacter("Dwarf Lord", allowance: 100);
        GiveItem(lord, "Rune of Stone", MagicItemCategories.ArmourRune, 5);
        GiveItem(lord, "Rune of Iron", MagicItemCategories.ArmourRune, 10);
        GiveItem(lord, "Rune of Preservation", MagicItemCategories.ArmourRune, 15);

        Assert.Empty(V.Validate(ListWith(lord)));
    }

    [Fact]
    public void TwoDifferentMasterRunes_OnOneModel_IsLegal()
    {
        // Rule 4 caps master runes per *item*, not per model — a runic weapon and runic
        // armour may each carry one. Which item a rune sits on isn't modelled, so this
        // deliberately passes rather than guessing.
        var lord = MakeCharacter("Dwarf Lord", allowance: 100);
        GiveItem(lord, "Master Rune of Smiting", MagicItemCategories.WeaponRune, 35);
        GiveItem(lord, "Master Rune of Adamant", MagicItemCategories.ArmourRune, 30);

        Assert.Empty(V.Validate(ListWith(lord)));
    }

    [Fact]
    public void SameMasterRune_TwiceInTheArmy_FlagsError()
    {
        var lord = MakeCharacter("Dwarf Lord", allowance: 50);
        GiveItem(lord, "Master Rune of Smiting", MagicItemCategories.WeaponRune, 35);
        var thane = MakeCharacter("Thane", allowance: 50);
        GiveItem(thane, "Master Rune of Smiting", MagicItemCategories.WeaponRune, 35);

        var issue = Assert.Single(V.Validate(ListWith(lord, thane)),
            i => i.Code == "MASTER_RUNE_REPEATED");

        Assert.Equal(ValidationSeverity.Error, issue.Severity);
        Assert.Contains("Master Rune of Smiting", issue.Message);
        Assert.DoesNotContain("MAGIC_ITEM_CATEGORY_REPEATED",
            V.Validate(ListWith(lord, thane)).Select(i => i.Code));
    }

    [Fact]
    public void AnUnknownCategory_IsStillHeldToOnePerModel()
    {
        // An imported list can carry any category string. Exempting one we don't recognise would
        // let two Magic Weapons past on a hand-edited "magic_weapons"; runes are the only
        // documented exception, so everything else answers to the limit.
        var captain = MakeCharacter("Captain", allowance: 100);
        GiveItem(captain, "Sword of Might", "magic_weapons", 20);
        GiveItem(captain, "Sword of Striking", "magic_weapons", 30);

        var issue = Assert.Single(V.Validate(ListWith(captain)),
            i => i.Code == "MAGIC_ITEM_CATEGORY_REPEATED");

        Assert.Equal(ValidationSeverity.Error, issue.Severity);
    }

    [Fact]
    public void SameOrdinaryRune_TwiceInTheArmy_OnlyWarns()
    {
        var lord = MakeCharacter("Dwarf Lord", allowance: 50);
        GiveItem(lord, "Rune of Cleaving", MagicItemCategories.WeaponRune, 25);
        var thane = MakeCharacter("Thane", allowance: 50);
        GiveItem(thane, "Rune of Cleaving", MagicItemCategories.WeaponRune, 25);

        var issue = Assert.Single(V.Validate(ListWith(lord, thane)),
            i => i.Code == "DUPLICATE_MAGIC_ITEM");

        Assert.Equal(ValidationSeverity.Warning, issue.Severity);
    }

    [Fact]
    public void Banner_OverItsAllowance_FlagsError()
    {
        var captain = MakeCharacter("Captain", allowance: 50, bannerCap: 25);
        captain.HasStandardBearer = true;
        captain.Loadout.SelectedBanner = new SelectedMagicItem
        {
            Name = "Banner of Swiftness",
            Category = MagicItemCategories.MagicStandard,
            PointsCost = 50,
        };

        var issue = Assert.Single(V.Validate(ListWith(captain)), i => i.Code == "BANNER_OVER_BUDGET");

        Assert.Equal(ValidationSeverity.Error, issue.Severity);
    }

    [Fact]
    public void Banner_OnAnEntryThatCannotCarryOne_FlagsError()
    {
        var captain = MakeCharacter("Captain", allowance: 50);
        captain.Loadout.SelectedBanner = new SelectedMagicItem
        {
            Name = "Banner of Swiftness",
            Category = MagicItemCategories.MagicStandard,
            PointsCost = 25,
        };

        var codes = V.Validate(ListWith(captain)).Select(i => i.Code).ToList();

        Assert.Contains("BANNER_NOT_ALLOWED", codes);
    }

    [Fact]
    public void Banner_WithTheStandardBearerNotTaken_FlagsError()
    {
        var captain = MakeCharacter("Captain", allowance: 50, bannerCap: 25);
        captain.Loadout.SelectedBanner = new SelectedMagicItem
        {
            Name = "Banner of Swiftness",
            Category = MagicItemCategories.MagicStandard,
            PointsCost = 50,
        };

        var issues = V.Validate(ListWith(captain));
        var issue = Assert.Single(issues, i => i.Code == "BANNER_NOT_ALLOWED");

        Assert.Equal(ValidationSeverity.Error, issue.Severity);
        Assert.Equal("Captain carries Banner of Swiftness but has no Standard Bearer", issue.Message);
        Assert.DoesNotContain(issues, i => i.Code == "BANNER_OVER_BUDGET");
    }

    [Fact]
    public void Banner_WithinItsAllowance_NoIssue()
    {
        var captain = MakeCharacter("Captain", allowance: 50, bannerCap: 50);
        captain.HasStandardBearer = true;
        captain.Loadout.SelectedBanner = new SelectedMagicItem
        {
            Name = "Banner of Swiftness",
            Category = MagicItemCategories.MagicStandard,
            PointsCost = 50,
        };

        Assert.Empty(V.Validate(ListWith(captain)));
    }

    /// <summary>A Captain holding a 100-point standard; <paramref name="noteGrantsStandard"/> is the WAR note's flag, <paramref name="eligible"/> the battle_standard option.</summary>
    private static UnitConfiguration CaptainWithStandard(bool noteGrantsStandard, bool isBsb, bool eligible = true)
    {
        var options = new List<UnitOption> { new() { Type = "magic_items", PointsLimit = 50 } };
        if (eligible)
            options.Add(new UnitOption { Type = "battle_standard", Points = 25 });
        var unit = TestHelpers.MakeUnit(name: "Captain", points: 100, options: options);
        unit = unit with
        {
            Category = UnitCategory.Heroes,
            RawEntry = unit.RawEntry with { Category = UnitCategory.Heroes.ToJsonKey() },
            BattleStandardMagicStandard = noteGrantsStandard,
        };
        var captain = new UnitConfiguration(unit) { ModelCount = 1 };
        captain.Loadout.IsBattleStandardBearer = isBsb;
        captain.Loadout.SelectedBanner = new SelectedMagicItem
        {
            Name = "Banner of Swiftness",
            Category = MagicItemCategories.MagicStandard,
            PointsCost = 100,
        };
        return captain;
    }

    [Fact]
    public void Banner_OnABsbWhoseNoteGrantsIt_HasNoPointsLimit_AndSpendsNoAllowance()
    {
        var codes = V.Validate(ListWith(CaptainWithStandard(noteGrantsStandard: true, isBsb: true)))
            .Select(i => i.Code).ToList();

        Assert.DoesNotContain("BANNER_NOT_ALLOWED", codes);
        Assert.DoesNotContain("MAGIC_ITEMS_OVER_BUDGET", codes);
    }

    [Fact]
    public void Banner_WhereTheNoteGrantsIt_ButNotTheBsb_FlagsError()
    {
        var issue = Assert.Single(V.Validate(ListWith(CaptainWithStandard(noteGrantsStandard: true, isBsb: false))),
            i => i.Code == "BANNER_NOT_ALLOWED");

        Assert.Equal("Captain carries Banner of Swiftness but cannot take a magic standard", issue.Message);
    }

    [Fact]
    public void Banner_OnABsbWithoutTheNote_FlagsError()
    {
        var issues = V.Validate(ListWith(CaptainWithStandard(noteGrantsStandard: false, isBsb: true)));

        Assert.Single(issues, i => i.Code == "BANNER_NOT_ALLOWED");
    }

    [Fact]
    public void Banner_OnABsbWithoutTheBattleStandardOption_FlagsError_EvenWhereTheNoteGrantsIt()
    {
        var issues = V.Validate(ListWith(CaptainWithStandard(noteGrantsStandard: true, isBsb: true, eligible: false)));

        Assert.Single(issues, i => i.Code == "BANNER_NOT_ALLOWED");
        Assert.Contains(issues, i => i.Code == "INVALID_BSB");
    }

    // Simple wrapper so tests aren't littered with `new ArmyListValidator()`.
    private class ArmyListValidatorInvoker
    {
        private readonly Warhammer.Services.ArmyListValidator _inner = new();

        public List<ValidationIssue> Validate(ArmyList l) => _inner.Validate(l, TestCompositionRules.WapV2);
        public List<ValidationIssue> Validate(ArmyList l, CompositionRules rules) => _inner.Validate(l, rules);
    }
}

/// <summary>
/// Percentages mirroring the shipped composition.json files, so validator tests don't need
/// an HTTP round trip. Kept in step with <c>wwwroot/data/{system}/composition.json</c> by
/// <see cref="CompositionDataTests"/>.
/// </summary>
internal static class TestCompositionRules
{
    public static readonly CompositionRules WapV2 = new()
    {
        LordsMaxPercent = 0.25,
        HeroesMaxPercent = 0.25,
        CharactersCombinedMaxPercent = 0.35,
        SingleUnitMaxPercent = 0.25,
        CoreMinPercent = 0.25,
        SpecialMaxPercent = 0.50,
        RareMaxPercent = 0.25,
    };

    /// <summary>v3 merges Lords and Heroes, so it declares no per-section character caps.</summary>
    public static readonly CompositionRules WapV3 = WapV2 with
    {
        LordsMaxPercent = null,
        HeroesMaxPercent = null,
    };
}

public class ArmyCompositionRulesTests
{
    [Theory]
    [InlineData(500, 1, 1)]
    [InlineData(999, 1, 1)]
    [InlineData(1000, 2, 1)]
    [InlineData(1999, 2, 1)]
    [InlineData(2000, 3, 1)]
    [InlineData(2500, 3, 1)]
    [InlineData(2999, 3, 1)]
    [InlineData(3000, 4, 2)]
    [InlineData(3999, 4, 2)]
    [InlineData(4000, 5, 3)]
    [InlineData(4999, 5, 3)]
    [InlineData(5000, 6, 4)]
    [InlineData(6000, 7, 5)]
    [InlineData(10_000, 11, 9)]
    public void DuplicateLimits_MatchBracketTable(int points, int expectedSpecial, int expectedRare)
    {
        var (special, rare) = ArmyCompositionRules.DuplicateLimits(points);
        Assert.Equal(expectedSpecial, special);
        Assert.Equal(expectedRare, rare);
    }
}
