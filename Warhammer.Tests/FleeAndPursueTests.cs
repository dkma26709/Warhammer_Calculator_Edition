using Warhammer.Calculator;

namespace Warhammer.Tests;

public class FleeAndPursueTests
{
    private const int Iterations = 5_000;

    private static double CaughtRate(bool fleerSwift, bool pursuerSwift)
    {
        int caught = 0;
        for (int seed = 0; seed < Iterations; seed++)
        {
            var result = FleeAndPursueResolver.Resolve(fleerSwift, pursuerSwift, new Random(seed));
            if (result == FleeResult.Caught) caught++;
        }
        return (double)caught / Iterations;
    }

    [Fact]
    public void BothNormal_CaughtRateAround50Percent()
    {
        // Both roll 2d6. P(pursue >= flee) ≈ 50%
        double rate = CaughtRate(fleerSwift: false, pursuerSwift: false);
        TestHelpers.AssertRate(rate, 0.43, 0.57, "Both 2d6 caught rate");
    }

    // SWIFTSTRIDE: "may re-roll 1's when determining the result of the distance they move".
    [Fact]
    public void SwiftPursuerVsNormalFleer_HigherCatchRate()
    {
        // Pursuer rolls 2d6 re-rolling 1s (avg ~7.8) vs fleer 2d6 (avg 7): caught 65.7%
        double rate = CaughtRate(fleerSwift: false, pursuerSwift: true);
        TestHelpers.AssertRate(rate, 0.63, 0.69, "Swift pursuer caught rate");
    }

    [Fact]
    public void NormalPursuerVsSwiftFleer_LowerCatchRate()
    {
        // Pursuer 2d6 (avg 7) vs fleer 2d6 re-rolling 1s (avg ~7.8): caught 45.9%, against 55.6% both normal
        double rate = CaughtRate(fleerSwift: true, pursuerSwift: false);
        TestHelpers.AssertRate(rate, 0.43, 0.49, "Swift fleer caught rate");
    }

    [Fact]
    public void BothSwift_CaughtRateAround50Percent()
    {
        // Both roll 2d6 re-rolling 1s. Same distribution, ties to the pursuer → 56.5%
        double rate = CaughtRate(fleerSwift: true, pursuerSwift: true);
        TestHelpers.AssertRate(rate, 0.535, 0.595, "Both swift caught rate");
    }
}
