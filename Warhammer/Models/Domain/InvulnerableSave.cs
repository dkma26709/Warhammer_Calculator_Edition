namespace Warhammer.Models.Domain;

/// <summary>
/// WAR's INVULNERABLE SAVES — Magical Wards, Regeneration, Parry and Dodge alike — as D6 scores, 7 or more being no save.
/// </summary>
/// <remarks>
/// They "may be combined with other invulnerable saves as normal" — like armour saves, each contributing 7 minus its
/// value — but "no model may have an invulnerable save better than 4+ by combining multiple invulnerable saves
/// regardless of source". The rulebook's own example: two 6+ saves and a 5+ give 4+.
/// <para>
/// A single save keeps its listed value however good it is — "this does not stop single invulnerable saves from being
/// used, such as a model having a listed 2+ or 3+" — and the player "may choose which invulnerable saves are used in
/// any given situation", so the answer is the better of the best single save and the capped combination. Without that,
/// adding a 6+ to a listed 2+ would make the model worse.
/// </para>
/// <para>
/// Folding pairwise loses track of how many saves contributed, but only once the result has already reached the 4+
/// floor, where no further combining can improve it — so the fold gives the same answer as combining every save at once.
/// The overloads fold without allocating, for the per-attack path.
/// </para>
/// </remarks>
public static class InvulnerableSave
{
    /// <summary>No save: a D6 never rolls this.</summary>
    public const int None = 7;

    /// <summary>Combining saves can never produce a save better than this.</summary>
    public const int CombinedFloor = 4;

    /// <summary>Two invulnerable saves combined, capped at 4+ by combining; a single better one stands.</summary>
    public static int Combine(int a, int b)
    {
        if (a >= None) return b;
        if (b >= None) return a;

        int combined = Math.Max(CombinedFloor, None - ((None - a) + (None - b)));
        return Math.Min(Math.Min(a, b), combined);
    }

    /// <summary>Three invulnerable saves combined (see <see cref="Combine(int, int)"/>).</summary>
    public static int Combine(int a, int b, int c) => Combine(Combine(a, b), c);

    /// <summary>Four invulnerable saves combined (see <see cref="Combine(int, int)"/>).</summary>
    public static int Combine(int a, int b, int c, int d) => Combine(Combine(a, b, c), d);
}
