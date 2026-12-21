using System.Text.RegularExpressions;
using Warhammer.Models.Json;

namespace Warhammer.Models.Domain;

public enum BaseTroopType
{
    Infantry,
    MonstrousInfantry,
    Cavalry,
    MonstrousCavalry,
    WarBeasts,
    MonstrousBeasts,
    MonstrousCreature,
    Swarms,
    Monster,
    Chariot,
    WarMachine,
    Shrine
}

public static class BaseTroopTypeExtensions
{
    /// <summary>Each type's name in core-rules.json's <c>troop-types</c>, as upstream writes it.</summary>
    private static readonly Dictionary<BaseTroopType, string> TypeNames = new()
    {
        [BaseTroopType.Infantry] = "INFANTRY",
        [BaseTroopType.MonstrousInfantry] = "MONSTROUS INFANTRY",
        [BaseTroopType.Cavalry] = "CAVALRY",
        [BaseTroopType.MonstrousCavalry] = "MONSTROUS CAVALRY",
        [BaseTroopType.WarBeasts] = "WAR BEASTS",
        [BaseTroopType.MonstrousBeasts] = "MONSTROUS BEASTS",
        [BaseTroopType.MonstrousCreature] = "MONSTROUS CREATURES",
        [BaseTroopType.Swarms] = "SWARMS",
        [BaseTroopType.Monster] = "MONSTERS",
        [BaseTroopType.Chariot] = "CHARIOTS",
        [BaseTroopType.WarMachine] = "WAR MACHINES",
        [BaseTroopType.Shrine] = "SHRINES",
    };

    private static readonly Dictionary<string, BaseTroopType> FromTypeNames = TypeNames
        .ToDictionary(kv => kv.Value, kv => kv.Key, StringComparer.OrdinalIgnoreCase);

    public static string ToTypeName(this BaseTroopType type) => TypeNames[type];

    public static bool TryFromTypeName(string name, out BaseTroopType type) =>
        FromTypeNames.TryGetValue(name.Trim(), out type);
}

/// <summary>How a troop type counts a model's Unit Strength.</summary>
public enum UnitStrengthKind
{
    /// <summary>A fixed value.</summary>
    Value,

    /// <summary>A factor on the model's starting Wounds.</summary>
    PerWound,

    /// <summary>A factor on the model's current crew.</summary>
    PerCrew,
}

/// <summary>
/// A troop type's Unit Strength rule. <see cref="PlusRiders"/>: a ridden model adds its riders;
/// <see cref="PlusCrew"/>: purchased crew and mounts are added.
/// </summary>
public sealed record UnitStrengthRule(UnitStrengthKind Kind, int Factor, bool PlusRiders = false, bool PlusCrew = false)
{
    public static UnitStrengthRule None { get; } = new(UnitStrengthKind.Value, 0);
}

/// <summary>
/// The figures the Troop Types chapter states for one troop type, resolved from the active
/// system's <c>core-rules.json</c>.
/// </summary>
/// <param name="Ranks">Models wide for a complete rank; null where the type forms no ranks.</param>
/// <param name="SupportingAttacks">For the rider, or for the whole model if it has no mount.</param>
/// <param name="MountSupportingAttacks">For the mount of a split profile.</param>
/// <param name="NonSplitSupportingAttacks">For a model of the type without a split profile.</param>
/// <param name="SplitProfile">Upstream's <c>split-profile</c>: false, true or "ridden".</param>
/// <param name="GrantedRules">The special rules every model of the type has.</param>
/// <param name="LineOfSight">The type's Line of Sight value.</param>
/// <param name="RiddenLineOfSight">A ridden model's; the same where the type states none.</param>
public sealed record TroopTypeRules(
    int? Ranks,
    int SupportingAttacks,
    int MountSupportingAttacks,
    int NonSplitSupportingAttacks,
    SplitProfileKind SplitProfile,
    ParsedSpecialRules GrantedRules,
    UnitStrengthRule UnitStrength,
    int LineOfSight,
    int RiddenLineOfSight)
{
    /// <summary>No figures and no rules, for parsing where they are irrelevant.</summary>
    public static TroopTypeRules None { get; } =
        new(null, 0, 0, 0, SplitProfileKind.No, new ParsedSpecialRules(), UnitStrengthRule.None, 0, 0);
}

public record TroopTypeInfo
{
    public BaseTroopType BaseType { get; init; }
    public bool IsCharacter { get; init; }
    public int? IntrinsicArmourSave { get; init; }

    /// <summary>Whether the type forms complete ranks at all. Monsters, Shrines and War Machines do not.</summary>
    public bool FormsRanks { get; init; }

    /// <summary>Models wide for a complete rank, and the default frontage: 1 where the type forms no ranks.</summary>
    public int MinRankWidth { get; init; }

    /// <summary>Monstrous Cavalry's rank width, whose rules for ranks THE LANCE FORMATION has a unit in formation follow.</summary>
    public int LanceFormationRankWidth { get; init; }

    /// <summary>
    /// Supporting attacks the rider may make. For a model with no mount profile the engine
    /// uses <see cref="NonSplitSupportingAttacks"/> instead, which can be a different figure.
    /// </summary>
    public int MaxSupportingAttacks { get; init; }

    /// <summary>Supporting attacks the mount may make. Split-profile types only; zero in WAR.</summary>
    public int MountSupportingAttacks { get; init; }

    /// <summary>
    /// The figure the book states for a model of this type without a split profile. It is not
    /// derived from the rider and mount figures — WAR Monstrous Cavalry is 1 + 0 for a split
    /// profile but 3 without one.
    /// </summary>
    public int NonSplitSupportingAttacks { get; init; }

