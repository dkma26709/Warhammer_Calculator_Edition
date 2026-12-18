using System.Text.RegularExpressions;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;

namespace Warhammer.Models.Domain;

/// <summary>
/// A fully-resolved army book unit entry — the template for what can be fielded.
/// Composed of one or more <see cref="Model"/>s plus unit-level data.
/// Immutable — user configuration lives in <see cref="UnitConfiguration"/>.
/// </summary>
public sealed record Unit
{
    /// <summary>Unit name as it appears in the army book.</summary>
    public required string Name { get; init; }

    /// <summary>Which faction this unit belongs to.</summary>
    public required FactionKey Faction { get; init; }

    /// <summary>Army book category (Lords, Heroes, Core, etc.).</summary>
    public required UnitCategory Category { get; init; }

    /// <summary>The regular trooper or character model.</summary>
    public required Model BaseModel { get; init; }

    /// <summary>
    /// The second profile's model when it fights (see <see cref="MountRole"/>): a mount, or a
    /// chariot's or crewed monster's crew, which fights in the body's place where the body has no
    /// attacks (<see cref="UnitConfiguration.CrewFightsAsRider"/>). Null exactly when <see cref="MountRole"/> is None.
    /// </summary>
    public Model? Mount { get; init; }

    /// <summary>What <see cref="Mount"/> is to the priced model; set by <see cref="UnitConfiguration.ResolveMountRole"/>.</summary>
    public MountRole MountRole { get; init; }

    /// <summary>
    /// The second profile <see cref="UnitConfiguration.ResolveProfiles"/> picks, whether or not it
    /// fights: a mount or crew, but also a handler or an alternative profile, which the roster
    /// still prints. Null when the entry has one profile. Whether it fights is <see cref="Mount"/>.
    /// </summary>
    public ProfileEntry? SecondProfile { get; init; }

    /// <summary>Base width in mm (parsed from baseSize field).</summary>
    public required int BaseWidthMm { get; init; }

    /// <summary>Available options (equipment, command, mount, magic items, etc.).</summary>
    public required IReadOnlyList<UnitOption> Options { get; init; }

    /// <summary>Minimum unit size (from unitSize field). Characters default to 1.</summary>
    public required int MinUnitSize { get; init; }

    /// <summary>Maximum unit size, if specified.</summary>
    public int? MaxUnitSize { get; init; }

    /// <summary>Points cost per model (base cost before upgrades).</summary>
    public required double BaseModelCost { get; init; }

    /// <summary>Pre-computed command group availability and costs.</summary>
    public required CommandAvailability Command { get; init; }

    /// <summary>Points limit for magic item selection (null if not a magic item bearer).</summary>
    public int? MagicItemAllowance { get; init; }

    /// <summary>Wizard level (null if not a wizard).</summary>
    public int? WizardLevel { get; init; }

    /// <summary>
    /// True when, as Battle Standard Bearer, the model may also carry a magic standard with no
    /// points limit, on top of its magic items (WAR, where the unit's note says so).
    /// </summary>
    public bool BattleStandardMagicStandard { get; init; }

    /// <summary>
    /// Full armour lookup table for resolving equipment upgrades.
    /// Set by the repository — contains all armour types, not just this unit's base equipment.
    /// </summary>
    public required IReadOnlyDictionary<ArmourKey, Armour> AvailableArmour { get; init; }

    /// <summary>The raw <see cref="UnitEntry"/> from JSON.</summary>
    public required UnitEntry RawEntry { get; init; }

    /// <summary>
    /// The magic item budget an entry may spend. An army book prints one options block for a
    /// page of entries, so a Captain's allowance and a General's both land on both units; the
    /// name on the line is what separates them. An unnamed allowance belongs to whoever holds
    /// it. When only a neighbour's allowances are present, take the smallest — the entry can
    /// still be equipped, without handing it a budget the book never gave it.
    /// </summary>
    public static int? ResolveMagicItemAllowance(string entryName, IEnumerable<UnitOption>? options)
    {
        var allowances = options?
            .Where(o => o.IsType(OptionType.MagicItems))
            .ToList();
        if (allowances is null || allowances.Count == 0)
            return null;

        var mine = allowances.FirstOrDefault(o =>
            string.Equals(o.AppliesTo?.Trim(), entryName.Trim(), StringComparison.OrdinalIgnoreCase));
        if (mine != null)
            return mine.PointsLimit;

        var unnamed = allowances.FirstOrDefault(o => o.AppliesTo is null);
        if (unnamed != null)
            return unnamed.PointsLimit;

        return allowances.Min(o => o.PointsLimit);
    }

    private static readonly Regex BattleStandardMagicStandardNote = new(
        @"\bBattle\s+Standard\s+Bearer\s+can\s+have\s+a\s+magic\s+(?:standard|banner)\s+with\s+no\s+points\s+limit" +
        @"\s+in\s+addition\s+to\s+any\s+other\s+magic\s+items\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Whether the entry's BSB may carry a magic standard (or "magic banner") with no points limit
    /// in addition to any other magic items: only in WAR, where the unit's own note prints that
    /// rule. wap-v3 prints the same sentence but is out of scope, and the 25-point wording
    /// (Bloodmaster, Crypt Ghast) does not match.
    /// </summary>
    public static bool ResolveBattleStandardMagicStandard(string system, string? notes) =>
        system == GameSystems.War && notes is not null && BattleStandardMagicStandardNote.IsMatch(notes);
}

/// <summary>
/// Pre-computed command group availability and costs for a unit.
/// </summary>
public sealed record CommandAvailability
{
    public static CommandAvailability None { get; } = new();

    public bool CanHaveChampion { get; init; }
    public double ChampionCost { get; init; }
    public bool CanHaveMusician { get; init; }
    public double MusicianCost { get; init; }
    public bool CanHaveStandardBearer { get; init; }
    public double StandardBearerCost { get; init; }
}

/// <summary>What a unit's second profile is to its priced model, and so whether it fights.</summary>
public enum MountRole
{
    /// <summary>It does not fight: no second profile, or an unridden monster's handler or alternative profile.</summary>
    None,

    /// <summary>The priced model rides it: a cavalry mount, a character's monster, Settra's Chariot of the Gods.</summary>
    Mount,

    /// <summary>
    /// It rides, crews or draws the priced model: a chariot's crew, a crewed monster's, a Beer
    /// Cart's pony. A named crew fights in place of a body with no attacks.
    /// </summary>
    Crew,
}
