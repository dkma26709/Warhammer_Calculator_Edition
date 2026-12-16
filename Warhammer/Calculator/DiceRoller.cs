namespace Warhammer.Calculator;

/// <summary>
/// Shared dice rolling utility for expressions like "D6", "D3+1", "2D6", "3D6" or "2D6+1"
/// (see <see cref="DiceExpression"/>).
/// </summary>
public static class DiceRoller
{
    public static int Roll(string expr, Random rng) =>
        // An expression the grammar cannot read counts as 1, as it always has: a stray value in
        // the data costs the unit its roll, not the simulation.
        DiceExpression.TryParse(expr, out var dice) ? dice.Roll(rng) : 1;
}
