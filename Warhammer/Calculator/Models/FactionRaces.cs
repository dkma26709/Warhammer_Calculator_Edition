using System.Collections.Concurrent;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;

namespace Warhammer.Calculator.Models;

/// <summary>
/// Maps faction keys to race keywords used for conditional rules
/// like Hatred (target) and Fear Elves.
/// </summary>
public static class FactionRaces
{
    private static readonly Dictionary<string, HashSet<string>> RaceKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["beastmen"] = ["Beastmen", "Beastman", Destruction],
        ["bretonnia"] = ["Bretonnia", "Bretonnians", "Human", Order],
        ["chaos-dwarfs"] = ["Chaos Dwarfs", "Chaos Dwarf", Destruction],
        ["daemons-of-chaos"] = ["Daemons", "Daemon", "Daemons of Chaos", "Chaos", Destruction],
        ["dark-elves"] = ["Dark Elves", "Dark Elf", "Elves", "Elf", Destruction],
        ["dogs-of-war"] = ["Dogs of War"],
        ["dwarfs"] = ["Dwarfs", "Dwarf", "Dwarves", Order],
        ["grand-cathay"] = ["Grand Cathay", "Cathay", Order],
        ["high-elves"] = ["High Elves", "High Elf", "Elves", "Elf", Order],
        ["lizardmen"] = ["Lizardmen", "Lizardman", Order],
        ["ogre-kingdoms"] = ["Ogres", "Ogre", "Ogre Kingdoms"],
        ["orcs-and-goblins"] = ["Orcs & Goblins", "Orcs", "Orc", "Goblins", "Goblin", "Greenskins", "Trolls", "Troll", Destruction],
        ["skaven"] = ["Skaven", Destruction],
        ["the-empire"] = ["Empire", "The Empire", "Human", Order],
        ["tomb-kings"] = ["Tomb Kings", "Undead"],
        ["vampire-counts"] = ["Vampire Counts", "Undead", "Vampires", Destruction],
        ["warriors-of-chaos"] = ["Warriors of Chaos", "Chaos", Destruction],
        ["wood-elves"] = ["Wood Elves", "Wood Elf", "Elves", "Elf", Order],
    };

    // ALLIANCE & ALIGNMENT: the armies the rulebook lists under each; the rest are non-aligned.
    private const string Order = "Forces of Order";
    private const string Destruction = "Forces of Destruction";

    private static readonly HashSet<string> ElfFactions =
        ["dark-elves", "high-elves", "wood-elves"];

    // Each target string is split, in lower case, once and not on every attack of the simulation loop; tests fight in parallel.
    private static readonly ConcurrentDictionary<string, string[]> SplitTargets = new();

    /// <summary>
    /// Whether a Hatred's target, which can be comma-separated ("Chaos, Undead, Wizards"), names the opponent: its
    /// army, or what <paramref name="opponent"/> itself is (see <see cref="NamesTheUnit"/>). A Hatred naming no foe
    /// counts against all, and one naming an army against an unknown one.
    /// </summary>
    public static bool HatredApplies(string? hatredTarget, string? opponentFactionKey, UnitConfiguration? opponent = null)
    {
        if (string.IsNullOrWhiteSpace(hatredTarget)) return true;

        var targets = SplitTargets.GetOrAdd(hatredTarget,
            t => t.ToLowerInvariant().Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        foreach (var target in targets)
        {
            if (opponent is not null && NamesTheUnit(target, opponent) is { } named)
            {
                if (named) return true;
            }
            else if (string.IsNullOrWhiteSpace(opponentFactionKey)
                || (RaceKeywords.TryGetValue(opponentFactionKey, out var races) && races.Contains(target, StringComparer.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a target that is a kind of unit names <paramref name="opponent"/>: a Daemonic alignment of the whole unit
    /// ("Daemons of Khorne"), "Wizards", or a troop type ("Monstrous Creatures"); null for a target that is an army or race.
    /// </summary>
    private static bool? NamesTheUnit(string target, UnitConfiguration opponent) => target switch
    {
        "daemons of khorne" => opponent.SpecialRules.Alignment == DaemonAlignment.Khorne,
        "daemons of nurgle" => opponent.SpecialRules.Alignment == DaemonAlignment.Nurgle,
        "daemons of slaanesh" => opponent.SpecialRules.Alignment == DaemonAlignment.Slaanesh,
        "daemons of tzeentch" => opponent.SpecialRules.Alignment == DaemonAlignment.Tzeentch,
        "wizards" => opponent.IsWizard,
        _ => BaseTroopTypeExtensions.TryFromTypeName(target, out var type) ? opponent.TroopType.BaseType == type : null,
    };

    /// <summary>How many of the sources of Hatred in <paramref name="rules"/> name the opponent; one naming no foe counts against all.</summary>
    public static int HatredSources(ParsedSpecialRules rules, string? opponentFactionKey, UnitConfiguration? opponent = null)
    {
        if (!rules.Hatred) return 0;
        int sources = HatredApplies(rules.HatredTarget, opponentFactionKey, opponent) ? 1 : 0;
        foreach (var target in rules.OtherHatredTargets)
            if (HatredApplies(target, opponentFactionKey, opponent))
                sources++;
        return sources;
    }

    /// <summary>
    /// Check if the opponent faction is an Elf faction (for Fear Elves rule).
    /// </summary>
    public static bool IsElf(string? factionKey) =>
        factionKey != null && ElfFactions.Contains(factionKey);
}
