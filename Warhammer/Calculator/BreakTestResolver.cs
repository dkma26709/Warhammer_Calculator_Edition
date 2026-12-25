using Warhammer.Calculator.Models;
using Warhammer.Models.Domain;

namespace Warhammer.Calculator;

public enum BreakTestOutcome
{
    Passed,
    Failed,
    Unbreakable,
    UnstableWounds
}

public struct BreakTestResult
{
    public BreakTestOutcome Outcome;
    public int UnstableWoundsDealt;
}

public static class BreakTestResolver
{
    /// <summary>
    /// Resolve a break test for the losing side of a combat round.
    /// </summary>
    /// <param name="crDifference">How much this side lost by (positive = lost).</param>
    /// <param name="leadership">Unit's base Leadership value.</param>
    /// <param name="rules">Unit's effective special rules.</param>
    /// <param name="unitRanks">This unit's complete ranks after the first (post-casualty), as <see cref="UnitConfiguration.SteadfastRanks"/> counts them.</param>
    /// <param name="opponentRanks">The opponent's complete ranks after the first, counted the same way.</param>
    /// <param name="rng">Random number generator.</param>
    public static BreakTestResult Resolve(
        int crDifference,
        int leadership,
        ParsedSpecialRules rules,
        int unitRanks,
        int opponentRanks,
        Random rng)
    {
        // DAEMONIC INSTABILITY "replaces Unstable where applicable", and Unbreakable does not spare the test
        if (rules.DaemonicInstability)
        {
            int failedBy = RollLeadership(rules, rng) - Target(crDifference, leadership, rules, unitRanks, opponentRanks);
            return failedBy > 0
                ? new BreakTestResult { Outcome = BreakTestOutcome.UnstableWounds, UnstableWoundsDealt = failedBy }
                : new BreakTestResult { Outcome = BreakTestOutcome.Passed };
        }

        // Unbreakable (but not Unstable): auto-pass, no roll
        if (rules.Unbreakable && !rules.IsUnstable)
            return new BreakTestResult { Outcome = BreakTestOutcome.Unbreakable };

        // Unstable (Ethereal models are too): doesn't take a break test, instead takes wounds equal to CR difference
        if (rules.IsUnstable)
        {
            bool steadfast = rules.Stubborn || unitRanks > opponentRanks;
            int wounds = crDifference;

            // Unstable: "If an Unstable unit would normally be eligible to be Steadfast, they
            // instead suffer 1 less Wound than they would normally do."
            if (steadfast)
                wounds -= 1;

            // Indomitable stacks on top of that: it reduces the wounds the unit "normally would"
            // suffer, and the steadfast reduction is part of what it normally would suffer.
            if (rules.Indomitable)
                wounds -= 1;

            return new BreakTestResult
            {
                Outcome = BreakTestOutcome.UnstableWounds,
                UnstableWoundsDealt = Math.Max(0, wounds)
            };
        }

        int target = Target(crDifference, leadership, rules, unitRanks, opponentRanks);
        return new BreakTestResult
        {
            Outcome = RollLeadership(rules, rng) <= target ? BreakTestOutcome.Passed : BreakTestOutcome.Failed
        };
    }

    // The Leadership to roll against: unmodified when Stubborn or Steadfast; characteristics "cannot go below 0".
    private static int Target(int crDifference, int leadership, ParsedSpecialRules rules, int unitRanks, int opponentRanks)
    {
        bool isSteadfast = rules.Stubborn || unitRanks > opponentRanks;
        return isSteadfast ? leadership : Math.Max(0, leadership - crDifference);
    }

    private static int RollLeadership(ParsedSpecialRules rules, Random rng)
    {
        if (!rules.ColdBlooded) return rng.Next(1, 7) + rng.Next(1, 7);

        // Roll 3d6, drop highest
        int d1 = rng.Next(1, 7);
        int d2 = rng.Next(1, 7);
        int d3 = rng.Next(1, 7);
        return d1 + d2 + d3 - Math.Max(d1, Math.Max(d2, d3));
    }
}
