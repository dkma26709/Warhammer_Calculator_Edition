namespace Warhammer.Calculator.Models;

/// <summary>
/// Which dice of one roll are re-rolled. One value for each roll, as RE-ROLL has it: "no single dice can normally be
/// re-rolled more than once, regardless of the source of the re-roll".
/// </summary>
public enum RerollKind
{
    None,
    Ones,
    Failures,
    Successes
}
