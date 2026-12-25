using System.Globalization;
using System.Text.RegularExpressions;

namespace Warhammer.Calculator;

/// <summary>
/// A dice expression as the books write it, <c>[N]D&lt;sides&gt;[+|-M]</c>: "D6", "2D6", "3D6",
/// "D3+1", "2D6+1", "D6-1". A plain number is a fixed count, not a dice expression.
/// </summary>
/// <param name="Count">How many dice are rolled.</param>
/// <param name="Sides">The sides of each die.</param>
/// <param name="Modifier">Added to the dice's total; negative to subtract.</param>
public readonly record struct DiceExpression(int Count, int Sides, int Modifier)
{
    // ASCII digits only: \d would also accept other scripts' digits, which no book prints.
    private static readonly Regex Pattern = new(
        @"^([0-9]*)D([0-9]+)(?:([+-])([0-9]+))?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // Far past any book's dice, and low enough that an imported override can neither loop for long nor overflow.
    private const int MaxCount = 100;
    private const int MaxSides = 100;
    private const int MaxModifier = 100;

    /// <summary>Reads an expression, ignoring case and surrounding whitespace.</summary>
    public static bool TryParse(string? text, out DiceExpression expression)
    {
        expression = default;
        if (text is null) return false;

        var match = Pattern.Match(text.Trim());
        if (!match.Success) return false;

        int count = 1;
        if (match.Groups[1].Length > 0 && !TryParseNumber(match.Groups[1].Value, out count)) return false;
        if (!TryParseNumber(match.Groups[2].Value, out int sides)) return false;

        int modifier = 0;
        if (match.Groups[3].Success)
        {
            if (!TryParseNumber(match.Groups[4].Value, out modifier)) return false;
            if (match.Groups[3].Value == "-") modifier = -modifier;
        }

        if (count < 1 || sides < 1) return false;
        if (count > MaxCount || sides > MaxSides || Math.Abs(modifier) > MaxModifier) return false;
        expression = new DiceExpression(count, sides, modifier);
        return true;
    }

    private static bool TryParseNumber(string digits, out int value) =>
        int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    /// <summary>
    /// Rolls the dice in order, then adds the modifier, never below 0: a D3-2 cannot give wounds back.
    /// One die is one <c>rng.Next</c>, so a D6, D3, 2D6 or D6+1 draws from <paramref name="rng"/>
    /// as the hand-written rolls before it did.
    /// </summary>
    public int Roll(Random rng)
    {
        int total = Modifier;
        for (int i = 0; i < Count; i++)
            total += rng.Next(1, Sides + 1);
        return Math.Max(total, 0);
    }

    /// <summary>The most it can roll: 6 for a D6, 4 for a D3+1.</summary>
    public int Maximum => Math.Max(Count * Sides + Modifier, 0);

    /// <summary>
    /// The sum of <paramref name="n"/> independent rolls of this expression: three models' D3 are
    /// 3D3, two models' D6+1 are 2D6+2.
    /// </summary>
    public DiceExpression Times(int n)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(n, 1);
        return new DiceExpression(Count * n, Sides, Modifier * n);
    }

    /// <summary>As the books write it: "D6" for one die, "2D6+2", "D6-1".</summary>
    public override string ToString()
    {
        var dice = Count == 1 ? $"D{Sides}" : $"{Count}D{Sides}";
        // Built by hand rather than formatted: some cultures write a negative number with U+2212.
        return Modifier switch
        {
            > 0 => $"{dice}+{Modifier}",
            < 0 => $"{dice}-{-Modifier}",
            _ => dice,
        };
    }
}
