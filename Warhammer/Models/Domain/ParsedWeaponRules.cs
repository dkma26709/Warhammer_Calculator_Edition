using System.Globalization;
using System.Text.RegularExpressions;

namespace Warhammer.Models.Domain;

public enum WeaponCondition { Always, WhenCharging, WhenBeingCharged, FirstRound }

/// <summary>
/// A close combat weapon's rules as WAR's core-rules.json lists them: each entry of its
/// special-rules list read whole ("Initiative (+1)", "Mighty Blow (1)"), and for a rule its
/// marks give asterisks, the condition stated by the footnote with as many asterisks.
/// </summary>
public record ParsedWeaponRules
{
    public int InitiativeMod { get; init; }
    public int ExtraAttacks { get; init; }
    public int? MightyBlow { get; init; }
    public int? FightInExtraRanks { get; init; }
    public int? Parry { get; init; }
    public bool RequiresTwoHands { get; init; }

    /// <summary>
    /// When the Initiative modifier applies, from its footnote. Lances: WhenCharging.
    /// Spear, pike and polearm: FirstRound. Great weapon (unmarked): Always.
    /// </summary>
    public WeaponCondition InitiativeModCondition { get; init; }

    /// <summary>
    /// When the weapon's Mighty Blow applies, from its footnote.
    /// Spear/Pike: WhenBeingCharged. Lance: WhenCharging. Flail/Great Weapon: Always.
    /// </summary>
    public WeaponCondition MightyBlowCondition { get; init; }

    /// <summary>
    /// Spear/Pike: Mighty Blow does not apply vs Infantry, Swarms, Shrines.
    /// </summary>
    public bool MightyBlowExcludesLightTargets { get; init; }

    /// <summary>
    /// Apply this weapon's Initiative modifier to a base Initiative value, when its condition
    /// holds (lance: when charging; spear, pike, polearm: in the first round). The weapon takes no
    /// model below 1, but one a modifier already took to 0 stays there.
    /// </summary>
    public int ApplyToInitiative(int baseI, bool isCharging, bool isBeingCharged, int combatRound)
    {
        int effective = baseI;
        if (Holds(InitiativeModCondition, isCharging, isBeingCharged, combatRound))
            effective += InitiativeMod;
        return Math.Max(Math.Min(1, baseI), effective);
    }

    /// <summary>Does a condition hold for this attack?</summary>
    public static bool Holds(WeaponCondition condition, bool isCharging, bool isBeingCharged, int combatRound) =>
        condition switch
        {
            WeaponCondition.WhenCharging => isCharging,
            WeaponCondition.WhenBeingCharged => isBeingCharged,
            WeaponCondition.FirstRound => combatRound == 1,
            _ => true,
        };

