using Warhammer.Models.Domain;

namespace Warhammer.Calculator;

/// <summary>
/// How many impact hits a charging unit delivers: a fixed count per front-rank model, or a roll
/// made once and multiplied by the front rank, with Ogre Charge raising it to one per model.
/// The engine rolls it and the Matchup band states it, so the two cannot disagree.
/// </summary>
/// <param name="PerModel">A fixed count per front-rank model; it wins over a roll.</param>
/// <param name="Dice">The roll, e.g. "D6+1", where no fixed count is set.</param>
/// <param name="FrontRank">Models in the front rank.</param>
/// <param name="OgreCharge">At least one hit per front-rank model.</param>
public sealed record ImpactHitFormula(int? PerModel, string? Dice, int FrontRank, bool OgreCharge)
{
    /// <summary>The unit's formula, from its effective rules, a troop type's included.</summary>
    public static ImpactHitFormula For(UnitConfiguration unit)
    {
        var rules = unit.EffectiveSpecialRules;
        return new ImpactHitFormula(
            rules.ImpactHits,
            rules.ImpactHits.HasValue ? null : rules.ImpactHitsRoll,
            unit.ModelsInFrontRank,
            rules.OgreCharge);
    }

    /// <summary>The hits one charge delivers.</summary>
    public int Roll(Random rng)
    {
        int hits = PerModel is { } count ? count * FrontRank
            : Dice != null ? DiceRoller.Roll(Dice, rng) * FrontRank
            : 0;
        return OgreCharge ? Math.Max(hits, FrontRank) : hits;
    }

    /// <summary>
    /// The count as the band states it: "2", "D6", "D3×3" or "(D6+1)×2"; null when there are none.
    /// A roll needs no Ogre Charge floor, since every roll is at least 1.
    /// </summary>
    public string? Text
    {
        get
        {
            if (PerModel is null && Dice != null && FrontRank > 0)
            {
                if (FrontRank == 1) return Dice;
                bool modified = Dice.Contains('+') || Dice.Contains('-');
                return $"{(modified ? $"({Dice})" : Dice)}×{FrontRank}";
            }

            int hits = (PerModel ?? 0) * FrontRank;
            if (OgreCharge) hits = Math.Max(hits, FrontRank);
            return hits > 0 ? hits.ToString() : null;
        }
    }
}
