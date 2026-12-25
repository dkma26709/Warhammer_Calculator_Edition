using System.Text.RegularExpressions;
using Warhammer.Calculator;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;
using Warhammer.Services;

namespace Warhammer.Models.Domain;

public class UnitConfiguration
{
    // ─── Source data ─────────────────────────────────────────────

    /// <summary>The fully-resolved unit template.</summary>
    public Unit ResolvedUnit { get; }

    /// <summary>The raw JSON unit entry (from <see cref="Unit.RawEntry"/>).</summary>
    public UnitEntry UnitEntry { get; }

    public ProfileEntry PrimaryProfile { get; }
    public ProfileEntry? MountProfile { get; }

    /// <summary>
    /// The entry's second profile as the book prints it, whether or not it fights (see
    /// <see cref="Domain.Unit.SecondProfile"/>); <see cref="MountProfile"/> is set only where it does.
    /// </summary>
    public ProfileEntry? SecondProfile { get; }

    // ─── User configuration ─────────────────────────────────────

    public int ModelCount { get; set; }
    public int Frontage { get; set; }

    /// <summary>
    /// LOSING FRENZY: the unit was beaten in combat, so it has no Frenzy left. Set by the multi-round
    /// simulation between rounds and reset with <see cref="ModelCount"/>; never part of a saved list.
    /// </summary>
    public bool FrenzyLost { get; set; }

    // "Can never lose" their Frenzy: two characters' own rules, whose text the conversion drops, and three items', which
    // no modifier can state. The Warriors of Chaos' Berserker Sword is another, dearer sword, without Frenzy.
    private bool NeverLosesFrenzy => ResolvedUnit.Name is "Skarbrand" or "Durthu Oakheart"
        || SelectedMagicItems.Any(i => i.Name is "Basha's Bloodaxe" or "Faithless Charm"
            || i is { Name: "Berserker Sword", PointsCost: 10 });

    /// <summary>Army-builder state (custom name, wizard config, banner, General/BSB, faction upgrades).</summary>
    public ArmyLoadout Loadout { get; } = new();

    /// <summary>Selected weapon as enum key.</summary>
    public CloseCombatWeaponKey SelectedWeapon { get; set; }

    /// <summary>String accessor for <see cref="SelectedWeapon"/> — used by Blazor select binding.</summary>
    public string SelectedWeaponKey
    {
        get => SelectedWeapon.ToJsonKey();
        set
        {
            if (CloseCombatWeaponKeyExtensions.TryFromJsonKey(value, out var key))
                SelectedWeapon = key;
        }
    }

    public bool HasChampion { get; set; }
    public bool HasMusician { get; set; }
    public bool HasStandardBearer { get; set; }
    public ShadowDance SelectedShadowDance { get; set; }
    public TreeAspect SelectedTreeAspect { get; set; }
    public bool UseTreeWhack { get; set; }

    /// <summary>
    /// Tracks selected equipment upgrades. Key = index into Unit.Options,
    /// Value = index into that option's Choices list. Absent or -1 = none selected.
    /// </summary>
    public Dictionary<int, int> SelectedUpgrades { get; } = new();

    /// <summary>
    /// Selections in "choose any" groups (<see cref="Json.UnitOption.AllowsMultipleChoices"/>),
    /// where a unit may take several choices at once. Key = index into Unit.Options, value =
    /// the chosen indices into that option's Choices list. A key present here supersedes the
    /// same key in <see cref="SelectedUpgrades"/>.
    /// </summary>
    public Dictionary<int, List<int>> SelectedMultiUpgrades { get; } = new();

    /// <summary>
    /// Every choice index selected in option group <paramref name="optionIndex"/> — any number
    /// for a "choose any" group, at most one otherwise. The one read path over both stores, so
    /// costing, equipment resolution and the roster cannot disagree.
    /// </summary>
    public IEnumerable<int> SelectedChoicesIn(int optionIndex)
    {
        if (SelectedMultiUpgrades.TryGetValue(optionIndex, out var many))
        {
            foreach (var idx in many)
                if (idx >= 0)
                    yield return idx;
        }
        else if (SelectedUpgrades.TryGetValue(optionIndex, out var one) && one >= 0)
        {
            yield return one;
        }
    }

    /// <summary>
    /// Sub-options the command models take (the Leader's swapped handgun, the Standard Bearer's
    /// Look-out Gnoblar), at most one per (option, sub-option). Change them through
    /// <see cref="SelectCommandUpgrade"/>; <see cref="TakenCommandUpgrades"/> reads them.
    /// </summary>
    public List<CommandUpgradePick> SelectedCommandUpgrades { get; } = [];

    /// <summary>Selected magic items with their configured combat modifiers.</summary>
    public List<SelectedMagicItem> SelectedMagicItems { get; } = [];

    /// <summary>Generic modifiers applied to this unit (from magic items, spells, or manual entry).</summary>
    public List<UnitModifier> Modifiers { get; } = [];

    // ─── Capability queries (derived from the unit, not user state) ──

    /// <summary>
    /// How to refer to this entry in messages: the name the user gave it, qualified by the
    /// book's name, so a list with three Captains says which one is meant.
    /// </summary>
    public string DisplayName => string.IsNullOrWhiteSpace(Loadout.CustomName)
        ? ResolvedUnit.Name
        : $"{Loadout.CustomName} ({ResolvedUnit.Name})";

    /// <summary>True when this unit has any wizard_upgrade option, indicating it can cast spells.</summary>
    public bool IsWizardCapable =>
        ResolvedUnit.Options.Any(o => o.IsType(OptionType.WizardUpgrade));

    /// <summary>True when this unit may carry an arcane item: it is a wizard that may buy levels, its magic line sets its level, its options start above Level 1, or it bought one.</summary>
    public bool CanCarryArcaneItems =>
        (IsWizardCapable && !IsWizardOnlyOnceBought)
        || MagicLineMakesThisUnitAWizard
        || LowestOfferedWizardLevel is >= 2
        || HasTakenWizardLevel;

