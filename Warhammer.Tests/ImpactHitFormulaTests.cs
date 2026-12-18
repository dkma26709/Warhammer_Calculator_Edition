using Warhammer.Calculator;
using Warhammer.Calculator.Models;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;

namespace Warhammer.Tests;

/// <summary>
/// How many impact hits a charge delivers (<see cref="ImpactHitFormula"/>): each front-rank model
/// rolls its own random amount, and an entry's own Impact Hits replace its troop type's.
/// </summary>
public class ImpactHitFormulaTests
{
    private static async Task<Unit> Entry(FactionKey faction, string name)
    {
        var units = await TestHelpers.Repo.GetUnitsAsync(faction);
        return units.Single(u => u.Name == name);
    }

    // ─── One roll per model ─────────────────────────────────────────

    /// <summary>
    /// "If a unit contains more than one model that inflicts a random amount of Impact Hits (such
    /// as D6), always roll separately for each model" (WAR, IMPACT HITS). Three D6 have a variance
    /// of 8.75; one D6 times three, 26.25, and only multiples of 3.
    /// </summary>
    [Fact]
    public void ARandomAmount_IsRolledForEachFrontRankModel()
    {
        var formula = new ImpactHitFormula(null, "D6", FrontRank: 3, OgreCharge: false);
        var rng = new Random(7);
        var hits = Enumerable.Range(0, 2_000).Select(_ => formula.Roll(rng)).ToList();

        Assert.All(hits, h => Assert.InRange(h, 3, 18));
        Assert.Contains(hits, h => h % 3 != 0);
        double mean = hits.Average();
        double variance = hits.Sum(h => (h - mean) * (h - mean)) / (hits.Count - 1);
        Assert.True(variance < 15, $"variance {variance:F2} reads as one roll multiplied, not three summed");
    }

    [Fact]
    public void AFixedCount_IsPerFrontRankModel()
    {
        Assert.Equal(6, new ImpactHitFormula(2, null, FrontRank: 3, OgreCharge: false).Roll(new Random(1)));
    }

    // ─── The entry's own Impact Hits replace its troop type's ──────

    [Fact]
    public async Task ARhinoxChariot_HitsWithItsOwnD3_NotTheChariotsD6()
    {
        var unit = await Entry(FactionKey.OgreKingdoms, "Rhinox Chariot");

        // Guard the premise: the Chariot troop type grants D6.
        Assert.Equal("D6", unit.BaseModel.TroopType.GrantedRules.ImpactHitsRoll);
        Assert.Equal("D3", ImpactHitFormula.For(new UnitConfiguration(unit)).Dice);
    }

    [Theory]
    [InlineData(FactionKey.OrcsAndGoblins, "Pump Wagon", "2D6")]
    [InlineData(FactionKey.DaemonsOfChaos, "Exalted Seeker Chariot", "3D6")]
    public async Task AChariotsOwnImpactHits_AreTheOnesItRolls(FactionKey faction, string name, string dice)
    {
        var config = new UnitConfiguration(await Entry(faction, name));
        var formula = ImpactHitFormula.For(config);

        Assert.Equal(dice, formula.Dice);
        // Rolled, not the 1 an expression the grammar cannot read gets: more than one D6 could give.
        var rng = new Random(11);
        Assert.Contains(Enumerable.Range(0, 1_000).Select(_ => formula.Roll(rng)), h => h > 6 * formula.FrontRank);
    }

    // ─── Impact Hits the book scopes to the mount ──────────────────

    [Theory]
    [InlineData(FactionKey.Lizardmen, "Lord Mazdamundi", "D6+1")]
    [InlineData(FactionKey.OgreKingdoms, "Ghark Ironskin", "D3")]
    public async Task ImpactHitsScopedToTheMount_AreRolled(FactionKey faction, string name, string dice)
    {
        // "Impact Hits (D6+1) (Zlaaq only)", "Impact Hits (D3) (Iron Rhinox only)": the mount's, not the unit's.
        var config = new UnitConfiguration(await Entry(faction, name)) { ModelCount = 1, Frontage = 1 };
        var formula = ImpactHitFormula.For(config);

        Assert.Null(config.EffectiveSpecialRules.ImpactHitsRoll);
        Assert.Equal(dice, formula.Dice);
        Assert.Equal(dice, formula.Text);
    }

    [Fact]
    public async Task ChargingMazdamundi_ImpactsAtZlaaqsStrength()
    {
        // D6+1 hits (4.5 on average): at Zlaaq's S6 vs T6 half wound, 2.25; at Mazdamundi's S3 0.625.
        var mazdamundi = new UnitConfiguration(await Entry(FactionKey.Lizardmen, "Lord Mazdamundi"))
            { ModelCount = 1, Frontage = 1 };
        Assert.Equal((6, 3), (mazdamundi.BodyProfile.S, mazdamundi.PrimaryProfile.S));

        var resolver = new AttackResolver(TestHelpers.Repo);
        var target = new UnitConfiguration(TestHelpers.MakeUnit(t: 6, unitSize: "20"))
            { ModelCount = 20, Frontage = 5 };
        int targetArmour = resolver.ComputeBaseArmour(target);
        var context = new CombatContext { Charge = ChargeState.AttackerCharged, CombatRound = 1 };

        const int iterations = 2_000;
        long wounds = 0;
        for (int seed = 0; seed < iterations; seed++)
            wounds += resolver.ResolveImpactHits(mazdamundi, target, context, new Random(seed), targetArmour);

        TestHelpers.AssertRate((double)wounds / iterations, 1.95, 2.55, "Mazdamundi impact wounds");
    }

    /// <summary>
    /// The Stegadon War-Spear (Lizardmen) gives its bearer's mount Impact Hits (2D6+1), but only in
    /// a magic item's description, which no unit's rules carry; stated on a Chariot, it is rolled
    /// in place of the type's D6.
    /// </summary>
    [Fact]
    public void ImpactHitsOf2D6Plus1_RollTwoDiceAndAddOne()
    {
        var config = new UnitConfiguration(TestHelpers.MakeUnit(
            troopType: "Chariot (Armour Save 5+)", unitSize: "1", specialRules: "Impact Hits (2D6+1)"))
            { ModelCount = 1, Frontage = 1 };
        var formula = ImpactHitFormula.For(config);
        var rng = new Random(3);

        Assert.Equal("2D6+1", formula.Dice);
        Assert.All(Enumerable.Range(0, 1_000).Select(_ => formula.Roll(rng)), h => Assert.InRange(h, 3, 13));
    }
}
