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
    public static FleeResult Resolve(bool fleerHasSwiftstride, bool pursuerHasSwiftstride, Random rng)
    {
        int fleeDistance = fleerHasSwiftstride ? Roll2D6RerollingOnes(rng) : Roll2D6(rng);
        int pursueDistance = pursuerHasSwiftstride ? Roll2D6RerollingOnes(rng) : Roll2D6(rng);

        return pursueDistance >= fleeDistance ? FleeResult.Caught : FleeResult.Escaped;
    }

    private static int Roll2D6(Random rng) => rng.Next(1, 7) + rng.Next(1, 7);

    // SWIFTSTRIDE: "may re-roll 1's" for the distance, which fleeing and pursuing both want long.
    private static int Roll2D6RerollingOnes(Random rng) => RollD6RerollingOne(rng) + RollD6RerollingOne(rng);

    private static int RollD6RerollingOne(Random rng)
    {
        int die = rng.Next(1, 7);
        return die == 1 ? rng.Next(1, 7) : die;
    }
}
