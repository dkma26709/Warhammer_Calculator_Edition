namespace Warhammer.Calculator;

public enum FleeResult { Caught, Escaped }

public static class FleeAndPursueResolver
{
    /// <summary>
    /// Resolve flee vs pursue after a unit breaks.
    /// If pursue distance >= flee distance, the broken unit is caught and destroyed.
    /// </summary>
    /// <param name="fleerHasSwiftstride">Whether the fleeing unit has Swiftstride (from rules or troop type).</param>
    /// <param name="pursuerHasSwiftstride">Whether the pursuing unit has Swiftstride.</param>
    /// <param name="rng">Random number generator.</param>
    /// <param name="pursuerRerollsLowest">Whether the pursuing unit has the Mark of Slaanesh.</param>
    public static FleeResult Resolve(bool fleerHasSwiftstride, bool pursuerHasSwiftstride, Random rng, bool pursuerRerollsLowest = false)
    {
        int fleeDistance = RollDistance(fleerHasSwiftstride, rerollsLowest: false, rng);
        int pursueDistance = RollDistance(pursuerHasSwiftstride, pursuerRerollsLowest, rng);

        return pursueDistance >= fleeDistance ? FleeResult.Caught : FleeResult.Escaped;
    }

    private static int RollDistance(bool swiftstride, bool rerollsLowest, Random rng)
    {
        var (first, firstRerolled) = RollDie(swiftstride, rng);
        var (second, secondRerolled) = RollDie(swiftstride, rng);
        if (!rerollsLowest) return first + second;

        // Mark of Slaanesh: "may re-roll the lowest dice", worth it on 3 or less; no die is re-rolled twice, so of two equal ones the other.
        bool firstIsLowest = first < second || (first == second && !firstRerolled);
        var (lowest, highest, rerolled) = firstIsLowest ? (first, second, firstRerolled) : (second, first, secondRerolled);
        return highest + (lowest <= 3 && !rerolled ? rng.Next(1, 7) : lowest);
    }

    // SWIFTSTRIDE: "may re-roll 1's" for the distance, which fleeing and pursuing both want long.
    private static (int Die, bool Rerolled) RollDie(bool rerollsOne, Random rng)
    {
        int die = rng.Next(1, 7);
        return rerollsOne && die == 1 ? (rng.Next(1, 7), true) : (die, false);
    }
}