    public UnitStrengthRule UnitStrength { get; init; } = UnitStrengthRule.None;

    /// <summary>
    /// Upstream's <c>split-profile</c>: never, always, or only when ridden (Monsters, Monstrous
    /// Creatures). Whether a unit's second profile actually fights is <see cref="UnitConfiguration.HasMount"/>.
    /// </summary>
    public SplitProfileKind SplitProfile { get; init; }

    /// <summary>The type's Line of Sight value, which decides what a Stomp can reach.</summary>
    public int LineOfSight { get; init; }

    /// <summary>A ridden model's Line of Sight: Monstrous Creatures' 4 against their own 3.</summary>
    public int RiddenLineOfSight { get; init; }

    /// <summary>
    /// The special rules the type grants every model — a Chariot's Impact Hits (D6), a
    /// Monster's Terror and Stomp. <see cref="UnitConfiguration.EffectiveSpecialRules"/> merges
    /// them into the unit's own.
    /// </summary>
    public ParsedSpecialRules GrantedRules { get; init; } = new();

    /// <summary>
    /// Parse a <c>troopType</c> string, taking the per-system figures from a resolver.
    /// </summary>
    /// <param name="troopTypeString">The raw field, e.g. "Chariot (Armour Save 4+)".</param>
    /// <param name="rules">
    /// Supplies the active system's figures for a base type. <see cref="GameDataRepository"/>
    /// resolves these from <c>core-rules.json</c>; pass null only where the figures are
    /// irrelevant, which gives <see cref="TroopTypeRules.None"/>.
    /// </param>
    public static TroopTypeInfo Parse(string? troopTypeString, Func<BaseTroopType, TroopTypeRules>? rules)
    {
        if (string.IsNullOrWhiteSpace(troopTypeString))
            return Resolve(BaseTroopType.Infantry, isCharacter: false, intrinsicArmour: null, rules);

        // The first line only. 29 shipped entries carry the handler line after a newline —
        // "Monster (Hydra)\nHANDLERS: 2 Beastmaster Apprentices (Dark Elf)" — and the pattern
        // below cannot cross one, so the whole match failed and every one of them fell back to
        // Infantry with unit strength 1. Equipment and baseSize take their first line the same way.
        var cleaned = troopTypeString.Split('\n')[0].TrimEnd('.', ' ');
        var match = Regex.Match(cleaned, @"^(.+?)(?:\s*\((.+)\))?$");

        var baseTypeStr = match.Groups[1].Value.Trim();
        var flags = match.Groups[2].Success
            ? match.Groups[2].Value.Split(',').Select(f => f.Trim()).ToList()
            : new List<string>();

        // Normalize typos and alternate names
        baseTypeStr = baseTypeStr switch
        {
            "Mosntrous Beast" => "Monstrous Beast",
            _ => baseTypeStr
        };

        var baseType = ParseBaseType(baseTypeStr);
        bool isCharacter = flags.Any(f =>
            f.Contains("Character", StringComparison.OrdinalIgnoreCase));

        // Intrinsic armour save from "(Armour Save 4+)"
        int? intrinsicArmour = null;
        var armourFlag = flags.FirstOrDefault(f =>
            f.StartsWith("Armour Save", StringComparison.OrdinalIgnoreCase));
        if (armourFlag != null)
        {
            var saveMatch = Regex.Match(armourFlag, @"(\d)\+");
            if (saveMatch.Success)
                intrinsicArmour = int.Parse(saveMatch.Groups[1].Value);
        }

        return Resolve(baseType, isCharacter, intrinsicArmour, rules);
    }

    private static TroopTypeInfo Resolve(
        BaseTroopType baseType, bool isCharacter, int? intrinsicArmour,
        Func<BaseTroopType, TroopTypeRules>? rules)
    {
        var figures = rules?.Invoke(baseType) ?? TroopTypeRules.None;

        return new TroopTypeInfo
        {
            BaseType = baseType,
            IsCharacter = isCharacter,
            IntrinsicArmourSave = intrinsicArmour,
            FormsRanks = figures.Ranks.HasValue,
            MinRankWidth = figures.Ranks ?? 1,
            LanceFormationRankWidth = rules?.Invoke(BaseTroopType.MonstrousCavalry).Ranks ?? figures.Ranks ?? 1,
            MaxSupportingAttacks = figures.SupportingAttacks,
            MountSupportingAttacks = figures.MountSupportingAttacks,
            NonSplitSupportingAttacks = figures.NonSplitSupportingAttacks,
            UnitStrength = figures.UnitStrength,
            SplitProfile = figures.SplitProfile,
            GrantedRules = figures.GrantedRules,
            LineOfSight = figures.LineOfSight,
            RiddenLineOfSight = figures.RiddenLineOfSight,
        };
    }

    private static BaseTroopType ParseBaseType(string s) => s.ToLowerInvariant() switch
    {
        "infantry" => BaseTroopType.Infantry,
        "monstrous infantry" => BaseTroopType.MonstrousInfantry,
        "cavalry" => BaseTroopType.Cavalry,
        "monstrous cavalry" => BaseTroopType.MonstrousCavalry,
        "war beast" or "war beasts" => BaseTroopType.WarBeasts,
        "monstrous beast" or "monstrous beasts" => BaseTroopType.MonstrousBeasts,
        "monstrous creature" or "monstrous creatures" => BaseTroopType.MonstrousCreature,
        "swarm" or "swarms" => BaseTroopType.Swarms,
        "monster" => BaseTroopType.Monster,
        "chariot" => BaseTroopType.Chariot,
        "war machine" => BaseTroopType.WarMachine,
        "shrine" => BaseTroopType.Shrine,
        _ => BaseTroopType.Infantry
    };

}
