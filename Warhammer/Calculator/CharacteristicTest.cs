namespace Warhammer.Calculator;

/// <summary>
/// CHARACTERISTIC TESTS: a D6 against the characteristic, passed on a score equal to it or less.
/// A natural 6 always fails and a natural 1 always passes, but a characteristic of 0 or "-" always fails.
/// </summary>
public static class CharacteristicTest
{
    /// <summary>Whether a D6 score of <paramref name="roll"/> passes a test against <paramref name="characteristic"/>.</summary>
    public static bool Passes(int roll, int? characteristic) =>
        characteristic is > 0 && roll != 6 && (roll == 1 || roll <= characteristic);

    /// <summary>Rolls a D6 and takes the test against <paramref name="characteristic"/>.</summary>
    public static bool Roll(int? characteristic, Random rng) => Passes(rng.Next(1, 7), characteristic);
}