    // The books wrap footnote prose at the column edge, so a phrase this parser looks for can
    // arrive split by a newline ("in turns that the\nmodel charges"). Every search below runs
    // against whitespace-normalised text: a literal search fails silently, and the failure
    // mode is a conditional modifier quietly becoming unconditional.
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);

    // The rules Parse reads, each matched against a whole, trimmed list entry.
    private const RegexOptions Whole = RegexOptions.IgnoreCase | RegexOptions.Compiled;
    private static readonly Regex AttacksRule = new(@"^Attacks\s*\(([+\-−]\d+)\)$", Whole);
    private static readonly Regex InitiativeRule = new(@"^Initiative\s*\(([+\-−]\d+)\)$", Whole);
    private static readonly Regex MightyBlowRule = new(@"^Mighty Blow\s*\((\d+)\)$", Whole);
    private static readonly Regex FightInExtraRanksRule = new(@"^Fight in Extra Ranks\s*\((\d+)\)$", Whole);
    private static readonly Regex ParryRule = new(@"^Parry\s*\((\d)\+\)$", Whole);
    private static readonly Regex RequiresTwoHandsRule = new(@"^Requires Two Hands$", Whole);

    private static readonly Regex[] ReadRules =
        [AttacksRule, InitiativeRule, MightyBlowRule, FightInExtraRanksRule, ParryRule, RequiresTwoHandsRule];

    /// <summary>Is <paramref name="rule"/> one of the special-rules entries <see cref="Parse"/> reads?</summary>
    public static bool Reads(string rule) => ReadRules.Any(r => r.IsMatch(rule.Trim()));

    /// <summary>
    /// Read a weapon's special-rules list. <paramref name="marks"/> gives a rule's asterisks,
    /// which tie it to the footnote in <paramref name="notes"/> that states its condition.
    /// Throws <see cref="FormatException"/> rather than let a marked modifier go unconditional.
    /// </summary>
    public static ParsedWeaponRules Parse(
        IReadOnlyList<string> rules, IReadOnlyDictionary<string, int>? marks = null, string? notes = null)
    {
        string flat = notes == null ? "" : Whitespace.Replace(notes, " ");

        int initMod = 0;
        int extraAttacks = 0;
        int? mightyBlow = null;
        int? fier = null;
        int? parry = null;
        bool requiresTwoHands = false;
        var initCondition = WeaponCondition.Always;
        var mbCondition = WeaponCondition.Always;

        // A key that is no entry would leave the rule it meant unmarked, so Always.
        foreach (var key in marks?.Keys ?? [])
        {
            if (!rules.Contains(key))
                throw new FormatException($"Weapon mark '{key}' names no entry of the special-rules list");
        }

        foreach (var entry in rules)
        {
            var rule = entry.Trim();
            int asterisks = marks?.GetValueOrDefault(entry) ?? 0;
            Match m;

            if ((m = AttacksRule.Match(rule)).Success)
            {
                RefuseMark(rule, asterisks);
                extraAttacks = Signed(m);
            }
            else if ((m = InitiativeRule.Match(rule)).Success)
            {
                initMod = Signed(m);
                initCondition = ConditionOf(rule, asterisks, flat);
            }
            else if ((m = MightyBlowRule.Match(rule)).Success)
            {
                mightyBlow = Number(m);
                mbCondition = ConditionOf(rule, asterisks, flat);
            }
            else if ((m = FightInExtraRanksRule.Match(rule)).Success)
            {
                RefuseMark(rule, asterisks);
                fier = Number(m);
            }
            else if ((m = ParryRule.Match(rule)).Success)
            {
                RefuseMark(rule, asterisks);
                parry = Number(m);
            }
            else if (RequiresTwoHandsRule.IsMatch(rule))
                requiresTwoHands = true;
        }

        return new ParsedWeaponRules
        {
            InitiativeMod = initMod,
            ExtraAttacks = extraAttacks,
            MightyBlow = mightyBlow,
            FightInExtraRanks = fier,
            Parry = parry,
            RequiresTwoHands = requiresTwoHands,
            InitiativeModCondition = initCondition,
            MightyBlowCondition = mbCondition,
            MightyBlowExcludesLightTargets = flat.Contains("Mighty Blow does not apply towards",
                StringComparison.OrdinalIgnoreCase),
        };
    }

    private static int Number(Match m) => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);

    private static int Signed(Match m) =>
        int.Parse(m.Groups[1].Value.Replace('−', '-'), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    /// <summary>A rule with no condition of its own cannot hold the one a footnote states.</summary>
    private static void RefuseMark(string rule, int asterisks)
    {
        if (asterisks > 0)
            throw new FormatException($"Weapon rule '{rule}' is marked, but it cannot take a condition");
    }

    /// <summary>
    /// The condition of a rule marked <paramref name="asterisks"/> times: Always when unmarked,
    /// else the one its own footnote states. Throws when there is no such footnote or it states
    /// none, or more than one, of the conditions this parser knows.
    /// </summary>
    private static WeaponCondition ConditionOf(string rule, int asterisks, string flat)
    {
        if (asterisks == 0) return WeaponCondition.Always;

        // From exactly that many asterisks to the next run, so "*" and "**" never share a footnote.
        var footnote = Regex.Match(flat, $@"(?<!\*)\*{{{asterisks}}}(?!\*)([^*]*)");
        if (!footnote.Success)
            throw new FormatException(
                $"Weapon rule '{rule}' is marked with {asterisks} asterisk(s), but no footnote has that many");

        var text = footnote.Groups[1].Value.Trim();
        var stated = ConditionsIn(text);
        if (stated.Count == 0)
            throw new FormatException(
                $"Weapon rule '{rule}' is marked, but its footnote states no known condition: \"{text}\"");
        if (stated.Count > 1)
            throw new FormatException(
                $"Weapon rule '{rule}' is marked, but its footnote states {string.Join(" and ", stated)}: \"{text}\"");
        return stated[0];
    }

    /// <summary>The conditions stated in already-whitespace-normalised footnote prose.</summary>
    private static List<WeaponCondition> ConditionsIn(string flat)
    {
        var stated = new List<WeaponCondition>();
        if (flat.Contains("model charges", StringComparison.OrdinalIgnoreCase))
            stated.Add(WeaponCondition.WhenCharging);
        if (flat.Contains("charged to its front", StringComparison.OrdinalIgnoreCase))
            stated.Add(WeaponCondition.WhenBeingCharged);
        if (flat.Contains("first round of close combat", StringComparison.OrdinalIgnoreCase))
            stated.Add(WeaponCondition.FirstRound);
        return stated;
    }
}
