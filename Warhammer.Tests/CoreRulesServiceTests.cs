using Warhammer.Models.Domain;
using Warhammer.Services;

namespace Warhammer.Tests;

public class CoreRulesServiceTests
{
    [Theory]
    [InlineData(4, 4, 4)] // Equal WS
    [InlineData(3, 4, 4)] // Lower WS
    [InlineData(4, 3, 3)] // Higher WS
    [InlineData(1, 10, 6)] // Minimum vs Maximum (per table)
    public void GetToHitRequirement_ReturnsExpected(int attackerWS, int defenderWS, int expected)
    {
        var service = TestHelpers.CreateCoreRules();
        var requirement = service.GetToHitRequirement(attackerWS, defenderWS);

        Assert.Equal(expected, requirement.FirstRoll);
        Assert.False(requirement.NeedsSecondRoll, "to-hit charts never carry a confirming roll");
    }

    [Theory]
    [InlineData(4, 3, 3)] // S > T
    [InlineData(3, 3, 4)] // S == T
    [InlineData(3, 4, 5)] // S < T
    [InlineData(3, 5, 6)] // S << T
    [InlineData(6, 3, 2)] // S >> T
    public void GetToWoundRequirement_ReturnsExpected(int strength, int toughness, int expected)
    {
        var service = TestHelpers.CreateCoreRules();
        var requirement = service.GetToWoundRequirement(strength, toughness);

        // Within two of each other, S and T give a plain score in WAR too.
        Assert.Equal(expected, requirement.FirstRoll);
        Assert.False(requirement.NeedsSecondRoll);
    }

    [Theory]
    [InlineData(3, 0)]  // S3: no modifier
    [InlineData(4, -1)] // S4: -1
    [InlineData(5, -2)] // S5: -2
    [InlineData(6, -3)] // S6: -3
    public void GetArmourSaveModifier_ReturnsExpected(int strength, int expected)
    {
        var service = TestHelpers.CreateCoreRules();
        Assert.Equal(expected, service.GetArmourSaveModifier(strength));
    }

    // ─── WAR's charts, computed from their formulas, cell for cell ──

    // The charts as the app read them before core-rules.json held formulas: the rulebook's
    // printed cells, rows the attacker's WS (to hit) or Strength (to wound), from 1 to 10.

    private static readonly string[][] PrintedToHit =
    [
        ["4+", "4+", "5+", "5+", "6+", "6+", "6+", "6+", "6+", "6+"],
        ["3+", "4+", "4+", "4+", "5+", "5+", "6+", "6+", "6+", "6+"],
        ["2+", "3+", "4+", "4+", "4+", "4+", "5+", "5+", "6+", "6+"],
        ["2+", "3+", "3+", "4+", "4+", "4+", "4+", "4+", "5+", "5+"],
        ["2+", "2+", "3+", "3+", "4+", "4+", "4+", "4+", "4+", "4+"],
        ["2+", "2+", "3+", "3+", "3+", "4+", "4+", "4+", "4+", "4+"],
        ["2+", "2+", "2+", "3+", "3+", "3+", "4+", "4+", "4+", "4+"],
        ["2+", "2+", "2+", "3+", "3+", "3+", "3+", "4+", "4+", "4+"],
        ["2+", "2+", "2+", "2+", "3+", "3+", "3+", "3+", "4+", "4+"],
        ["2+", "2+", "2+", "2+", "3+", "3+", "3+", "3+", "3+", "4+"],
    ];

    private static readonly string[][] PrintedToWound =
    [
        ["4+", "5+", "6+", "6+/2+", "6+/3+", "6+/4+", "6+/5+", "6+/6+", "n/a", "n/a"],
        ["3+", "4+", "5+", "6+", "6+/2+", "6+/3+", "6+/4+", "6+/5+", "6+/6+", "n/a"],
        ["2+", "3+", "4+", "5+", "6+", "6+/2+", "6+/3+", "6+/4+", "6+/5+", "6+/6+"],
        ["2+", "2+", "3+", "4+", "5+", "6+", "6+/2+", "6+/3+", "6+/4+", "6+/5+"],
        ["2+", "2+", "2+", "3+", "4+", "5+", "6+", "6+/2+", "6+/3+", "6+/4+"],
        ["2+", "2+", "2+", "2+", "3+", "4+", "5+", "6+", "6+/2+", "6+/3+"],
        ["2+", "2+", "2+", "2+", "2+", "3+", "4+", "5+", "6+", "6+/2+"],
        ["2+", "2+", "2+", "2+", "2+", "2+", "3+", "4+", "5+", "6+"],
        ["2+", "2+", "2+", "2+", "2+", "2+", "2+", "3+", "4+", "5+"],
        ["2+", "2+", "2+", "2+", "2+", "2+", "2+", "2+", "3+", "4+"],
    ];

    private static readonly int[] PrintedSaveModifiers = [0, 0, 0, -1, -2, -3, -4, -5, -6, -7];

    [Fact]
    public void ToHit_IsThePrintedChart()
    {
        var service = TestHelpers.CreateCoreRules();
        for (int attacker = 1; attacker <= 10; attacker++)
            for (int target = 1; target <= 10; target++)
                Assert.Equal(Printed(PrintedToHit[attacker - 1][target - 1]),
                    service.GetToHitRequirement(attacker, target));
    }

    [Fact]
    public void ToWound_IsThePrintedChart()
    {
        var service = TestHelpers.CreateCoreRules();
        for (int strength = 1; strength <= 10; strength++)
            for (int toughness = 1; toughness <= 10; toughness++)
                Assert.Equal(Printed(PrintedToWound[strength - 1][toughness - 1]),
                    service.GetToWoundRequirement(strength, toughness));
    }

    [Fact]
    public void SaveModifiers_AreThePrintedOnes()
    {
        var service = TestHelpers.CreateCoreRules();
        for (int strength = 1; strength <= 10; strength++)
            Assert.Equal(PrintedSaveModifiers[strength - 1], service.GetArmourSaveModifier(strength));
    }

    [Theory]
    [InlineData(1, 6)]
    [InlineData(2, 5)]
    [InlineData(3, 4)]
    [InlineData(4, 3)]
    [InlineData(5, 2)]
    public void Save_IsTheBasicSaveAModifierGives(int modifier, int save)
    {
        Assert.Equal(save, TestHelpers.CreateCoreRules().GetArmourSave(modifier));
    }

    [Theory]
    [InlineData(0, 1, 4)]    // below the chart reads as its first row
    [InlineData(11, 11, 4)]  // past it as its last
    [InlineData(12, 1, 2)]
    public void Lookups_ClampIntoTheChart(int strength, int toughness, int expected)
    {
        Assert.Equal(RollRequirement.Plain(expected),
            TestHelpers.CreateCoreRules().GetToWoundRequirement(strength, toughness));
    }

    [Fact]
    public void SaveModifier_PastTheChart_ReadsAsItsLastColumn()
    {
        Assert.Equal(-7, TestHelpers.CreateCoreRules().GetArmourSaveModifier(12));
    }

    private static RollRequirement Printed(string cell)
    {
        Assert.True(RollRequirement.TryParse(cell, out var requirement), cell);
        return requirement;
    }
}
