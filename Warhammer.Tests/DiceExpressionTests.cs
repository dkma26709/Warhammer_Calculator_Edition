using Warhammer.Calculator;
using Warhammer.Models.Domain;

namespace Warhammer.Tests;

/// <summary>
/// The dice grammar, <c>[N]D&lt;sides&gt;[+|-M]</c>, that <see cref="DiceRoller"/> rolls and the
/// Matchup band states impact hits in.
/// </summary>
public class DiceExpressionTests
{
    // ─── Parsing ────────────────────────────────────────────────────

    [Theory]
    [InlineData("D6", 1, 6, 0)]
    [InlineData("D3", 1, 3, 0)]
    [InlineData("2D6", 2, 6, 0)]
    [InlineData("3D6", 3, 6, 0)]
    [InlineData("D6+1", 1, 6, 1)]
    [InlineData("D3+1", 1, 3, 1)]
    [InlineData("2D6+1", 2, 6, 1)]
    [InlineData("D6+2", 1, 6, 2)]
    [InlineData("D6-1", 1, 6, -1)]
    [InlineData("d6", 1, 6, 0)]
    [InlineData(" 2d6+1 ", 2, 6, 1)]
    public void TryParse_ReadsCountSidesAndModifier(string text, int count, int sides, int modifier)
    {
        Assert.True(DiceExpression.TryParse(text, out var dice));
        Assert.Equal(new DiceExpression(count, sides, modifier), dice);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("6")]
    [InlineData("D")]
    [InlineData("X6")]
    [InlineData("D6+")]
    public void TryParse_RejectsWhatIsNotADiceExpression(string? text)
    {
        Assert.False(DiceExpression.TryParse(text, out _));
    }

    // An imported list's overrides reach the parser: a 2^31-die loop, or a D2147483647 whose
    // sides + 1 overflows, must not.
    [Theory]
    [InlineData("2147483647D6")]
    [InlineData("D2147483647")]
    [InlineData("101D6")]
    [InlineData("D101")]
    [InlineData("D6+101")]
    [InlineData("D6-101")]
    public void TryParse_RejectsMoreThanAHundred(string text)
    {
        Assert.False(DiceExpression.TryParse(text, out _));
    }

    [Theory]
    [InlineData("100D6", 100, 6, 0)]
    [InlineData("D100", 1, 100, 0)]
    [InlineData("D6+100", 1, 6, 100)]
    [InlineData("D6-100", 1, 6, -100)]
    public void TryParse_AcceptsUpToAHundred(string text, int count, int sides, int modifier)
    {
        Assert.True(DiceExpression.TryParse(text, out var dice));
        Assert.Equal(new DiceExpression(count, sides, modifier), dice);
    }

    // ─── Sums and text ──────────────────────────────────────────────

    [Theory]
    [InlineData("D6", 1, "D6")]
    [InlineData("D3", 3, "3D3")]
    [InlineData("D6+1", 2, "2D6+2")]
    [InlineData("2D6", 3, "6D6")]
    [InlineData("D6-1", 2, "2D6-2")]
    [InlineData("2D6+1", 1, "2D6+1")]
    public void Times_IsTheSumOfThatManyRolls(string text, int n, string expected)
    {
        Assert.True(DiceExpression.TryParse(text, out var dice));
        Assert.Equal(expected, dice.Times(n).ToString());
    }

    // ─── Rolling ────────────────────────────────────────────────────

    [Fact]
    public void ThreeD6_RollsThreeDice()
    {
        var rng = new Random(42);
        var rolls = Enumerable.Range(0, 1_000).Select(_ => DiceRoller.Roll("3D6", rng)).ToList();

        Assert.All(rolls, r => Assert.InRange(r, 3, 18));
        Assert.Contains(rolls, r => r > 6);
    }

    [Fact]
    public void TwoD6PlusOne_RollsTwoDiceAndAddsOne()
    {
        var rng = new Random(42);
        var rolls = Enumerable.Range(0, 1_000).Select(_ => DiceRoller.Roll("2D6+1", rng)).ToList();

        Assert.All(rolls, r => Assert.InRange(r, 3, 13));
        Assert.Contains(rolls, r => r > 7);
    }

    [Fact]
    public void D3Minus2_NeverRollsBelowZero()
    {
        // A negative roll would hand wounds back through Multiple Wounds.
        var rng = new Random(5);
        var rolls = Enumerable.Range(0, 1_000).Select(_ => DiceRoller.Roll("D3-2", rng)).ToList();

        Assert.All(rolls, r => Assert.InRange(r, 0, 1));
        Assert.Contains(rolls, r => r == 0);
    }

    [Fact]
    public void AnExpressionTheGrammarCannotRead_RollsOne()
    {
        Assert.Equal(1, DiceRoller.Roll("see below", new Random(1)));
    }

    // ─── WAR's own values ───────────────────────────────────────────

    /// <summary>
    /// Every roll a WAR unit carries — its own, its troop type's and its mount's — is one the
    /// grammar reads, so none silently rolls 1.
    /// </summary>
    [Fact]
    public async Task EveryRollInWarData_IsADiceExpression()
    {
        var repo = TestHelpers.Repo;
        var unreadable = new List<string>();
        int rolls = 0;

        foreach (var faction in repo.AllFactions)
        {
            foreach (var unit in await repo.GetUnitsAsync(faction))
            {
                var sets = new List<(string Whose, ParsedSpecialRules Rules)>
                    { ("unit", new UnitConfiguration(unit).EffectiveSpecialRules) };
                if (unit.Mount is { } mount) sets.Add(("mount", mount.SpecialRules));

                foreach (var (whose, rules) in sets)
                {
                    foreach (var (rule, roll) in Rolls(rules))
                    {
                        rolls++;
                        if (!DiceExpression.TryParse(roll, out _))
                            unreadable.Add($"{faction} {unit.Name} ({whose}): {rule} ({roll})");
                    }
                }
            }
        }

        Assert.True(rolls > 0, "the premise: WAR's units carry rolls");
        Assert.Empty(unreadable);
    }

    private static IEnumerable<(string Rule, string Roll)> Rolls(ParsedSpecialRules rules)
    {
        if (rules.ImpactHitsRoll is { } impact) yield return ("Impact Hits", impact);
        if (rules.StompRoll is { } stomp) yield return ("Stomp", stomp);
        if (rules.MultipleWoundsRoll is { } wounds) yield return ("Multiple Wounds", wounds);
        if (rules.RandomAttacksRoll is { } attacks) yield return ("Random Attacks", attacks);
    }
}
