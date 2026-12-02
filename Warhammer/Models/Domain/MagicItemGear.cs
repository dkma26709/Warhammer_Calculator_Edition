using System.Text.RegularExpressions;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;
using Warhammer.Services;

namespace Warhammer.Models.Domain;

/// <summary>What a suit of magic armour is worn as: a body suit, a shield, or anything else (helms, cloaks, gauntlets, unknown).</summary>
public enum MagicArmourKind { Other, LightArmour, MediumArmour, HeavyArmour, Shield }

/// <summary>
/// Reads the mundane gear a magic weapon or magic armour counts as from its book description.
/// WAP v2 and v3 lead with the type ("Heavy armour. The wearer…", "Model on foot only. Great
/// weapon. …"); WAR's exported descriptions drop it, so there only a name with "shield" tells.
/// <see cref="UnitConfiguration.FightingWeapon"/> and <see cref="UnitConfiguration.EffectiveArmour"/>
/// apply what is read here.
/// </summary>
public static class MagicItemGear
{
    /// <summary>A full stop followed by white space ends a sentence.</summary>
    private static readonly Regex SentenceBreak = new(@"(?<=\.)\s+", RegexOptions.Compiled);

    /// <summary>A restriction sentence: "Infantry or Cavalry only", "Grail Vow only".</summary>
    private static readonly Regex Restriction = new(@"\bonly$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>A body suit leading the sentence: "Heavy armour", "Heavy armour and shield".</summary>
    private static readonly Regex Suit = new(
        @"^(?<suit>light|medium|heavy)\s+armou?r\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>The whole word "shield" in an item's name.</summary>
    private static readonly Regex ShieldWord = new(@"\bshield\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>A missile weapon named as a whole word: "Elven longbow", "Brace of Ogre Pistols", "Throwing weapon".</summary>
    private static readonly Regex MissileWord = new(
        @"\b(?:bows?|longbows?|shortbows?|crossbows?|slings?|pistols?|handguns?|javelins?|blowpipes?|arquebus(?:es)?|blunderbuss(?:es)?|throwing\s+(?:axes|knives|stars|weapons?)|darts?)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>A shooting profile's header: WAR's "RANGE | STRENGTH | …", WAP's "Range: Strength: …".</summary>
    private static readonly Regex ProfileHeader = new(
        @"\brange\s*[|:]\s*strength\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>A run of letters in an item's name.</summary>
    private static readonly Regex NameWord = new(@"[A-Za-z]+", RegexOptions.Compiled);

    /// <summary>
    /// The close combat weapon a magic weapon counts as: the key its first sentence after any
    /// restrictions names, or the on-foot part of a split "Spear/light lance" type. Null for a
    /// hand weapon, for no type, for a missile weapon, and for anything that is not a magic weapon.
    /// </summary>
    public static CloseCombatWeaponKey? WeaponOf(MagicItemEntry entry) => WeaponsOf(entry).OnFoot;

    /// <summary>The lance a split "Spear/light lance" type counts as on a mounted model; null for any other type.</summary>
    public static CloseCombatWeaponKey? MountedWeaponOf(MagicItemEntry entry) => WeaponsOf(entry).Mounted;

    /// <summary>
    /// The weapon a magic weapon counts as on foot, hand weapons as null, and the lance a split type
    /// counts as when mounted. A type splits on "/" only when every part is a close combat weapon
    /// and one part is a lance; any other split type counts as nothing.
    /// </summary>
    private static (CloseCombatWeaponKey? OnFoot, CloseCombatWeaponKey? Mounted) WeaponsOf(MagicItemEntry entry)
    {
        if (entry.Category != MagicItemCategories.MagicWeapon) return (null, null);
        if (TypeSentence(entry.Description) is not { } type) return (null, null);

        var parts = type.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return (NotHandWeapon(CloseCombatKeyOf(type)), null);

        var keys = parts.Select(CloseCombatKeyOf).ToList();
        var lance = keys.FirstOrDefault(k => k is CloseCombatWeaponKey.LightLance or CloseCombatWeaponKey.HeavyLance);
        var onFoot = keys.FirstOrDefault(k => k is not null and not (CloseCombatWeaponKey.LightLance or CloseCombatWeaponKey.HeavyLance));
        return keys.All(k => k is not null) && lance is not null && onFoot is not null
            ? (NotHandWeapon(onFoot), lance)
            : (null, null);
    }

    /// <summary>The close combat weapon <paramref name="name"/> normalises to; null for anything else.</summary>
    private static CloseCombatWeaponKey? CloseCombatKeyOf(string name) =>
        EquipmentParser.TryNormalize(name, out var key, out bool isWeapon)
        && isWeapon
        && CloseCombatWeaponKeyExtensions.TryFromJsonKey(key, out var weapon)
            ? weapon
            : null;

    /// <summary>
    /// True for a magic weapon used for shooting, which the model carries beside the weapon it
    /// fights with: its type sentence names a missile weapon (or holds a shooting profile's header),
    /// or its name does. A close combat type ("Spear.") or a name naming one ("Hunting Spear",
    /// thrown like a javelin) keeps it a close combat weapon.
    /// </summary>
    public static bool IsMissileWeapon(MagicItemEntry entry)
    {
        if (entry.Category != MagicItemCategories.MagicWeapon) return false;

        var type = TypeSentence(entry.Description);
        if (type is not null && (CloseCombatKeyOf(type) is not null || MountedWeaponOf(entry) is not null)) return false;
        if (type is not null && EquipmentParser.TryNormalize(type, out _, out bool isWeapon) && isWeapon) return true;
        if (NameWord.Matches(entry.Name).Any(w => CloseCombatKeyOf(w.Value) is not null)) return false;

        return (type is not null && (MissileWord.IsMatch(type) || ProfileHeader.IsMatch(type)))
               || MissileWord.IsMatch(entry.Name);
    }

    private static CloseCombatWeaponKey? NotHandWeapon(CloseCombatWeaponKey? key) =>
        key == CloseCombatWeaponKey.HandWeapon ? null : key;

    /// <summary>
    /// What a magic armour is worn as: the suit or shield its first sentence after any
    /// restrictions names, else a shield when its name says so, else <see cref="MagicArmourKind.Other"/>.
    /// Bucklers, barding and helms are Other; so is anything that is not magic armour.
    /// </summary>
    public static MagicArmourKind ArmourOf(MagicItemEntry entry)
    {
        if (entry.Category != MagicItemCategories.MagicArmour) return MagicArmourKind.Other;

        if (TypeSentence(entry.Description) is { } type)
        {
            var suit = Suit.Match(type);
            if (suit.Success)
            {
                return suit.Groups["suit"].Value.ToLowerInvariant() switch
                {
                    "light" => MagicArmourKind.LightArmour,
                    "medium" => MagicArmourKind.MediumArmour,
                    _ => MagicArmourKind.HeavyArmour,
                };
            }

            if (EquipmentParser.TryNormalize(type, out var key, out bool isWeapon)
                && !isWeapon
                && ArmourKeyExtensions.TryFromJsonKey(key, out var armour)
                && armour == ArmourKey.Shields)
                return MagicArmourKind.Shield;
        }

        return ShieldWord.IsMatch(entry.Name) ? MagicArmourKind.Shield : MagicArmourKind.Other;
    }

    /// <summary>The armour piece a kind stands in for; null for <see cref="MagicArmourKind.Other"/>.</summary>
    public static ArmourKey? ArmourKeyOf(MagicArmourKind kind) => kind switch
    {
        MagicArmourKind.LightArmour => ArmourKey.LightArmour,
        MagicArmourKind.MediumArmour => ArmourKey.MediumArmour,
        MagicArmourKind.HeavyArmour => ArmourKey.HeavyArmour,
        MagicArmourKind.Shield => ArmourKey.Shields,
        _ => null,
    };

    /// <summary>True for the kinds that are a suit of body armour.</summary>
    public static bool IsSuit(MagicArmourKind kind) =>
        kind is MagicArmourKind.LightArmour or MagicArmourKind.MediumArmour or MagicArmourKind.HeavyArmour;

    /// <summary><paramref name="entry"/> taken at <paramref name="cost"/>, with the gear it counts as.</summary>
    public static SelectedMagicItem Select(MagicItemEntry entry, double cost) => new()
    {
        Name = entry.Name,
        Category = entry.Category,
        PointsCost = cost,
        CountsAs = WeaponOf(entry),
        CountsAsMounted = MountedWeaponOf(entry),
        IsMissile = IsMissileWeapon(entry),
        ArmourKind = ArmourOf(entry),
    };

    /// <summary>
    /// <paramref name="item"/> with the gear its entry in <paramref name="pool"/> counts as, matched by
    /// name and category ignoring case; unchanged when the pool has no such entry.
    /// </summary>
    public static SelectedMagicItem WithGearFrom(SelectedMagicItem item, IEnumerable<MagicItemEntry> pool)
    {
        var entry = pool.FirstOrDefault(e =>
            string.Equals(e.Name, item.Name, StringComparison.OrdinalIgnoreCase)
            && string.Equals(e.Category, item.Category, StringComparison.OrdinalIgnoreCase));
        return entry is null
            ? item
            : item with
            {
                CountsAs = WeaponOf(entry),
                CountsAsMounted = MountedWeaponOf(entry),
                IsMissile = IsMissileWeapon(entry),
                ArmourKind = ArmourOf(entry),
            };
    }

    /// <summary>The first sentence of <paramref name="description"/> that is not a restriction, without its full stop; null when there is none.</summary>
    private static string? TypeSentence(string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return null;

        foreach (var raw in SentenceBreak.Split(description.Trim()))
        {
            var sentence = raw.Trim().TrimEnd('.').Trim();
            if (sentence.Length == 0 || Restriction.IsMatch(sentence)) continue;
            return sentence;
        }
        return null;
    }
}