    private static readonly Regex ConditionalWizard =
        new(@"\b(who|that)\s+is\s+a\s+Wizard\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>True when the magic line speaks of the model "who is a Wizard", so only a bought level makes it one.</summary>
    private bool IsWizardOnlyOnceBought => UnitEntry.Magic is { } magic && ConditionalWizard.IsMatch(magic);

    private bool? _isWizard;

    /// <summary>
    /// A Wizard by its entry, as a Hatred of Wizards means it: its magic line gives it a level, whatever that calls the
    /// model. A level bought as an option is not seen.
    /// </summary>
    // Two entries' lines are another model's: the Warlock Master's, and Bloab's, whom the engine does not field.
    public bool IsWizard => _isWizard ??= UnitEntry.Magic is not null && !IsWizardOnlyOnceBought
        && ResolvedUnit.Name is not ("Warlock Engineer" or "The Maggoth Lords");

    // A sentence starts the text or a line (after a bullet list of lores), or follows a full stop or colon.
    private static readonly Regex FixedWizardLevel =
        new(@"(?:^|[.:]\s*)(?:(?:An?|The)\s+)?(?<who>[^.:\n]+?)\s+(?:is|are)\s+a\s+Level\s+\d\s+Wizard\b",
            RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);

    /// <summary>True when the magic line gives this unit a fixed level ("A Lord of Change is a Level 2 Wizard"), not another model.</summary>
    private bool MagicLineMakesThisUnitAWizard =>
        UnitEntry.Magic is { } magic
        && FixedWizardLevel.Matches(magic).Any(m => NamesThisUnit(m.Groups["who"].Value));

    /// <summary>True when every word of <paramref name="who"/> is in this unit's name, so "Warlock Master" does not name a Warlock Engineer.</summary>
    private bool NamesThisUnit(string who) =>
        who.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
           .All(word => ResolvedUnit.Name.Contains(word, StringComparison.OrdinalIgnoreCase));

    private static readonly Regex WizardLevelWording =
        new(@"\bLevel\s+\d\s+Wizard\b|\bWizard\s+Levels?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex NumberedWizardLevel =
        new(@"\bLevel\s+(\d)\s+Wizard\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>The lowest wizard level any option offers, so a Skink Priest offered only Level 2 is already Level 1; null when none offers one.</summary>
    private int? LowestOfferedWizardLevel
    {
        get
        {
            int? lowest = null;
            var options = UnitEntry.Options;
            for (int i = 0; options != null && i < options.Count; i++)
            {
                for (int pick = 0; pick < PickCount(options[i]); pick++)
                {
                    if (WizardLevelIn(TakenWording(options[i], pick)) is int level)
                        lowest = Math.Min(lowest ?? level, level);
                }
            }
            return lowest;
        }
    }

    /// <summary>How many picks <paramref name="option"/> offers, indexed as <see cref="TakenWording"/> reads them.</summary>
    private static int PickCount(UnitOption option) =>
        option.IsType(OptionType.Upgrade) && option.SubOptions != null ? option.SubOptions.Count
        : option.Choices?.Count ?? 1;

    /// <summary>The lowest level the wording buys: its "Level N Wizard", or 1 for bare "Wizard Levels"; null when it buys none.</summary>
    private static int? WizardLevelIn(IEnumerable<string?> wording)
    {
        int? lowest = null;
        foreach (var text in wording)
        {
            if (text is null || !WizardLevelWording.IsMatch(text)) continue;
            var numbered = NumberedWizardLevel.Match(text);
            int level = numbered.Success ? int.Parse(numbered.Groups[1].Value) : 1;
            lowest = Math.Min(lowest ?? level, level);
        }
        return lowest;
    }

    /// <summary>True when a taken option, sub-option or choice buys a wizard level; see <see cref="CanCarryArcaneItems"/>.</summary>
    private bool HasTakenWizardLevel
    {
        get
        {
            var options = UnitEntry.Options;
            for (int i = 0; options != null && i < options.Count; i++)
            {
                var option = options[i];
                foreach (int choiceIdx in SelectedChoicesIn(i))
                {
                    if (TakenWording(option, choiceIdx).Any(t => t is not null && WizardLevelWording.IsMatch(t)))
                        return true;
                }
            }
            return false;
        }
    }

    /// <summary>The wording of what <paramref name="choiceIdx"/> takes in <paramref name="option"/>, as UpgradeCost reads it.</summary>
    private static IEnumerable<string?> TakenWording(UnitOption option, int choiceIdx)
    {
        if (option.IsType(OptionType.Upgrade) && option.SubOptions != null)
        {
            if (choiceIdx >= option.SubOptions.Count) return [];
            var sub = option.SubOptions[choiceIdx];
            return [sub.Upgrade, sub.Raw, .. (sub.Choices ?? []).Select(c => c.DisplayName)];
        }
        if (option.Choices != null)
            return choiceIdx < option.Choices.Count ? [option.Choices[choiceIdx].DisplayName] : [];
        return [option.Upgrade, option.Raw];
    }

    /// <summary>Points cap for this unit's magic standard. Null when the unit can't carry one.</summary>
    public int? BannerBudget =>
        ResolvedUnit.Options
            .FirstOrDefault(o => o.IsRole(CommandRole.StandardBearer) && o.SubOptions != null)?
            .SubOptions!
            .FirstOrDefault(s => s.IsType(OptionType.MagicStandard))?
            .PointsLimit;

    /// <summary>Extra points cost for carrying the Battle Standard, if eligible and enabled.</summary>
    public double BattleStandardCost =>
        Loadout.IsBattleStandardBearer
            ? ResolvedUnit.Options.FirstOrDefault(o => o.IsType(OptionType.BattleStandard))?.Points ?? 0
            : 0;

    /// <summary>True when this unit is a character that can carry the Battle Standard.</summary>
    public bool IsBattleStandardEligible =>
        ResolvedUnit.Options.Any(o => o.IsType(OptionType.BattleStandard));

    /// <summary>True when the unit is an eligible Battle Standard Bearer and its note lets it carry a magic standard with no points limit.</summary>
    public bool BattleStandardBannerOpen =>
        Loadout.IsBattleStandardBearer && IsBattleStandardEligible && ResolvedUnit.BattleStandardMagicStandard;

    /// <summary>Make the unit the Battle Standard Bearer or not; losing it drops the standard it carried as BSB.</summary>
    public void SetBattleStandardBearer(bool value)
    {
        if (!value && Loadout.IsBattleStandardBearer && BannerBudget is null)
            Loadout.SelectedBanner = null;
        Loadout.IsBattleStandardBearer = value;
    }

    /// <summary>
    /// Aggregate cost for faction upgrade selections. Rank-and-file units pay the rate on
    /// their own option (e.g. blessed_spawning at +2pts/model × spawnings × model count);
    /// an option with no rate charges each pick the points listed against it in the faction's
    /// extras — flat, or per model where a tiered price (Knightly Orders) says so.
    /// </summary>
    public double FactionUpgradeCost => ResolvedUnit.Options.Sum(FactionUpgradeCostOf);

    /// <summary>What the picks in the category <paramref name="option"/> offers cost; 0 when it offers none.</summary>
    public double FactionUpgradeCostOf(UnitOption option)
    {
        var category = FactionUpgradeCategoryFor(option);
        if (category is null) return 0;
        return Loadout.SelectedFactionUpgrades.TryGetValue(category, out var picks)
            ? FactionUpgradeCostOf(option, picks)
            : 0;
    }

    /// <summary>What <paramref name="picks"/> cost taken through <paramref name="option"/>, whether picked yet or not.</summary>
    private double FactionUpgradeCostOf(UnitOption option, IReadOnlyCollection<SelectedFactionUpgrade> picks)
    {
        if (picks.Count == 0) return 0;

        if (option.Points is null)
            return picks.Sum(p => p.PerModel ? p.PointsCost * ModelCount : p.PointsCost);

        double multiplier = option.PerModel == true ? ModelCount : 1;
        return option.Points.Value * multiplier * picks.Count;
    }

    private static readonly Regex MagicItemsWording =
        new(@"\bmagic\s+items\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// True when the option's book line spends the magic item allowance ("may take Quirks of
    /// Character and/or Magic Items up to a total of 100 points"), so its upgrades and the
    /// unit's magic items share one budget.
    /// </summary>
    public static bool SharesMagicItemAllowance(UnitOption option) =>
        option.Raw is not null && MagicItemsWording.IsMatch(option.Raw);

    /// <summary>Faction upgrade points spent out of the magic item allowance; see <see cref="SharesMagicItemAllowance"/>.</summary>
    public double AllowanceUpgradeCost =>
        ResolvedUnit.Options.Where(SharesMagicItemAllowance).Sum(FactionUpgradeCostOf);

    /// <summary>The categories whose paid picks count against the magic item allowance, for messages.</summary>
    public IReadOnlyList<string> AllowanceUpgradeCategories =>
        ResolvedUnit.Options
            .Where(o => SharesMagicItemAllowance(o) && FactionUpgradeCostOf(o) > 0)
            .Select(o => FactionUpgradeCategoryFor(o)!)
            .Distinct()
            .ToList();

    /// <summary>Everything charged to the magic item allowance: the items plus <see cref="AllowanceUpgradeCost"/>.</summary>
    public double MagicItemAllowanceSpent =>
        SelectedMagicItems.Sum(mi => mi.PointsCost) + AllowanceUpgradeCost;

    /// <summary>The magic item allowance less <see cref="MagicItemAllowanceSpent"/>; null when the unit has no allowance.</summary>
    public double? MagicItemAllowanceRemaining => ResolvedUnit.MagicItemAllowance - MagicItemAllowanceSpent;

    /// <summary>
    /// True when the option caps its own upgrades with a points limit ("May take engineering runes
    /// up to 50 points"), apart from any magic item allowance.
    /// </summary>
    public static bool HasOwnUpgradeLimit(UnitOption option) =>
        option.PointsLimit is not null && FactionUpgradeCategoryFor(option) is not null;

    /// <summary>The options offering <paramref name="category"/> that cap it; see <see cref="HasOwnUpgradeLimit"/>.</summary>
    private List<UnitOption> CappedUpgradeOptions(string category) =>
        ResolvedUnit.Options
            .Where(o => HasOwnUpgradeLimit(o) && FactionUpgradeCategoryFor(o) == category)
            .ToList();

    /// <summary>
    /// What is left under the tightest own limit of an option offering <paramref name="category"/>;
    /// negative when overspent, null when no such option carries a limit.
    /// </summary>
    public double? FactionUpgradeLimitRemaining(string category)
    {
        var capped = CappedUpgradeOptions(category);
        // Each option prices every pick of the category, so its limit is set against its own cost.
        return capped.Count == 0 ? null : capped.Min(o => o.PointsLimit!.Value - FactionUpgradeCostOf(o));
    }

    /// <summary>
    /// True when ticking <paramref name="candidate"/> in <paramref name="category"/> keeps the magic
    /// item allowance within its limit, or when the category does not spend it, and keeps every option
    /// offering the category within its own points limit. The picks are priced as
    /// <see cref="PicksAfterTick"/> leaves them, so a pick the tick replaces is not counted, and a
    /// tick the pick limit refuses is priced as the unchanged picks.
    /// </summary>
    public bool UpgradeFitsAllowance(string category, SelectedFactionUpgrade candidate)
    {
        var after = PicksAfterTick(category, candidate)
                    ?? Loadout.SelectedFactionUpgrades.GetValueOrDefault(category) ?? [];

        if (CappedUpgradeOptions(category).Any(o => FactionUpgradeCostOf(o, after) > o.PointsLimit!.Value))
            return false;

        if (ResolvedUnit.MagicItemAllowance is not { } allowance) return true;
        var sharing = ResolvedUnit.Options
            .Where(o => SharesMagicItemAllowance(o) && FactionUpgradeCategoryFor(o) == category)
            .ToList();
        if (sharing.Count == 0) return true;

        var spend = MagicItemAllowanceSpent
            - sharing.Sum(FactionUpgradeCostOf)
            + sharing.Sum(o => FactionUpgradeCostOf(o, after));
        return spend <= allowance;
    }

    /// <summary>
    /// What an upgrade's points text from the faction's extras costs this unit, or null when
    /// the text is tiered by troop type and names no tier for this one.
    /// </summary>
    public UpgradePrice? ResolveUpgradePrice(string? pointsText) =>
        UpgradePrice.Resolve(pointsText, TroopType, ResolvedUnit.Category);

    /// <summary>
    /// Resolve the factionUpgrades category an option offers. Options name their own category;
    /// the blessed_spawning type predates that field and is mapped for compatibility.
    /// </summary>
    public static string? FactionUpgradeCategoryFor(UnitOption option) =>
        !string.IsNullOrWhiteSpace(option.FactionUpgrade)
            ? option.FactionUpgrade
            : FactionUpgradeCategoryForType(option.GetOptionType());

    /// <summary>Map an option type to the factionUpgrades category name.</summary>
    public static string? FactionUpgradeCategoryForType(OptionType? optionType) => optionType switch
    {
        OptionType.BlessedSpawning => "blessed_spawnings",
        _ => null,
    };

    // "take" or "upgraded to" must lead, so "up to a total of 100 points" does not count.
    private static readonly Regex SingleChoiceWording =
        new(@"\b(?:take|upgraded to)\s+(?:a|an|one)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// True when the option's own book line offers one upgrade of its family ("May be upgraded
    /// to a Knightly Order", "may take one Saga") rather than any number of them ("may take
    /// Gifts of Khaine and/or Magic Items").
    /// </summary>
    public static bool IsSingleChoice(UnitOption option) =>
        option.Raw is not null && SingleChoiceWording.IsMatch(option.Raw);

    /// <summary>
    /// The most picks this unit may take from <paramref name="category"/>, or null when unlimited:
    /// a limit the army book's chapter intro sets, else one when an option offering the category
    /// reads as one of its family (<see cref="IsSingleChoice"/>).
    /// </summary>
    public int? MaxPicks(string category) =>
        ChapterIntroLimit(category, ResolvedUnit)
        ?? (ResolvedUnit.Options.Any(o => FactionUpgradeCategoryFor(o) == category && IsSingleChoice(o)) ? 1 : null);

    // The export drops chapter intros, so these limits are hard-coded from the books.
    private static int? ChapterIntroLimit(string category, Unit unit) => category switch
    {
        // "Lords may take up to 3 Blessed Spawnings. Heroes, Core and Special units may take up to 2."
        "blessed_spawnings" => unit.Category switch
        {
            UnitCategory.Lords => 3,
            // WAR and wap-v3 merge Lords and Heroes; the book's Lords carry 100 pts of magic items, its Heroes 50.
            UnitCategory.Characters => unit.MagicItemAllowance >= 100 ? 3 : 2,
            UnitCategory.Heroes or UnitCategory.Core or UnitCategory.Special => 2,
            _ => null,
        },
        _ => null,
    };

    /// <summary>
    /// The picks a tick of <paramref name="pick"/> would leave in <paramref name="category"/>, or
    /// null when the tick is refused because a limit above one is already full. Re-ticking a
    /// name already taken replaces it in place. Never changes the loadout.
    /// </summary>
    public IReadOnlyList<SelectedFactionUpgrade>? PicksAfterTick(string category, SelectedFactionUpgrade pick)
    {
        List<SelectedFactionUpgrade> current =
            Loadout.SelectedFactionUpgrades.TryGetValue(category, out var picks) ? picks : [];

        if (current.Any(p => p.Name == pick.Name))
            return current.Select(p => p.Name == pick.Name ? pick : p).ToList();

        var max = MaxPicks(category);
        if (max == 1) return [pick];
        if (max is null || current.Count < max) return [.. current, pick];
        return null;
    }

    /// <summary>
    /// Tick or untick a faction upgrade, returning whether the loadout now matches the request.
    /// At a limit of one a tick replaces the current pick; at a higher limit a tick on a full
    /// category is refused and leaves the picks unchanged. Unticking removes that pick.
    /// </summary>
    public bool ToggleFactionUpgrade(string category, SelectedFactionUpgrade pick, bool isChecked)
    {
        if (!Loadout.SelectedFactionUpgrades.TryGetValue(category, out var picks))
            Loadout.SelectedFactionUpgrades[category] = picks = [];

        if (!isChecked)
        {
            picks.RemoveAll(p => p.Name == pick.Name);
            return true;
        }

        if (PicksAfterTick(category, pick) is not { } after) return false;
        picks.Clear();
        picks.AddRange(after);
        return true;
    }

    /// <summary>
    /// Set how many copies of an upgrade this unit takes. Zero removes the pick; more copies
    /// than <see cref="UpgradePrice.MaxCopies"/> allows take the most it allows. A cumulative
    /// rune ("15/25/50") is priced as the total for its copies, anything else as one pick.
    /// The copies of one name are one pick against <see cref="MaxPicks"/>, placed as
    /// <see cref="PicksAfterTick"/> places a tick. Returns whether the loadout now matches the request.
    /// </summary>
    public bool SetFactionUpgradeCopies(string category, string name, int copies, string? pointsText)
    {
        if (!Loadout.SelectedFactionUpgrades.TryGetValue(category, out var picks))
            Loadout.SelectedFactionUpgrades[category] = picks = [];

        copies = Math.Clamp(copies, 0, UpgradePrice.MaxCopies(pointsText));
        if (copies == 0)
        {
            picks.RemoveAll(p => p.Name == name);
            return true;
        }

        var price = ResolveUpgradePrice(pointsText) ?? default;
        var points = UpgradePrice.IsCumulative(pointsText)
            ? UpgradePrice.CumulativeTotal(pointsText, copies)
            : price.Points;
        var pick = new SelectedFactionUpgrade(name, points, price.PerModel, copies);

        if (PicksAfterTick(category, pick) is not { } after) return false;
        picks.Clear();
        picks.AddRange(after);
        return true;
    }

    // ─── Parsed base data ────────────────────────────────────────

    public TroopTypeInfo TroopType { get; }
    public int BaseWidthMm { get; }
    public ParsedSpecialRules SpecialRules { get; }

    /// <summary>
    /// Only the rules the army book scopes to the mount by name — the "Mighty Blow (2)" of
    /// "Mighty Blow (2) (War Boars only)". Empty for almost every unit, because a unit's special
    /// rules belong to its riders: a Dark Elf's Murderous Prowess is not its Cold One's.
    /// </summary>
    public ParsedSpecialRules MountSpecialRules { get; } = new();
    public List<CloseCombatWeaponKey> BaseWeaponKeys { get; }
    public List<ArmourKey> BaseArmourKeys { get; }

    // ─── Modifier system ─────────────────────────────────────────

    /// <summary>
    /// Faction ability selections (Shadow Dances, Tree Aspects) expressed as ordinary
    /// modifiers, so their effects flow through the same pipeline as magic items and
    /// spells instead of being special-cased in the combat engine.
    /// </summary>
    private IEnumerable<UnitModifier> FactionAbilityModifiers
    {
        get
        {
            switch (SelectedShadowDance)
            {
                case ShadowDance.WhirlingDeath:
                    yield return new UnitModifier
                    {
                        Label = "Whirling Death", Source = "Faction Ability",
                        RuleOverrides = new ParsedSpecialRules { KillingBlow = true, ArmourPiercing = 1 },
                    };
                    break;
                case ShadowDance.StormOfBlades:
                    yield return new UnitModifier
                    {
                        Label = "Storm of Blades", Source = "Faction Ability",
                        AttacksBonus = 1,
                    };
                    break;
                case ShadowDance.TheShadowsCoil:
                    yield return new UnitModifier
                    {
                        Label = "The Shadows Coil", Source = "Faction Ability",
                        RuleOverrides = new ParsedSpecialRules { Minus1ToBeHit = true },
                    };
                    break;
                case ShadowDance.WovenMist:
                    yield return new UnitModifier
                    {
                        Label = "Woven Mist", Source = "Faction Ability",
                        RuleOverrides = new ParsedSpecialRules { AlwaysStrikesFirst = true },
                    };
                    break;
            }

            switch (SelectedTreeAspect)
            {
                case TreeAspect.Birch:
                    yield return new UnitModifier
                    {
                        Label = "Birch", Source = "Faction Ability",
                        AttacksBonus = 1,
                    };
                    break;
                case TreeAspect.Oak:
                    yield return new UnitModifier
                    {
                        Label = "Oak", Source = "Faction Ability",
                        ToughnessBonus = 1,
                    };
                    break;
                case TreeAspect.Willow:
                    yield return new UnitModifier
                    {
                        Label = "Willow", Source = "Faction Ability",
                        RuleOverrides = new ParsedSpecialRules { Minus1ToBeHit = true },
                    };
                    break;
            }
        }
    }

    /// <summary>All modifiers combined: magic items + faction abilities + standalone modifiers.</summary>
    private IEnumerable<UnitModifier> AllModifiers =>
        SelectedMagicItems.Select(mi => mi.Modifier)
            .Concat(FactionAbilityModifiers)
            .Concat(Modifiers);

    /// <summary>
    /// Aggregate of all modifiers — stat bonuses summed, booleans ORed, invulnerable saves combined. The rider's
    /// (<see cref="FighterProfile"/>'s); a mount has <see cref="WholeModelModifier"/>.
    /// </summary>
    public UnitModifier AggregateModifier => UnitModifier.Aggregate(AllModifiers);

    /// <summary>
    /// The modifiers on rider and mount alike: faction abilities and standalone modifiers. WAR's Cavalry notes: magic
    /// items "only apply to the rider", but any other effect on characteristics or dice rolls "affect both the rider and
    /// mount". Its rule grants are still the rider's alone, as a unit's special rules are.
    /// </summary>
    public UnitModifier WholeModelModifier => UnitModifier.Aggregate(FactionAbilityModifiers.Concat(Modifiers));

    /// <summary>
    /// The rules its modifiers grant, as WAR names them ("Magical Ward (5+)"), repeats included. A modifier that lists
    /// its rules by name itself is left out: <see cref="EffectiveSpecialRules"/> names those.
    /// </summary>
    public IReadOnlyList<string> GrantedRuleNames => AllModifiers
        .Select(m => m.RuleOverrides)
        .OfType<ParsedSpecialRules>()
        .Where(r => r.AllRuleNames.Count == 0)
        .SelectMany(NamesOf)
        .ToList();

    // Every rule ModifierEditor or a faction ability can grant.
    private static IEnumerable<string> NamesOf(ParsedSpecialRules rules)
    {
        if (rules.WardSave is { } ward) yield return $"Magical Ward ({ward}+)";
        if (rules.Regeneration is { } regeneration) yield return $"Regeneration ({regeneration}+)";
        if (rules.ArmourPiercing is { } piercing) yield return $"Armour Piercing ({piercing})";
        if (rules.MultipleWounds is { } wounds) yield return $"Multiple Wounds ({wounds})";
        if (rules.MultipleWoundsRoll is { } roll) yield return $"Multiple Wounds ({roll})";
        if (rules.KillingBlow) yield return "Killing Blow";
        if (rules.HeroicKillingBlow) yield return "Heroic Killing Blow";
        if (rules.FlamingAttacks) yield return "Flaming Attacks";
        if (rules.PoisonedAttacks) yield return "Poisoned Attacks";
        if (rules.MagicalAttacks) yield return "Magical Attacks";
        if (rules.IgnoresArmourSaves) yield return "Ignores Armour Saves";
        if (rules.AlwaysStrikesFirst) yield return "Always Strikes First";
        if (rules.AlwaysStrikesLast) yield return "Always Strikes Last";
        if (rules.Hatred) yield return rules.HatredTarget is { } target ? $"Hatred ({target})" : "Hatred";
        if (rules.Frenzy) yield return "Frenzy";
        if (rules.DevastatingCharge) yield return "Devastating Charge";
        if (rules.Fear) yield return "Fear";
        if (rules.Terror) yield return "Terror";
        if (rules.Ethereal) yield return "Ethereal";
        // The Shadows Coil and the Willow Aspect: "attacks against the model suffer -1 To Hit", which has no rule name.
        if (rules.Minus1ToBeHit) yield return "Attackers suffer -1 To Hit";
    }

    private ParsedSpecialRules? _unitRules;

    /// <summary>
    /// The unit's own rules with those its troop type grants every model, unit-wide, before any
    /// modifier — the rules line the roster prints. A rule the entry states itself replaces the
    /// one its type grants: a Rhinox Chariot lists its Impact Hits (D3), not the Chariot's D6
    /// (see <see cref="ParsedSpecialRules.WithGranted"/>).
    /// </summary>
    public ParsedSpecialRules UnitRules => _unitRules ??= SpecialRules.WithGranted(TroopType.GrantedRules);

    /// <summary>
    /// Base special rules, with the troop type's granted rules, merged with all modifier rule
    /// overrides, and the ward of its mount beside a save of the rider's own. Use this instead of
    /// <see cref="SpecialRules"/> in combat calculations.
    /// </summary>
    public ParsedSpecialRules EffectiveSpecialRules
    {
        get
        {
            var aggregate = AggregateModifier;
            return WithoutLostFrenzy(aggregate.RuleOverrides != null
                ? UnitRules.Merge(aggregate.RuleOverrides)
                : UnitRules).WithMountsWard(MountSpecialRules.MagicalWard);
        }
    }

    private ParsedSpecialRules WithoutLostFrenzy(ParsedSpecialRules rules) =>
        FrenzyLost && rules.Frenzy && !NeverLosesFrenzy
            ? rules with { Frenzy = false, SecondFrenzy = false }
            : rules;

    // ─── Constructors ────────────────────────────────────────────

    /// <summary>
    /// Construct from a fully-resolved <see cref="Domain.Unit"/>.
    /// No parsing happens here — all data is pre-resolved by the repository.
    /// </summary>
    public UnitConfiguration(Unit unit)
    {
        ResolvedUnit = unit;
        UnitEntry = unit.RawEntry;
        PrimaryProfile = unit.BaseModel.Stats;
        MountProfile = unit.Mount?.Stats;
        SecondProfile = unit.SecondProfile;
        TroopType = unit.BaseModel.TroopType;
        BaseWidthMm = unit.BaseWidthMm;
        SpecialRules = unit.BaseModel.SpecialRules;
        MountSpecialRules = unit.Mount?.SpecialRules ?? new ParsedSpecialRules();
        BaseWeaponKeys = unit.BaseModel.Weapons.Select(w => w.Key).ToList();
        BaseArmourKeys = unit.BaseModel.Armour.Select(a => a.Key).ToList();

        // Defaults
        ModelCount = unit.BaseModel.TroopType.IsCharacter ? 1 : unit.MinUnitSize;
        Frontage = unit.BaseModel.TroopType.IsCharacter ? 1 : unit.BaseModel.TroopType.MinRankWidth;
        SelectedWeapon = unit.BaseModel.Weapons
            .Select(w => w.Key)
            .FirstOrDefault(CloseCombatWeaponKey.HandWeapon);
    }

    // ─── Resolved equipment access ───────────────────────────────

    /// <summary>Get the selected weapon as a resolved <see cref="Weapon"/> domain object.</summary>
    public Weapon? GetSelectedResolvedWeapon()
    {
        return ResolvedUnit.BaseModel.Weapons
            .FirstOrDefault(w => w.Key == SelectedWeapon);
    }

    /// <summary>
    /// The Parry the model has before any combat modifier: its own special rule, its weapon's, and a shield
    /// or buckler's when it fights with a hand weapon, combined — PARRY "is cumulative with other sources of
    /// Parry" — never better than 4+ by combining (<see cref="InvulnerableSave"/>). Null when it has
    /// none. The negations that depend on the attacker — a Strength gap, or a split profile —
    /// belong to the attack and are applied by <c>AttackResolver</c>, not here.
    /// </summary>
    /// <param name="selectedWeapon">
    /// The resolved <see cref="SelectedWeapon"/>. Passed in because falling back to the core
    /// weapon table needs the repository, which this type has no handle on.
    /// </param>
    public int? BaseParry(Weapon? selectedWeapon)
    {
        int? parry = EffectiveSpecialRules.Parry;

        if (selectedWeapon?.Rules.Parry is { } weaponParry)
            parry = parry is { } own ? InvulnerableSave.Combine(own, weaponParry) : weaponParry;

        if (SelectedWeapon == CloseCombatWeaponKey.HandWeapon)
        {
            foreach (var armourKey in EffectiveArmour)
            {
                if (ResolvedUnit.AvailableArmour.TryGetValue(armourKey, out var armour)
                    && armour.ParryValue is { } shieldParry)
                {
                    parry = parry is { } sofar ? InvulnerableSave.Combine(sofar, shieldParry) : shieldParry;
                }
            }
        }

        return parry;
    }

    /// <summary>
    /// Pre-compute base armour modifier from resolved <see cref="Armour"/> objects,
    /// including equipment upgrades. Uses <see cref="Unit.AvailableArmour"/> for lookup.
    /// </summary>
    public int ComputeBaseArmourModifier()
    {
        int totalModifier = 0;
        var effectiveArmour = EffectiveArmour;

        foreach (var armourKey in effectiveArmour)
        {
            if (ResolvedUnit.AvailableArmour.TryGetValue(armourKey, out var armour))
                totalModifier += armour.CombatSaveModifier;
        }

        var rules = EffectiveSpecialRules;

        if (rules.NaturalArmour.HasValue)
            totalModifier += 7 - rules.NaturalArmour.Value;

        if (TroopType.IntrinsicArmourSave.HasValue)
            totalModifier += 7 - TroopType.IntrinsicArmourSave.Value;

        bool hasConventionalArmour = effectiveArmour.Any(IsBodyArmour);

        if (rules.ChaosArmour && hasConventionalArmour)
            totalModifier += 1;

        if (rules.GromrilArmour && hasConventionalArmour)
            totalModifier += 1;

        totalModifier += AggregateModifier.ArmourSaveBonus ?? 0;

        return totalModifier;
    }

    // ─── Effective Equipment (base + upgrades - replacements) ────

    /// <summary>
    /// All close combat weapon keys the unit currently has, considering base equipment and selected upgrades.
    /// </summary>
    public List<CloseCombatWeaponKey> EffectiveWeapons
    {
        get
        {
            var weapons = new List<CloseCombatWeaponKey>(BaseWeaponKeys);
            ApplyWeaponUpgrades(weapons);
            return weapons;
        }
    }

    /// <summary>
    /// The weapon an army-list entry fights with when nobody picks one: the one it paid for if
    /// it took any, since nobody buys a great weapon to fight with the hand weapon beside it.
    /// </summary>
    public CloseCombatWeaponKey ListedWeapon
    {
        get
        {
            var weapons = EffectiveWeapons;
            foreach (var key in weapons)
                if (!BaseWeaponKeys.Contains(key))
                    return key;

            return weapons.Count > 0 ? weapons[0] : CloseCombatWeaponKey.HandWeapon;
        }
    }

    /// <summary>
    /// Fight with <paramref name="key"/>, and make each close combat weapon group agree: pick
    /// the choice that brings it, or drop a weapon pick that doesn't. A non-weapon pick in a
    /// mixed group (Shields beside Great weapons) stays, as do checkbox-owned "choose any" picks.
    /// </summary>
    public void FightWith(CloseCombatWeaponKey key)
    {
        SelectedWeapon = key;
        if (UnitEntry.Options == null) return;

        var wanted = key.ToJsonKey();
        for (int i = 0; i < UnitEntry.Options.Count; i++)
        {
            var option = UnitEntry.Options[i];
            if (!option.IsType(OptionType.Equipment) || option.Choices == null) continue;
            if (SelectedMultiUpgrades.ContainsKey(i)) continue;
            if (!option.Choices.Any(HasCloseCombatWeapon)) continue;

            int match = option.Choices.FindIndex(c => c.Name.Any(n =>
                EquipmentParser.TryNormalize(n, out var k, out _) && k == wanted));

            if (match >= 0)
                SelectedUpgrades[i] = match;
            else if (SelectedUpgrades.TryGetValue(i, out var current)
                     && current >= 0 && current < option.Choices.Count
                     && HasCloseCombatWeapon(option.Choices[current]))
                SelectedUpgrades.Remove(i);
        }
    }

    /// <summary>True when a choice brings at least one close combat weapon.</summary>
    private static bool HasCloseCombatWeapon(OptionChoice choice) =>
        choice.Name.Any(n => OptionLayout.KindOf(n) == GearKind.CloseCombatWeapon);

    /// <summary>
    /// All armour keys the unit currently has, considering base equipment and selected upgrades.
    /// </summary>
    public List<ArmourKey> EffectiveArmour
    {
        get
        {
            var armour = new List<ArmourKey>(BaseArmourKeys);
            ApplyArmourUpgrades(armour);
            KeepBestBodyArmour(armour);
            return armour;
        }
    }

    /// <summary>True for the mutually exclusive body armour suits.</summary>
    public static bool IsBodyArmour(ArmourKey key) =>
        key is ArmourKey.LightArmour or ArmourKey.MediumArmour or ArmourKey.HeavyArmour;

    /// <summary>
    /// A model wears one suit of body armour: light, medium and heavy are alternatives, so
    /// taking heavy armour over a medium-armoured base replaces it rather than adding to it.
    /// Shields, bucklers and barding are separate pieces and keep stacking.
    /// </summary>
    /// <remarks>
    /// Applied here rather than in the upgrade path so it also covers extracted equipment
    /// strings that list two suits at once. An explicit "replace" option removes the replaced
    /// suit before this runs, so a deliberate downgrade still works.
    /// </remarks>
    private static void KeepBestBodyArmour(List<ArmourKey> keys)
    {
        var worn = keys.Where(IsBodyArmour).ToList();
        if (worn.Count <= 1) return;

        var best = worn.OrderByDescending(BodyArmourRank).First();
        keys.RemoveAll(k => IsBodyArmour(k) && k != best);
    }

    private static int BodyArmourRank(ArmourKey key) => key switch
    {
        ArmourKey.HeavyArmour => 3,
        ArmourKey.MediumArmour => 2,
        ArmourKey.LightArmour => 1,
        _ => 0,
    };

    private void ApplyWeaponUpgrades(List<CloseCombatWeaponKey> keys)
    {
        if (UnitEntry.Options == null) return;

        for (int i = 0; i < UnitEntry.Options.Count; i++)
        {
            var option = UnitEntry.Options[i];
            if (!option.IsType(OptionType.Equipment) || option.Choices == null) continue;

            foreach (int choiceIdx in SelectedChoicesIn(i))
            {
                if (choiceIdx >= option.Choices.Count) continue;

                var choice = option.Choices[choiceIdx];

                // Handle replace: remove the replaced item
                string? replaces = choice.Replaces ?? option.Replaces;
                if (option.IsAction(OptionAction.Replace) && replaces != null)
                {
                    if (EquipmentParser.TryNormalize(replaces, out var replacedKey, out bool replacedIsWeapon)
                        && replacedIsWeapon
                        && CloseCombatWeaponKeyExtensions.TryFromJsonKey(replacedKey, out var replacedEnumKey))
                    {
                        keys.Remove(replacedEnumKey);
                    }
                }

                // Add the selected items
                foreach (var name in choice.Name)
                {
                    if (EquipmentParser.TryNormalize(name, out var key, out bool itemIsWeapon)
                        && itemIsWeapon
                        && CloseCombatWeaponKeyExtensions.TryFromJsonKey(key, out var enumKey)
                        && !keys.Contains(enumKey))
                    {
                        keys.Add(enumKey);
                    }
                }
            }
        }
    }

    private void ApplyArmourUpgrades(List<ArmourKey> keys)
    {
        if (UnitEntry.Options == null) return;

        for (int i = 0; i < UnitEntry.Options.Count; i++)
        {
            var option = UnitEntry.Options[i];
            if (!option.IsType(OptionType.Equipment) || option.Choices == null) continue;

            foreach (int choiceIdx in SelectedChoicesIn(i))
            {
                if (choiceIdx >= option.Choices.Count) continue;

                var choice = option.Choices[choiceIdx];

                // Handle replace: remove the replaced item
                string? replaces = choice.Replaces ?? option.Replaces;
                if (option.IsAction(OptionAction.Replace) && replaces != null)
                {
                    if (EquipmentParser.TryNormalize(replaces, out var replacedKey, out bool replacedIsWeapon)
                        && !replacedIsWeapon
                        && ArmourKeyExtensions.TryFromJsonKey(replacedKey, out var replacedEnumKey))
                    {
                        keys.Remove(replacedEnumKey);
                    }
                }

                // Add the selected items
                foreach (var name in choice.Name)
                {
                    if (EquipmentParser.TryNormalize(name, out var key, out bool itemIsWeapon)
                        && !itemIsWeapon
                        && ArmourKeyExtensions.TryFromJsonKey(key, out var enumKey)
                        && !keys.Contains(enumKey))
                    {
                        keys.Add(enumKey);
                    }
                }
            }
        }
    }

    // ─── Combat Stats ────────────────────────────────────────────

    /// <summary>
    /// Calculate effective strength for a given weapon. Weapon Mighty Blow and unit Mighty Blow
    /// are cumulative — see <see cref="ApplyMightyBlow"/>.
    /// </summary>
    public int EffectiveStrength(Weapon? weapon, bool isCharging, int combatRound,
        int weaponMightyBlow = 0)
    {
        int baseS = UnitModifier.Modified(FighterProfile.S ?? 3, AggregateModifier.StrengthBonus);
        int s = weapon?.Strength.Resolve(baseS) ?? baseS;
        return ApplyMightyBlow(s, isCharging, combatRound, weaponMightyBlow);
    }

    private int ApplyMightyBlow(int strength, bool isCharging, int combatRound, int weaponMightyBlow)
    {
        var rules = FighterRules;

        // "This rule is cumulative with other sources of Mighty Blow" — 2.32 p63 and 3.11 p64 use
        // the same sentence, so this is not a v3 divergence. Six close-combat weapons grant Mighty
        // Blow in each system, so taking the max understated first-round Strength on every unit
        // that had a bonus of its own as well: Orc Boar Boyz carry Mighty Blow (1) and may take a
        // light lance, itself Mighty Blow (1), and so strike at +2 rather than +1.
        int bonus = combatRound == 1 ? (rules.MightyBlow ?? 0) + weaponMightyBlow : 0;

        // Thunderous Charge grants "the Mighty Blow (2) special rule in turns when it charges", and
        // v3's Tusker Charge the same with (1). Those are keyed on the charge rather than the
        // round, and Mighty Blow covers the difference itself: "If a unit would gain Mighty Blow in
        // a round of close combat after the first for any reason, treat this as the first round of
        // combat for that purpose." In practice the engine only charges in round one, so this
        // matters to the rule's meaning rather than to any current simulation.
        if (isCharging && rules.ThunderousCharge)
            bonus += 2;
        if (isCharging && rules.TuskerCharge)
            bonus += 1;

        return strength + bonus;
    }

    /// <summary>Calculate effective armour save value (lower is better, 7+ = no save).</summary>
    public int EffectiveArmourSave(int attackerStrength, int attackerAP, int strengthModifier)
    {
        int totalModifier = ComputeBaseArmourModifier();
        return ApplyArmourPenalty(totalModifier, attackerAP, strengthModifier);
    }

    /// <summary>
    /// Fast path: uses a pre-computed base armour modifier to avoid per-call lookups.
    /// </summary>
    public int EffectiveArmourSaveFast(int baseArmourModifier, int attackerAP, int strengthModifier)
    {
        return ApplyArmourPenalty(baseArmourModifier, attackerAP, strengthModifier);
    }

    private static int ApplyArmourPenalty(int totalModifier, int attackerAP, int strengthModifier)
    {
        if (totalModifier == 0) return 7;
        int baseSave = 7 - totalModifier;
        int penalty = (-strengthModifier) + attackerAP;
        int modifiedSave = baseSave + penalty;
        return Math.Max(modifiedSave, 2);
    }

    /// <summary>
    /// The WS attackers hit against: the higher of the fighter's with every bonus and, for a split profile, the other
    /// profile's with the <see cref="WholeModelModifier"/>'s.
    /// </summary>
    public int BestWS => HighestOf(FighterProfile, CrewFightsAsRider ? PrimaryProfile : MountProfile, p => p.WS, 1, m => m.WeaponSkillBonus);

    /// <summary>The T attackers wound against: the higher of the rider's with every bonus and the mount's with the <see cref="WholeModelModifier"/>'s.</summary>
    public int BestT => HighestOf(PrimaryProfile, MountProfile, p => p.T, 3, m => m.ToughnessBonus);

    /// <summary>
    /// A model's Wounds: the higher of the rider's with every bonus and the mount's with the <see cref="WholeModelModifier"/>'s
    /// (a missing W counts as 1), as items apply to the rider. At least 1: a penalty cannot field a model that is already slain.
    /// </summary>
    public int BestW => Math.Max(1, HighestOf(PrimaryProfile, MountProfile, p => p.W, 1, m => m.WoundsBonus));

    // WAR's Cavalry notes: "always use the highest Weapon Skill, Toughness and Wounds value from either the rider or the mount".
    private int HighestOf(ProfileEntry rider, ProfileEntry? other,
        Func<ProfileEntry, int?> stat, int missing, Func<UnitModifier, int?> bonus)
    {
        int riders = UnitModifier.Modified(stat(rider) ?? missing, bonus(AggregateModifier));
        return other is null
            ? riders
            : Math.Max(riders, UnitModifier.Modified(stat(other) ?? missing, bonus(WholeModelModifier)));
    }

    /// <summary>
    /// The Strength of the model's body (<see cref="BodyProfile"/>), which its impact hits and Stomp strike at: with the
    /// <see cref="WholeModelModifier"/>'s bonus, and its magic items' where the body is the fighter, a magic weapon's never.
    /// </summary>
    public int BodyStrength => UnitModifier.Modified(BodyProfile.S ?? PrimaryProfile.S ?? 3,
        BodyIsTheMount || CrewFightsAsRider ? WholeModelModifier.StrengthBonus : BonusWithoutMagicWeapon(m => m.StrengthBonus));

    /// <summary>PARRY's "the model's own Strength value": its fighter's with every bonus but a magic weapon's.</summary>
    public int OwnStrength => UnitModifier.Modified(FighterProfile.S ?? 3, BonusWithoutMagicWeapon(m => m.StrengthBonus));

    /// <summary>
    /// CHARACTERISTIC TESTS: the Initiative a model tests against, the highest of its values, its fighter's (the crew's
    /// where it fights in the body's place) with its Initiative bonus, or the other profile's with the
    /// <see cref="WholeModelModifier"/>'s; null where it has none, which always fails. A weapon's bonus is left out: a weapon's characteristic bonuses "cannot be used for characteristic tests".
    /// </summary>
    public int? InitiativeForTests
    {
        get
        {
            int? rider = FighterProfile.I is int i
                ? UnitModifier.Modified(i, BonusWithoutMagicWeapon(m => m.InitiativeBonus)) : null;
            var other = CrewFightsAsRider ? PrimaryProfile : MountProfile;
            if (other?.I is not int printed) return rider;
            int others = UnitModifier.Modified(printed, WholeModelModifier.InitiativeBonus);
            return others > (rider ?? 0) ? others : rider;
        }
    }

    /// <summary>THE RED THIRST restores a Wound "up to their starting value (excluding additional Wounds from mounts)": the rider's own.</summary>
    public int RiderWounds => UnitModifier.Modified(PrimaryProfile.W ?? 1, AggregateModifier.WoundsBonus);

    private static readonly Regex BloodlessType = new(@"\b(?:Animated Construct|Daemon|Forest Spirit|Vampire)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>THE RED THIRST: "does not work against Animated Constructs, Daemons, Forest Spirits or Vampires", by rule or by troop type.</summary>
    public bool IsBloodless =>
        SpecialRules.AnimatedConstruct || SpecialRules.Daemonic || SpecialRules.ForestSpirit || SpecialRules.Vampiric
        || BloodlessType.IsMatch(UnitEntry.TroopType ?? "");

    /// <summary>
    /// CURSE OF THE NECROPOLIS: the hits a model removed from play causes, "D6 Strength 5 hits (if the model was a Tomb
    /// King), D6 Strength 4 hits (if the model was a Tomb Prince) or D3 Strength 3 Hits (if the model was a Mummy)", which
    /// its name or troop type says; null without the rule.
    /// </summary>
    public (string Hits, int Strength)? NecropolisCurse =>
        !SpecialRules.CurseOfTheNecropolis ? null
        : IsCalled("Tomb King") ? ("D6", 5)
        : IsCalled("Tomb Prince") ? ("D6", 4)
        : ("D3", 3);

    private bool IsCalled(string title) =>
        ResolvedUnit.Name.Contains(title, StringComparison.OrdinalIgnoreCase)
        || UnitEntry.TroopType?.Contains(title, StringComparison.OrdinalIgnoreCase) == true;

    // One bonus summed over every modifier but a magic weapon's, which counts only when striking with the weapon.
    private int BonusWithoutMagicWeapon(Func<UnitModifier, int?> bonus)
    {
        int sum = 0;
        foreach (var item in SelectedMagicItems)
            if (item.Category != MagicItemCategories.MagicWeapon)
                sum += bonus(item.Modifier) ?? 0;
        foreach (var modifier in FactionAbilityModifiers.Concat(Modifiers))
            sum += bonus(modifier) ?? 0;
        return sum;
    }

    /// <summary>
    /// MAGICAL ATTACKS: "All attacks made by spells and magic items are Magical Attacks", so a character's selected
    /// magic weapon makes its own close combat attacks magical, not its mount's. Only a character's: in a unit the
    /// weapon is its champion's, whom the engine does not field apart from the rank and file.
    /// </summary>
    public bool MagicWeaponMakesAttacksMagical
    {
        get
        {
            if (!TroopType.IsCharacter) return false;
            foreach (var item in SelectedMagicItems)
                if (item.Category == MagicItemCategories.MagicWeapon)
                    return true;
            return false;
        }
    }

    /// <summary>
    /// Whether the model's second profile fights, as its mount or its crew (beside the priced
    /// profile, or in its place: <see cref="CrewFightsAsRider"/>). The books call it a split
    /// profile, and distinguish it from a model of a mounted troop type that has no separate mount
    /// line. The repository fields a second profile only where <see cref="ResolveMountRole"/> says it fights.
    /// </summary>
    public bool HasMount => MountProfile != null;

    /// <summary>What <see cref="MountProfile"/> is to the priced model: its mount, or its crew.</summary>
    public MountRole MountRole => ResolvedUnit.MountRole;

    /// <summary>
    /// Whether the crew fights in the priced body's place: the entry names a crew, the second
    /// profile fights as that crew, and the body's WS and A are "–" (a Tiranoc Chariot, a Bolt Thrower).
    /// The crew then makes the unit's attacks with its weapon and rules, and no second attack.
    /// </summary>
    public bool CrewFightsAsRider => CrewFightsInTheBodysPlace(UnitEntry, PrimaryProfile, MountRole);

    private static bool CrewFightsInTheBodysPlace(UnitEntry entry, ProfileEntry primary, MountRole role) =>
        role == MountRole.Crew && MakesNoAttacks(primary) && !string.IsNullOrWhiteSpace(entry.Crew);

    /// <summary>
    /// The profile whose WS, S, I and A the unit's own attacks use: the crew where
    /// <see cref="CrewFightsAsRider"/>, else the priced profile. T, W and the body's blows stay on
    /// <see cref="PrimaryProfile"/>.
    /// </summary>
    public ProfileEntry FighterProfile => CrewFightsAsRider ? MountProfile! : PrimaryProfile;

    /// <summary>
    /// The rules arming the unit's own attacks: <see cref="EffectiveSpecialRules"/>, plus the
    /// rules the book scopes to the crew where it fights in the body's place ("Killing Blow
    /// (Bloodletter only)"); the unit's own and modifier rules win, and flags OR.
    /// </summary>
    public ParsedSpecialRules FighterRules => WithEnsorcelledWeapons(CrewFightsAsRider
        ? WithoutLostFrenzy(EffectiveSpecialRules.Merge(MountSpecialRules))
        : EffectiveSpecialRules);

    private static readonly ParsedSpecialRules EnsorcelledHandWeapon = new() { ArmourPiercing = 1, MagicalAttacks = true };

    // ENSORCELLED WEAPONS: "the Armour Piercing (1) and Magical Attacks special rules when using hand weapons", one or two.
    private ParsedSpecialRules WithEnsorcelledWeapons(ParsedSpecialRules rules) =>
        rules.EnsorcelledWeapons && SelectedWeapon is CloseCombatWeaponKey.HandWeapon or CloseCombatWeaponKey.TwoAdditionalHandWeapons
            ? rules.Merge(EnsorcelledHandWeapon)
            : rules;

    /// <summary>FLAMING ATTACKS: a model of the unit that fights has them, its fighter or a mount with attacks of its own.</summary>
    public bool FightsWithFlamingAttacks =>
        FighterRules.FlamingAttacks || (MountSpecialRules.FlamingAttacks && MountAttacks() > 0);

    /// <summary>
    /// The Leadership the unit tests with: its fighter's, else the priced profile's, else 7. A MIXED UNIT's tests "are taken
    /// using the unit's highest Leadership value", its handlers' or its champion's included.
    /// </summary>
    public int Leadership =>
        (SpecialRules.MixedUnit ? UnitEntry.Profiles.Max(p => p.Ld) : FighterProfile.Ld ?? PrimaryProfile.Ld) ?? 7;

    /// <summary>
    /// The model's body, whose Strength its impact hits and Stomp are struck at: the mount where
    /// the priced model rides one with T or W (a horse, a dragon, a Drake, Esske, Ghurk, Settra's
    /// Chariot of the Gods), else the priced model itself (a chariot's or crewed monster's body,
    /// Ku'gath, whose Palanquin has neither T nor W, a model on foot).
    /// </summary>
    public ProfileEntry BodyProfile => BodyIsTheMount ? MountProfile! : PrimaryProfile;

    /// <summary>
    /// The rules arming the body's blows, its impact hits and Stomp: <see cref="MountSpecialRules"/>
    /// where <see cref="BodyProfile"/> is the mount, since a unit's rules belong to its riders,
    /// else <see cref="EffectiveSpecialRules"/>. Azhag the Slaughterer's Mighty Blow (1) is his, not
    /// his Skullmuncha's, which stomps at its own S6.
    /// </summary>
    public ParsedSpecialRules BodyRules => BodyIsTheMount ? MountSpecialRules : EffectiveSpecialRules;

    /// <summary>Whether the priced model rides its body: a mount with T or W, not one that is part of the model.</summary>
    public bool BodyIsTheMount =>
        MountRole == MountRole.Mount && MountProfile is { } mount && !IsPartOfAModel(mount);

    /// <summary>Full rows, an incomplete rear row not counted; supporting attacks count <see cref="SupportingModels"/>, the rank bonus and Steadfast <see cref="CompleteRanks"/>.</summary>
    public int Ranks => Frontage > 0 ? ModelCount / Frontage : 1;

    /// <summary>
    /// SUPPORTING ATTACKS: the models behind the fighting rank that support, up to
    /// <paramref name="supportRanks"/> ranks of the frontage; an incomplete rear rank's models count.
    /// </summary>
    public int SupportingModels(int supportRanks) =>
        Math.Min(Math.Max(0, ModelCount - Frontage), Math.Max(0, supportRanks) * Frontage);

    /// <summary>COMPLETE RANKS: full rows plus a rear rank of the rank width; 0 if narrower or rankless.</summary>
    public int CompleteRanks(int models)
    {
        if (!TroopType.FormsRanks || Frontage <= 0) return 0;
        int width = RankWidth;
        return Frontage >= width ? models / Frontage + (models % Frontage >= width ? 1 : 0) : 0;
    }

    // The models a complete rank needs: Monstrous Cavalry's in Lance Formation, else (or with no width set) the troop type's.
    private int RankWidth => InLanceFormation && TroopType.LanceFormationRankWidth > 0
        ? TroopType.LanceFormationRankWidth
        : TroopType.MinRankWidth;

    // THE LANCE FORMATION: "if a unit is ever wider than three models, it no longer counts as being in Lance Formation".
    private const int LanceFormationMaxWidth = 3;

    // THE LANCE FORMATION: "every rider that gets to fight can make up to 2 Supporting Attacks rather than 1".
    private const int LanceSupportingAttacks = 2;

    /// <summary>THE LANCE FORMATION: the unit has the rule and stands at most three models wide.</summary>
    public bool InLanceFormation => EffectiveSpecialRules.LanceFormation && Frontage <= LanceFormationMaxWidth;

    // EXTRA RANKS: +1 per complete rank behind the first, to +3, or +2 in a turn the unit charged.
    private const int MaxRankBonus = 3;
    private const int MaxChargingRankBonus = 2;

    /// <summary>Rank bonus for combat resolution: +1 per complete rank behind the first, max +3.</summary>
    public int RankBonus => Math.Clamp(CompleteRanks(ModelCount) - 1, 0, MaxRankBonus);

    /// <summary>The rank bonus claimed this turn: <see cref="RankBonus"/>, at most +2 if the unit charged.</summary>
    public int RankBonusFor(bool charging) =>
        charging ? Math.Min(RankBonus, MaxChargingRankBonus) : RankBonus;

    /// <summary>Steadfast's figure: complete ranks after the first, for the unit taking the Break test (<paramref name="testing"/>) or the enemy it must beat.</summary>
    public int SteadfastRanks(int models, bool charging, bool testing)
    {
        int ranks = CompleteRanks(models);
        // OGRE CHARGE: "one more rank than their actual number for the purpose of determining Steadfast in any turn that they charge".
        if (charging && EffectiveSpecialRules.OgreCharge) ranks++;
        int afterFirst = Math.Max(0, ranks - 1);
        // THE LANCE FORMATION: "count each of their ranks as double" for its own Steadfast on the charge; after Ogre Charge's rank if both.
        if (charging && testing && InLanceFormation) afterFirst *= 2;
        return afterFirst;
    }

    /// <summary>
    /// One model's Unit Strength under its troop type: a value, or a factor on the model's
    /// Wounds (<see cref="BestW"/>, a Wounds bonus included), plus one for a ridden model
    /// where the type adds its riders. Crew counts are not modelled, so a per-crew type counts
    /// one crew; nor are purchased crew and mounts, which a plus-crew type would add.
    /// </summary>
    public int UnitStrengthPerModel
    {
        get
        {
            var rule = TroopType.UnitStrength;
            // A value is the factor itself, and so is a per-crew rule at its one crew.
            int perModel = rule.Kind == UnitStrengthKind.PerWound
                ? rule.Factor * BestW
                : rule.Factor;
            if (rule.PlusRiders && HasMount)
                perModel += 1;
            return perModel;
        }
    }

    /// <summary>The unit's Line of Sight value: its troop type's, or the ridden one when it has a mount.</summary>
    public int LineOfSight => HasMount ? TroopType.RiddenLineOfSight : TroopType.LineOfSight;

    /// <summary>Number of models that can fight in the front rank.</summary>
    public int ModelsInFrontRank => Math.Min(Frontage, ModelCount);

    /// <summary>
    /// The unit's own attacks against an opponent, at <see cref="FighterProfile"/>'s A (see <see cref="AttackingModels"/>
    /// for the parameters). RANDOM ATTACKS replace A, rolled with <paramref name="rng"/> "separately for each model".
    /// </summary>
    public int TotalAttacks(bool isCharging, int combatRound,
        int weaponExtraAttacks = 0, int weaponFiER = 0, Random? rng = null, bool temporaryFrenzy = false)
    {
        var rules = FighterRules;
        // A body that cannot strike makes no attacks, whatever would add to them: a chariot's, a War
        // Altar's. A "*" in A with a WS (a Giant's) still makes one.
        if (rules.RandomAttacksRoll is null && rules.RandomAttacks is null && MakesNoAttacks(FighterProfile)) return 0;

        var models = AttackingModels(rules, isCharging, weaponExtraAttacks, weaponFiER, temporaryFrenzy);
        if (rng is null || rules.RandomAttacksRoll is not { } roll)
            return models.Total(rules.RandomAttacks ?? FighterProfile.A ?? 1);

        int attacks = 0;
        for (int i = 0; i < models.Fighting + models.Supporting; i++)
            attacks += models.OfOne(DiceRoller.Roll(roll, rng), isSupporting: i >= models.Fighting);
        return attacks;
    }

    /// <summary>
    /// The models that strike and what each adds to its Attacks: <paramref name="Bonus"/> to the characteristic,
    /// <paramref name="WeaponAttacks"/> on top of it, a supporting model at most <paramref name="SupportCap"/>.
    /// </summary>
    public readonly record struct StrikingModels(int Fighting, int Supporting, int SupportCap, int Bonus, int WeaponAttacks)
    {
        /// <summary>One model's attacks at <paramref name="characteristic"/> A.</summary>
        public int OfOne(int characteristic, bool isSupporting)
        {
            // Weapon extra attacks (e.g., Two Hand Weapons: +1 Attack) go on top of the characteristic
            int attacks = Math.Max(0, UnitModifier.Modified(characteristic, Bonus) + WeaponAttacks);
            return isSupporting ? Math.Min(attacks, SupportCap) : attacks;
        }

        /// <summary>Every model's attacks at one <paramref name="characteristic"/> A.</summary>
        public int Total(int characteristic) =>
            Fighting * OfOne(characteristic, isSupporting: false) + Supporting * OfOne(characteristic, isSupporting: true);
    }

    /// <summary>
    /// The unit's models that strike this round. Weapon rules can provide extra attacks and Fight in Extra Ranks.
    /// <paramref name="temporaryFrenzy"/> is Primal Fury's, one more source of Frenzy for the round.
    /// </summary>
    public StrikingModels AttackingModels(bool isCharging, int weaponExtraAttacks, int weaponFiER) =>
        AttackingModels(FighterRules, isCharging, weaponExtraAttacks, weaponFiER, temporaryFrenzy: false);

    private StrikingModels AttackingModels(ParsedSpecialRules rules, bool isCharging,
        int weaponExtraAttacks, int weaponFiER, bool temporaryFrenzy)
    {
        int bonus = AggregateModifier.AttacksBonus ?? 0;

        // FRENZY: +1 Attack, "an additional +1" from two or more sources, however many
        bonus += Math.Min(2, rules.FrenzyAttacks + (temporaryFrenzy ? 1 : 0));

        // Devastating Charge: +1 Attack on charge
        if (isCharging && rules.DevastatingCharge)
            bonus += 1;

        // Fight in Extra Ranks (unit special rules + weapon, use best)
        int extraRanks = Math.Max(rules.FightInExtraRanks ?? 0, weaponFiER);

        // Lance Formation: FiER(1) and up to 2 supporting attacks per rider, on the charge and only in formation
        bool lanceCharging = isCharging && InLanceFormation;
        if (lanceCharging)
            extraRanks = Math.Max(extraRanks, 1);

        int maxSupportRanks = 1 + extraRanks;

        // Without a split profile the books state their own figure rather than rider-plus-mount.
        int typeSupportAttacks = HasMount
            ? TroopType.MaxSupportingAttacks
            : TroopType.NonSplitSupportingAttacks;
        // "up to 2 Supporting Attacks rather than 1": the lance raises the type's figure, never lowers it.
        int maxSupportAttacks = lanceCharging ? Math.Max(typeSupportAttacks, LanceSupportingAttacks) : typeSupportAttacks;

        return new StrikingModels(ModelsInFrontRank, SupportingModels(maxSupportRanks), maxSupportAttacks, bonus, weaponExtraAttacks);
    }

    /// <summary>
    /// Calculate mount attacks including supporting ranks, with the <see cref="WholeModelModifier"/>'s Attacks bonus and
    /// a Frenzy of the mount's own ("Frenzy (Ripperdactyl only)"), lost with the unit's. None where the crew has already
    /// fought as the rider (<see cref="CrewFightsAsRider"/>).
    /// </summary>
    public int MountAttacks()
    {
        if (!HasMount || CrewFightsAsRider) return 0;
        // A "–" in A makes no attacks: the Palanquin under Glutos, the Anvil of Doom under Thorek,
        // Settra's Chariot of the Gods. No bonus gives it one.
        if (MountProfile!.A is not int printed) return 0;
        int frenzy = FrenzyLost ? 0 : MountSpecialRules.FrenzyAttacks;
        int mountA = UnitModifier.Modified(printed, (WholeModelModifier.AttacksBonus ?? 0) + frenzy);

        int frontAttacks = ModelsInFrontRank * mountA;

        // Zero in WAR, which bars mounts from supporting attacks entirely.
        int mountSupportPerModel = Math.Min(mountA, TroopType.MountSupportingAttacks);
        int supportAttacks = SupportingModels(1) * mountSupportPerModel;

        return frontAttacks + supportAttacks;
    }

    /// <summary>
    /// The priced profile and the one second to it. Where the priced profile has neither T nor W it
    /// rides a body listed further down, past riders like itself: The Glottkin's Otto and Ethrac on
    /// Ghurk, Glutos and his three attendants on the Palanquin. A third profile is not modelled.
    /// </summary>
    public static (ProfileEntry Primary, ProfileEntry? Second) ResolveProfiles(UnitEntry unit)
    {
        var profiles = unit.Profiles;
        if (profiles.Count == 0)
            throw new InvalidOperationException($"Unit {unit.Name} has no profiles");
        if (profiles.Count == 1)
            return (profiles[0], null);

        var primary = profiles.FirstOrDefault(p => p.Points.HasValue) ?? profiles[0];
        var others = profiles.Where(p => p != primary).ToList();
        var second = IsPartOfAModel(primary)
            ? others.FirstOrDefault(p => !IsPartOfAModel(p)) ?? others.FirstOrDefault()
            : others.FirstOrDefault();

        return (primary, second);
    }

    /// <summary>
    /// Whether the second profile <see cref="ResolveProfiles"/> picks fights, and as what. A
    /// Monster's or Monstrous Creature's fights when the entry names a mount or crew, or when
    /// either profile has neither T nor W: then the two are parts of one model, Ku'gath on his
    /// Palanquin of Nurgle or Syll riding Esske. Otherwise it is a handler (a War Hydra's
    /// Beastmaster Apprentice, T3 W1) or an alternative profile (the Frostheart Phoenix, T6 W5),
    /// a model of its own that does not fight beside the first. An entry drawn by beasts with no
    /// crew named rides a second profile with T or W (Settra's Chariot of the Gods); one without
    /// either is the beasts that draw the priced body (a Beer Cart's Draft Pony).
    /// </summary>
    public static MountRole ResolveMountRole(UnitEntry entry, ProfileEntry primary, TroopTypeInfo type, ProfileEntry? secondProfile)
    {
        if (secondProfile is null || type.SplitProfile == SplitProfileKind.No)
            return MountRole.None;

        bool namesMount = !string.IsNullOrWhiteSpace(entry.Mount);
        bool namesCrew = !string.IsNullOrWhiteSpace(entry.Crew);
        if (type.SplitProfile == SplitProfileKind.Ridden && !namesMount && !namesCrew)
            return IsPartOfAModel(primary) || IsPartOfAModel(secondProfile) ? MountRole.Mount : MountRole.None;

        if (namesMount)
            return MountRole.Mount;
        if (namesCrew)
            return MountRole.Crew;
        if (!string.IsNullOrWhiteSpace(entry.DrawnBy))
            return IsPartOfAModel(secondProfile) ? MountRole.Crew : MountRole.Mount;
        // Cavalry with no mount field (Changebringers): its second profile is still the mount.
        return MountRole.Mount;
    }

    /// <summary>
    /// The entry's rules for the priced model and for its second profile. A rule the book scopes to
    /// one model, "Mighty Blow (2) (War Boars only)", belongs to whichever profile that name picks
    /// out; one naming a profile that does not fight (a handler, a chariot's beasts, a third crew
    /// profile) is applied nowhere, since the engine fields no model for it to arm. The second
    /// profile gets only what the book scopes to it, and a Daemon's alignment, which its mount or
    /// crew shares; nothing where it does not fight. <paramref name="faction"/>'s part of DAEMONIC is added.
    /// </summary>
    public static (ParsedSpecialRules Base, ParsedSpecialRules Second) ScopeRules(
        UnitEntry entry, ProfileEntry primary, ProfileEntry? secondProfile, MountRole role, FactionKey faction)
    {
        // Match against EVERY profile, not just the two that fight. A unit of Slaves lists
        // "Murderous Prowess (Slave Master only)" and has profiles Slave and Slave Master; offered
        // only the Slave, the scope half-matches it on the shared word and arms all twenty slaves
        // with their champion's rule. Offered both, it picks the Slave Master — a profile the
        // engine fields no fighter for, so the rule correctly goes nowhere.
        var profileNames = entry.Profiles.Select(p => p.Name).ToList();
        var parsed = ParsedSpecialRules.ParseScoped(entry.SpecialRules, profileNames);
        var baseRules = parsed.UnitWide;
        var secondRules = new ParsedSpecialRules();
        foreach (var scoped in parsed.Scoped)
        {
            if (ModelScope.BestMatch(scoped.Scope, profileNames) is not { } index)
                continue;

            var named = profileNames[index];
            if (named == primary.Name)
                baseRules = baseRules.Merge(scoped.Rules);
            else if (role != MountRole.None && named == secondProfile!.Name)
                secondRules = secondRules.Merge(scoped.Rules);
        }

        baseRules = WithArmysDaemonic(baseRules, faction, entry.Name);
        secondRules = WithArmysDaemonic(secondRules, faction, entry.Name);

        // CAVALRY: "If either the rider or the mount has" Fear "then the whole model has it"; the Daemon of Nurgle's foe is in base contact with the whole model too.
        if (secondRules.Fear)
            baseRules = baseRules with { Fear = true, ImmunityFear = true };
        if (secondRules.Minus1WSToAttackers)
            baseRules = baseRules with { Minus1WSToAttackers = true };

        // "A Daemon (including any mount they have)": its alignment arms the second profile too, unless that fights with the unit's rules already.
        bool shared = baseRules.Alignment != DaemonAlignment.None || (baseRules.Daemonic && faction == FactionKey.DaemonsOfChaos);
        if (shared && role != MountRole.None && secondRules.Alignment == DaemonAlignment.None && !CrewFightsInTheBodysPlace(entry, primary, role))
            // Its ward is left out: the model has it by the unit's rules, once (EffectiveSpecialRules combines a mount's own).
            secondRules = secondRules.Merge(ParsedSpecialRules.OfAlignment(baseRules.Alignment) with { WardSave = null });

        return (baseRules, secondRules);
    }

    // DAEMONIC beyond what it gives in every army: Fear for the Daemons and Warriors of Chaos; Unbreakable, with Daemonic Instability, for all but the Warriors.
    private static ParsedSpecialRules WithArmysDaemonic(ParsedSpecialRules rules, FactionKey faction, string unitName)
    {
        if (!rules.Daemonic) return rules;

        if (faction is FactionKey.DaemonsOfChaos or FactionKey.WarriorsOfChaos)
            rules = rules with { Fear = true, ImmunityFear = true };
        // The Warriors' Daemon Prince has Daemonic Instability by a rule of his own, which the conversion drops.
        if (faction is FactionKey.DaemonsOfChaos or FactionKey.ChaosDwarfs or FactionKey.Skaven
            || (faction == FactionKey.WarriorsOfChaos && unitName == "Daemon Prince"))
            rules = rules with { Unbreakable = true, DaemonicInstability = true };
        return rules;
    }

    // A profile with neither T nor W ("–" in the book) cannot be wounded apart from the model it
    // belongs to, so it is not a model of its own.
    private static bool IsPartOfAModel(ProfileEntry profile) => profile.T is null && profile.W is null;

    // The parser reads "–" and "*" alike as null; a profile with neither WS nor A is a body that cannot
    // strike. In WAR's data every "–" in A comes with a "–" in WS, and a "*" (a Giant's) with a WS.
    private static bool MakesNoAttacks(ProfileEntry profile) => profile.A is null && profile.WS is null;

    // ─── Points Cost ─────────────────────────────────────────────

    public double BaseModelCost => ResolvedUnit.BaseModelCost;

    /// <summary>Total points cost of all selected upgrades (equipment, mounts, upgrades, etc.).</summary>
    public double UpgradeCost
    {
        get
        {
            if (UnitEntry.Options == null) return 0;
            double total = 0;

            for (int i = 0; i < UnitEntry.Options.Count; i++)
            {
                var option = UnitEntry.Options[i];

                foreach (int choiceIdx in SelectedChoicesIn(i))
                {
                    switch (option.GetOptionType())
                    {
                        case OptionType.Equipment or OptionType.Mount:
                            if (option.Choices == null || choiceIdx >= option.Choices.Count) continue;
                            var choice = option.Choices[choiceIdx];
                            var choicePts = choice.Points ?? 0;
                            total += choice.PerModel ? choicePts * ModelCount : choicePts;
                            break;

                        case OptionType.Upgrade when option.SubOptions != null:
                            if (choiceIdx >= option.SubOptions.Count) continue;
                            var subOption = option.SubOptions[choiceIdx];
                            var subChoice = subOption.Choices?.FirstOrDefault();
                            var subPts = subChoice?.Points ?? subOption.Points ?? 0;
                            var subPerModel = subChoice?.PerModel ?? subOption.PerModel ?? false;
                            total += subPerModel ? subPts * ModelCount : subPts;
                            break;

                        case OptionType.Upgrade or OptionType.WizardUpgrade or OptionType.BlessedSpawning:
                            var flatPts = option.Points ?? 0;
                            var flatPerModel = option.PerModel ?? false;
                            total += flatPerModel ? flatPts * ModelCount : flatPts;
                            break;
                    }
                }
            }

            return total;
        }
    }

    // ─── Command group ───────────────────────────────────────────

    public bool CanHaveChampion => ResolvedUnit.Command.CanHaveChampion;
    public bool CanHaveMusician => ResolvedUnit.Command.CanHaveMusician;
    public bool CanHaveStandardBearer => ResolvedUnit.Command.CanHaveStandardBearer;

    public (double Champion, double Musician, double Standard) CommandGroupCosts
    {
        get
        {
            var cmd = ResolvedUnit.Command;
            return (cmd.ChampionCost, cmd.MusicianCost, cmd.StandardBearerCost);
        }
    }

    /// <summary>True when the command model of <paramref name="role"/> is taken.</summary>
    public bool HasRole(CommandRole role) => role switch
    {
        CommandRole.Champion => HasChampion,
        CommandRole.Musician => HasMusician,
        CommandRole.StandardBearer => HasStandardBearer,
        _ => false,
    };

    /// <summary>
    /// The sub-options the book attaches to <paramref name="role"/>'s upgrade, in book order.
    /// Magic standards are left out: the banner selector and <see cref="BannerBudget"/> own them.
    /// </summary>
    public IEnumerable<(int OptionIndex, int SubOptionIndex, UnitOption SubOption)> CommandUpgradesOffered(CommandRole role)
    {
        if (UnitEntry.Options == null) yield break;

        for (int i = 0; i < UnitEntry.Options.Count; i++)
        {
            var option = UnitEntry.Options[i];
            if (!option.IsType(OptionType.Command) || !option.IsRole(role) || option.SubOptions == null) continue;

            for (int s = 0; s < option.SubOptions.Count; s++)
            {
                if (!option.SubOptions[s].IsType(OptionType.MagicStandard))
                    yield return (i, s, option.SubOptions[s]);
            }
        }
    }

    /// <summary>Whether any command model of the unit has gear of its own to choose.</summary>
    public bool OffersCommandGear => Enum.GetValues<CommandRole>().Any(role => CommandUpgradesOffered(role).Any());

    /// <summary>The choice picked in a command sub-option, or null when nothing is picked there.</summary>
    public int? SelectedCommandChoice(int optionIndex, int subOptionIndex) =>
        SelectedCommandUpgrades
            .FirstOrDefault(p => p.OptionIndex == optionIndex && p.SubOptionIndex == subOptionIndex)?
            .ChoiceIndex;

    /// <summary>
    /// Pick <paramref name="choiceIndex"/> in a command sub-option, replacing any earlier pick
    /// there; null or negative takes the pick away.
    /// </summary>
    public void SelectCommandUpgrade(int optionIndex, int subOptionIndex, int? choiceIndex)
    {
        SelectedCommandUpgrades.RemoveAll(p => p.OptionIndex == optionIndex && p.SubOptionIndex == subOptionIndex);
        if (choiceIndex is >= 0)
            SelectedCommandUpgrades.Add(new CommandUpgradePick(optionIndex, subOptionIndex, choiceIndex.Value));
    }

    /// <summary>Drop every pick on <paramref name="role"/>'s upgrade, as when that model is no longer taken.</summary>
    public void ClearCommandUpgrades(CommandRole role)
    {
        var options = UnitEntry.Options;
        if (options == null) return;

        SelectedCommandUpgrades.RemoveAll(p =>
            p.OptionIndex >= 0 && p.OptionIndex < options.Count && options[p.OptionIndex].IsRole(role));
    }

    /// <summary>
    /// The command upgrade picks that count, in book order: on a command model that is taken,
    /// and still pointing at a choice the book offers. A pick that no longer resolves (a stale
    /// save, a dropped model) is skipped rather than thrown on, as <see cref="UpgradeCost"/> does.
    /// </summary>
    public IReadOnlyList<TakenCommandUpgrade> TakenCommandUpgrades
    {
        get
        {
            var options = UnitEntry.Options;
            if (options == null) return [];
            var taken = new List<TakenCommandUpgrade>();

            foreach (var pick in SelectedCommandUpgrades.OrderBy(p => p.OptionIndex).ThenBy(p => p.SubOptionIndex))
            {
                if (pick.OptionIndex < 0 || pick.OptionIndex >= options.Count) continue;
                var option = options[pick.OptionIndex];
                if (!option.IsType(OptionType.Command) || option.Role == null) continue;
                if (!CommandRoleExtensions.TryFromRoleText(option.Role, out var role) || !HasRole(role)) continue;
                if (option.SubOptions == null || pick.SubOptionIndex < 0 || pick.SubOptionIndex >= option.SubOptions.Count) continue;

                var sub = option.SubOptions[pick.SubOptionIndex];
                switch (sub.GetOptionType())
                {
                    case OptionType.Equipment:
                        if (sub.Choices == null || pick.ChoiceIndex < 0 || pick.ChoiceIndex >= sub.Choices.Count) continue;
                        var choice = sub.Choices[pick.ChoiceIndex];
                        var replaces = sub.IsAction(OptionAction.Replace) ? choice.Replaces ?? sub.Replaces : null;
                        taken.Add(new TakenCommandUpgrade(
                            role, OptionLayout.ChoiceName(choice), replaces, OptionLayout.ChoicePoints(choice, sub)));
                        break;

                    case OptionType.Upgrade:
                        if (pick.ChoiceIndex != 0) continue;
                        taken.Add(new TakenCommandUpgrade(
                            role, OptionLayout.UpgradeName(sub), null, OptionLayout.UpgradePoints(sub)));
                        break;
                }
            }

            return taken;
        }
    }

    /// <summary>Points for the command models' upgrade picks; see <see cref="TakenCommandUpgrades"/>.</summary>
    public double CommandUpgradeCost => TakenCommandUpgrades.Sum(t => t.Points);

    public double TotalPointsCost
    {
        get
        {
            double baseCost = BaseModelCost * ModelCount;
            double equipmentCost = UpgradeCost;
            var (champCost, musCost, stdCost) = CommandGroupCosts;
            double commandCost = (HasChampion ? champCost : 0)
                               + (HasMusician ? musCost : 0)
                               + (HasStandardBearer ? stdCost : 0)
                               + CommandUpgradeCost;
            double magicItemsCost = SelectedMagicItems.Sum(mi => mi.PointsCost);
            double bannerCost = Loadout.SelectedBanner?.PointsCost ?? 0;
            return baseCost + equipmentCost + commandCost + magicItemsCost + bannerCost
                 + BattleStandardCost + FactionUpgradeCost;
        }
    }

    // ─── Static helpers ──────────────────────────────────────────

    public static int ParseBaseWidthMm(string? baseSize)
    {
        if (string.IsNullOrWhiteSpace(baseSize)) return 25;
        var firstLine = baseSize.Split('\n')[0];
        var match = Regex.Match(firstLine, @"(\d+)x(\d+)");
        return match.Success ? int.Parse(match.Groups[1].Value) : 25;
    }

    public static int ParseMinUnitSize(string? unitSize)
    {
        if (string.IsNullOrWhiteSpace(unitSize)) return 1;
        var match = Regex.Match(unitSize, @"(\d+)");
        return match.Success ? int.Parse(match.Groups[1].Value) : 1;
    }
}
