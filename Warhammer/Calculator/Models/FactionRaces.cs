using Warhammer.Models.Domain;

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
        ["daemons-of-chaos"] = ["Daemons", "Daemon", "Daemons of Chaos", Destruction],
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

    /// <summary>
    /// Check if the opponent faction matches a Hatred target string.
    /// Target can be comma-separated (e.g., "Orcs, Goblins, Trolls, Skaven").
    /// Returns true if any target keyword matches any of the opponent's race keywords.
    /// </summary>
    public static bool HatredApplies(string? hatredTarget, string? opponentFactionKey)
    {
        if (string.IsNullOrWhiteSpace(hatredTarget) || string.IsNullOrWhiteSpace(opponentFactionKey))
            return true;

        if (!RaceKeywords.TryGetValue(opponentFactionKey, out var opponentRaces))
            return false;

        var targets = hatredTarget.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        foreach (var target in targets)
        {
            foreach (var race in opponentRaces)
            {
                if (string.Equals(target, race, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        return false;
    }

    /// <summary>How many of the sources of Hatred in <paramref name="rules"/> name the opponent; one naming no foe counts against all.</summary>
    public static int HatredSources(ParsedSpecialRules rules, string? opponentFactionKey)
    {
        if (!rules.Hatred) return 0;
        int sources = HatredApplies(rules.HatredTarget, opponentFactionKey) ? 1 : 0;
        foreach (var target in rules.OtherHatredTargets)
            if (HatredApplies(target, opponentFactionKey))
                sources++;
        return sources;
    }

    /// <summary>
    /// Check if the opponent faction is an Elf faction (for Fear Elves rule).
    /// </summary>
    public static bool IsElf(string? factionKey) =>
        factionKey != null && ElfFactions.Contains(factionKey);
}
