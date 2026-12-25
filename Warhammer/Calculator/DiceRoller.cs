using System.Collections.Concurrent;

namespace Warhammer.Calculator;

/// <summary>
/// Shared dice rolling utility for expressions like "D6", "D3+1", "2D6", "3D6" or "2D6+1"
/// (see <see cref="DiceExpression"/>).
/// </summary>
public static class DiceRoller
{
    // Each expression is parsed once, not on every roll of the simulation loop; tests roll in parallel.
    private static readonly ConcurrentDictionary<string, DiceExpression?> Parsed = new();

    public static int Roll(string expr, Random rng) =>
        // An expression the grammar cannot read counts as 1, as it always has: a stray value in
        // the data costs the unit its roll, not the simulation.
        Parsed.GetOrAdd(expr, Parse) is { } dice ? dice.Roll(rng) : 1;

    /// <summary>The most <see cref="Roll"/> can give: 1 for an expression the grammar cannot read, 0 for none.</summary>
    public static int Maximum(string? expr) =>
        expr is null ? 0 : Parsed.GetOrAdd(expr, Parse) is { } dice ? dice.Maximum : 1;

    private static DiceExpression? Parse(string expr) =>
        DiceExpression.TryParse(expr, out var dice) ? dice : null;
}
