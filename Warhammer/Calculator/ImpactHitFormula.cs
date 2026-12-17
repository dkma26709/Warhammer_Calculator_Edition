using Warhammer.Models.Domain;

namespace Warhammer.Calculator;

/// <summary>
/// How many impact hits a charging unit delivers: a fixed count per front-rank model, or a roll
/// made separately for each front-rank model and summed, as WAR's IMPACT HITS rule has it ("always
/// roll separately for each model"), with Ogre Charge raising it to one per model.
/// The engine rolls it and the Matchup band states it, so the two cannot disagree.
/// </summary>
/// <param name="PerModel">A fixed count per front-rank model; it wins over a roll.</param>
/// <param name="Dice">Each model's roll, e.g. "D6+1", where no fixed count is set.</param>
/// <param name="FrontRank">Models in the front rank.</param>
/// <param name="OgreCharge">At least one hit per front-rank model.</param>
public sealed record ImpactHitFormula(int? PerModel, string? Dice, int FrontRank, bool OgreCharge)
{
    /// <summary>
    /// The unit's formula, from its effective rules, a troop type's included, or else from the
    /// rules the book scopes to its mount: "Impact Hits (D6+1) (Zlaaq only)". Ogre Charge is the unit's.
    /// </summary>
    public static ImpactHitFormula For(UnitConfiguration unit)
    {
        var rules = unit.EffectiveSpecialRules;
        var impact = rules.ImpactHits.HasValue || rules.ImpactHitsRoll != null ? rules : unit.MountSpecialRules;
        return new ImpactHitFormula(
            impact.ImpactHits,
            impact.ImpactHits.HasValue ? null : impact.ImpactHitsRoll,
            unit.ModelsInFrontRank,
            rules.OgreCharge);
    }

    /// <summary>The hits one charge delivers.</summary>
    public int Roll(Random rng)
    {
        int hits = PerModel is { } count ? count * FrontRank
            : Dice != null ? RollEachModel(Dice, rng)
            : 0;
        return OgreCharge ? Math.Max(hits, FrontRank) : hits;
    }

    // Each model rolls its own dice, drawing from rng exactly as rolling Times(FrontRank) would.
    private int RollEachModel(string dice, Random rng)
    {
        int hits = 0;
        for (int model = 0; model < FrontRank; model++)
            hits += DiceRoller.Roll(dice, rng);
        return hits;
    }

    /// <summary>
    /// The count as the band states it, the front rank's rolls summed in dice notation: "2", "D6",
    /// "3D3" (three models' D3) or "2D6+2" (two models' D6+1); null when there are none.
    /// A roll states no Ogre Charge floor: every Impact Hits roll in WAR's data is at least 1 a
    /// model. A roll that could come up 0, a D6-1, would need one.
    /// </summary>
    public string? Text
    {
        get
        {
            if (PerModel is null && Dice != null && FrontRank > 0)
            {
                if (FrontRank == 1) return Dice;
                return DiceExpression.TryParse(Dice, out var dice)
                    ? dice.Times(FrontRank).ToString()
                    : $"{FrontRank}×({Dice})";
            }

            int hits = (PerModel ?? 0) * FrontRank;
            if (OgreCharge) hits = Math.Max(hits, FrontRank);
            return hits > 0 ? hits.ToString() : null;
        }
    }
}
