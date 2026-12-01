using Warhammer.Models.Domain;
using Warhammer.Models.Json;

namespace Warhammer.Tests;

public class GeneralAndBsbTests
{
    [Fact]
    public void IsBattleStandardEligible_FalseWithoutOption()
    {
        var unit = TestHelpers.MakeUnit();
        var config = new UnitConfiguration(unit);

        Assert.False(config.IsBattleStandardEligible);
    }

    [Fact]
    public void IsBattleStandardEligible_TrueWhenOptionPresent()
    {
        var unit = TestHelpers.MakeUnit(options: new List<UnitOption>
        {
            new() { Type = "battle_standard", Points = 25 },
        });
        var config = new UnitConfiguration(unit);

        Assert.True(config.IsBattleStandardEligible);
    }

    [Fact]
    public void BattleStandardCost_ZeroWhenNotBsb()
    {
        var unit = TestHelpers.MakeUnit(options: new List<UnitOption>
        {
            new() { Type = "battle_standard", Points = 25 },
        });
        var config = new UnitConfiguration(unit);

        Assert.Equal(0, config.BattleStandardCost);
    }

    [Fact]
    public void BattleStandardCost_AddsOptionPointsWhenBsb()
    {
        var unit = TestHelpers.MakeUnit(points: 100, options: new List<UnitOption>
        {
            new() { Type = "battle_standard", Points = 25 },
        });
        var config = new UnitConfiguration(unit) { Loadout = { IsBattleStandardBearer = true } };

        Assert.Equal(25, config.BattleStandardCost);
    }

    [Fact]
    public void TotalPointsCost_IncludesBattleStandardCost()
    {
        var unit = TestHelpers.MakeUnit(points: 100, options: new List<UnitOption>
        {
            new() { Type = "battle_standard", Points = 25 },
        });
        var config = new UnitConfiguration(unit) { ModelCount = 1, Loadout = { IsBattleStandardBearer = true } };

        Assert.Equal(100 + 25, config.TotalPointsCost);
    }

    [Fact]
    public void IsGeneral_DefaultsToFalse()
    {
        var config = new UnitConfiguration(TestHelpers.MakeUnit());
        Assert.False(config.Loadout.IsGeneral);
    }

    [Fact]
    public void IsBattleStandardBearer_DefaultsToFalse()
    {
        var config = new UnitConfiguration(TestHelpers.MakeUnit());
        Assert.False(config.Loadout.IsBattleStandardBearer);
    }

    /// <summary>A BSB whose WAR note grants it a magic standard, carrying one.</summary>
    private static UnitConfiguration BsbCarryingAStandard()
    {
        var unit = TestHelpers.MakeUnit(points: 100, options: new List<UnitOption>
        {
            new() { Type = "battle_standard", Points = 25 },
        });
        var config = new UnitConfiguration(unit with { BattleStandardMagicStandard = true });
        config.SetBattleStandardBearer(true);
        config.Loadout.SelectedBanner = new SelectedMagicItem
        {
            Name = "War Banner", Category = MagicItemCategories.MagicStandard, PointsCost = 25,
        };
        return config;
    }

    [Fact]
    public void BattleStandardBannerOpen_OnlyOnTheBsbWhoseNoteGrantsIt()
    {
        var config = BsbCarryingAStandard();
        Assert.True(config.BattleStandardBannerOpen);

        config.Loadout.IsBattleStandardBearer = false;
        Assert.False(config.BattleStandardBannerOpen);

        var unflagged = new UnitConfiguration(config.ResolvedUnit with { BattleStandardMagicStandard = false });
        unflagged.Loadout.IsBattleStandardBearer = true;
        Assert.False(unflagged.BattleStandardBannerOpen);
    }

    [Fact]
    public void BattleStandardBannerOpen_FalseOnABsbWithoutTheBattleStandardOption()
    {
        // WAR prints the note on lords who share the page but may not carry the Battle Standard.
        var config = new UnitConfiguration(TestHelpers.MakeUnit() with { BattleStandardMagicStandard = true });
        config.Loadout.IsBattleStandardBearer = true;

        Assert.False(config.IsBattleStandardEligible);
        Assert.False(config.BattleStandardBannerOpen);
    }

    [Fact]
    public void SetBattleStandardBearer_Off_DropsTheStandardItCarriedAsBsb()
    {
        var config = BsbCarryingAStandard();

        config.SetBattleStandardBearer(false);

        Assert.False(config.Loadout.IsBattleStandardBearer);
        Assert.Null(config.Loadout.SelectedBanner);
    }

    [Fact]
    public void SetBattleStandardBearer_On_LeavesTheStandardAlone()
    {
        var config = BsbCarryingAStandard();
        var banner = config.Loadout.SelectedBanner;

        config.SetBattleStandardBearer(true);

        Assert.True(config.Loadout.IsBattleStandardBearer);
        Assert.Same(banner, config.Loadout.SelectedBanner);
    }

    [Fact]
    public void SetBattleStandardBearer_Off_KeepsTheBannerOfAUnitWithItsOwnBannerAllowance()
    {
        var unit = TestHelpers.MakeUnit(points: 100, options: new List<UnitOption>
        {
            new() { Type = "battle_standard", Points = 25 },
            new()
            {
                Type = "command",
                Role = "Standard Bearer",
                Points = 10,
                SubOptions = [new() { Type = "magic_standard", PointsLimit = 50 }],
            },
        });
        var config = new UnitConfiguration(unit with { BattleStandardMagicStandard = true }) { HasStandardBearer = true };
        config.SetBattleStandardBearer(true);
        var banner = new SelectedMagicItem { Name = "War Banner", Category = MagicItemCategories.MagicStandard, PointsCost = 25 };
        config.Loadout.SelectedBanner = banner;
        Assert.Equal(50, config.BannerBudget);

        config.SetBattleStandardBearer(false);

        Assert.False(config.Loadout.IsBattleStandardBearer);
        Assert.Same(banner, config.Loadout.SelectedBanner);
    }
}
