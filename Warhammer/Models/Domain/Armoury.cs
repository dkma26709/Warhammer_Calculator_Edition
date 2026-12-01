using System.Globalization;
using Warhammer.Models.Json;

namespace Warhammer.Models.Domain;

/// <summary>The six boxes of the Armoury window, one per printed magic item category, in display order.</summary>
public enum ArmourySlot { Weapon, Armour, Talisman, Enchanted, Arcane, Banner }

/// <summary>Category keys, labels and pin rules of the <see cref="ArmourySlot"/>s.</summary>
public static class ArmourySlots
{
    /// <summary>The six slots in enum order.</summary>
    public static IReadOnlyList<ArmourySlot> All { get; } =
    [
        ArmourySlot.Weapon, ArmourySlot.Armour, ArmourySlot.Talisman,
        ArmourySlot.Enchanted, ArmourySlot.Arcane, ArmourySlot.Banner,
    ];

    /// <summary>The <see cref="MagicItemCategories"/> key the slot holds.</summary>
    public static string CategoryOf(ArmourySlot slot) => slot switch
    {
        ArmourySlot.Weapon => MagicItemCategories.MagicWeapon,
        ArmourySlot.Armour => MagicItemCategories.MagicArmour,
        ArmourySlot.Talisman => MagicItemCategories.Talisman,
        ArmourySlot.Enchanted => MagicItemCategories.EnchantedItem,
        ArmourySlot.Arcane => MagicItemCategories.ArcaneItem,
        ArmourySlot.Banner => MagicItemCategories.MagicStandard,
        _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, null),
    };

    /// <summary>The slot holding <paramref name="category"/>; null for runes and unknown keys.</summary>
    public static ArmourySlot? FromCategory(string category) => category switch
    {
        MagicItemCategories.MagicWeapon => ArmourySlot.Weapon,
        MagicItemCategories.MagicArmour => ArmourySlot.Armour,
        MagicItemCategories.Talisman => ArmourySlot.Talisman,
        MagicItemCategories.EnchantedItem => ArmourySlot.Enchanted,
        MagicItemCategories.ArcaneItem => ArmourySlot.Arcane,
        MagicItemCategories.MagicStandard => ArmourySlot.Banner,
        _ => null,
    };

    /// <summary>The slot's caption, e.g. "Magic weapon".</summary>
    public static string Label(ArmourySlot slot) => slot switch
    {
        ArmourySlot.Weapon => "Magic weapon",
        ArmourySlot.Armour => "Magic armour",
        ArmourySlot.Talisman => "Talisman",
        ArmourySlot.Enchanted => "Enchanted item",
        ArmourySlot.Arcane => "Arcane item",
        ArmourySlot.Banner => "Magic standard",
        _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, null),
    };

    /// <summary>Whether the slot's item sits at a spot on the painting; the banner has none.</summary>
    public static bool HasPin(ArmourySlot slot) => slot != ArmourySlot.Banner;
}

/// <summary>What an Armoury box shows: an item, nothing, or a lock.</summary>
public enum ArmourySlotStatus { Empty, Equipped, Locked }

/// <summary>One slot of a unit: the item in it, if any, and why it is locked, if it is.</summary>
public sealed record ArmourySlotState(ArmourySlot Slot, SelectedMagicItem? Item, string? LockReason)
{
    /// <summary>Further items a saved list holds for the slot after <see cref="Item"/>, in list order.</summary>
    public IReadOnlyList<SelectedMagicItem> Extras { get; init; } = [];

    /// <summary>True when the unit may not take an item in this slot.</summary>
    public bool IsLocked => LockReason is not null;

    /// <summary>Equipped wins over Locked, so an item a loaded list carries in a locked slot still shows.</summary>
    public ArmourySlotStatus Status => Item is not null ? ArmourySlotStatus.Equipped
        : IsLocked ? ArmourySlotStatus.Locked : ArmourySlotStatus.Empty;
}

/// <summary>An item offered for a slot, at what it would cost the unit now.</summary>
public sealed record ArmouryChoice(MagicItemEntry Entry, double Cost, bool IsAffordable, bool IsEquipped);

/// <summary>One stat of the model's profile with the bonus its allowed items give; null where the book prints none.</summary>
public sealed record ArmouryStat(string Key, int? Value, int Delta);

/// <summary>
/// The slot rules of the Armoury window: one item per printed category, the arcane slot for
/// wizards, the banner slot where the unit has one. The banner box shows only where it can
/// open, on the Battle Standard Bearer, or while it holds a standard. Rune lists keep the old
/// picker instead.
/// </summary>
public static class Armoury
{
    private const string ArcaneLock = "Only a Wizard may carry an arcane item.";
    private const string BsbBannerLock = "The builder can't give the Battle Standard Bearer a magic standard yet.";
    private const string BsbOnlyBannerLock = "Only the Battle Standard Bearer may carry a magic standard.";
    private const string NoBannerLock = "This character can't carry a magic standard.";
    private const string NoStandardBearerLock = "Take the Standard Bearer to carry a magic standard.";
    private const string StandardAsItem = "A magic standard is taken in the banner slot, not as a magic item.";

    /// <summary>True when the list holds runes, which combine on one model and so need the old picker.</summary>
    public static bool UsesRunePicker(IEnumerable<MagicItemEntry> items) =>
        items.Any(i => !MagicItemCategories.HasOnePerModelLimit(i.Category));

    /// <summary>
    /// True when <paramref name="config"/> picks its items in the window: it has an allowance and
    /// <paramref name="items"/>, the army's whole pool, has items and no runes (see <see cref="UsesRunePicker"/>).
    /// </summary>
    public static bool UsesWindow(UnitConfiguration config, IReadOnlyCollection<MagicItemEntry> items) =>
        config.ResolvedUnit.MagicItemAllowance.HasValue && items.Count > 0 && !UsesRunePicker(items);

    /// <summary>The state of one slot of <paramref name="config"/>: its first item, any further ones, and its lock.</summary>
    public static ArmourySlotState Slot(UnitConfiguration config, ArmourySlot slot)
    {
        var held = Held(config, slot);
        return new(slot, held.FirstOrDefault(), LockReasonOf(config, slot)) { Extras = held.Skip(1).ToList() };
    }

    /// <summary>The slots of <paramref name="config"/> the window shows, in enum order; see <see cref="IsShown"/>.</summary>
    public static IReadOnlyList<ArmourySlotState> Slots(UnitConfiguration config) =>
        ArmourySlots.All.Where(slot => IsShown(config, slot)).Select(slot => Slot(config, slot)).ToList();

    /// <summary>
    /// Whether the window shows the slot: the five item slots always; the banner where it can
    /// open, on the Battle Standard Bearer (open where its note grants a standard, else locked
    /// "not yet"), or while it holds a standard to take off.
    /// </summary>
    public static bool IsShown(UnitConfiguration config, ArmourySlot slot) =>
        slot != ArmourySlot.Banner
        || config.BannerBudget is int
        || config.Loadout.IsBattleStandardBearer
        || Held(config, slot).Count > 0;

    /// <summary>The model's nine stats with the bonuses of the items the slot rules allow; extras, locked slots and the banner add nothing.</summary>
    public static IReadOnlyList<ArmouryStat> Profile(UnitConfiguration config)
    {
        var p = config.PrimaryProfile;
        var mods = ArmourySlots.All
            .Where(slot => slot != ArmourySlot.Banner)
            .Select(slot => Slot(config, slot))
            .Where(state => state.Item is { } item && NotAllowedReason(config, state, item) is null)
            .Select(state => state.Item!.Modifier)
            .ToList();
        int Sum(Func<UnitModifier, int?> pick) => mods.Sum(m => pick(m) ?? 0);
        ArmouryStat Stat(string key, int? value, int delta) => new(key, value + delta, delta);

        return
        [
            Stat("M", p.M, 0),
            Stat("WS", p.WS, Sum(m => m.WeaponSkillBonus)),
            Stat("BS", p.BS, 0),
            Stat("S", p.S, Sum(m => m.StrengthBonus)),
            Stat("T", p.T, Sum(m => m.ToughnessBonus)),
            Stat("W", p.W, Sum(m => m.WoundsBonus)),
            Stat("I", p.I, Sum(m => m.InitiativeBonus)),
            Stat("A", p.A, Sum(m => m.AttacksBonus)),
            Stat("Ld", p.Ld, 0),
        ];
    }

    /// <summary>What a configured modifier does, in a few words; null when nothing is set.</summary>
    public static string? EffectText(UnitModifier m)
    {
        var parts = new List<string>();
        void Bonus(int? v, string what) { if (v is int n && n != 0) parts.Add($"{Signed(n)} {what}"); }
        Bonus(m.WeaponSkillBonus, "WS");
        Bonus(m.StrengthBonus, "S");
        Bonus(m.ToughnessBonus, "T");
        Bonus(m.WoundsBonus, "W");
        Bonus(m.InitiativeBonus, "I");
        Bonus(m.AttacksBonus, "A");
        Bonus(m.ArmourSaveBonus, "armour save");
        Bonus(m.ToHitModifier, "to hit");
        Bonus(m.ToWoundModifier, "to wound");
        if (m.FixedToHit is int hit) parts.Add($"hits on {hit}+");
        if (m.FixedToWound is int wound) parts.Add($"wounds on {wound}+");
        if (m.RerollFailedToHit) parts.Add("re-roll failed hits");
        if (m.RerollFailedToWound) parts.Add("re-roll failed wounds");
        if (m.RuleOverrides is not null) parts.Add("special rules");
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    /// <summary>Why <paramref name="choice"/> is out of reach: over the standard's cap, or what it needs beyond the allowance left and the slot's freed points.</summary>
    public static string OverText(UnitConfiguration config, ArmourySlot slot, ArmouryChoice choice)
    {
        if (slot == ArmourySlot.Banner)
            return config.BannerBudget is int cap ? $"Over the {cap} pts standard allowance" : "Over the standard allowance";
        var shortfall = choice.Cost - ((config.MagicItemAllowanceRemaining ?? 0) + Held(config, slot).Sum(i => i.PointsCost));
        return $"Needs {Points(shortfall)} more pts than you have left";
    }

    /// <summary>A points figure as the window prints it: at most one decimal, invariant culture.</summary>
    public static string Points(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>A figure with its sign, the minus as U+2212.</summary>
    private static string Signed(double v) => v >= 0 ? $"+{Points(v)}" : $"−{Points(-v)}";

    /// <summary>The items of the slot's category, priced for the unit, cheapest first.</summary>
    public static IReadOnlyList<ArmouryChoice> Choices(
        UnitConfiguration config, IEnumerable<MagicItemEntry> items, ArmourySlot slot)
    {
        var state = Slot(config, slot);
        var held = Held(config, slot);
        var category = ArmourySlots.CategoryOf(slot);
        var choices = new List<ArmouryChoice>();

        foreach (var entry in items.Where(e => e.Category == category))
        {
            var cost = CostOf(config, slot, held, entry);
            if (cost is null) continue;
            choices.Add(new ArmouryChoice(
                entry,
                cost.Value,
                !state.IsLocked && Fits(config, slot, held, cost.Value),
                IsSame(state.Item, entry, cost.Value)));
        }

        return choices
            .OrderBy(c => c.Cost)
            .ThenBy(c => c.Entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Put <paramref name="entry"/> in the slot in place of everything it holds; false when refused.</summary>
    public static bool Equip(UnitConfiguration config, ArmourySlot slot, MagicItemEntry entry)
    {
        var state = Slot(config, slot);
        var held = Held(config, slot);
        var category = ArmourySlots.CategoryOf(slot);
        if (state.IsLocked || entry.Category != category) return false;

        var cost = CostOf(config, slot, held, entry);
        if (cost is null || !Fits(config, slot, held, cost.Value)) return false;

        // The item already there at the same price keeps the effect the user configured on it.
        var item = IsSame(state.Item, entry, cost.Value)
            ? state.Item!
            : new SelectedMagicItem { Name = entry.Name, Category = entry.Category, PointsCost = cost.Value };

        if (slot == ArmourySlot.Banner)
        {
            config.SelectedMagicItems.RemoveAll(i => i.Category == category);
            config.Loadout.SelectedBanner = item;
            return true;
        }

        config.SelectedMagicItems.RemoveAll(i => i.Category == category && !ReferenceEquals(i, item));
        if (!config.SelectedMagicItems.Any(i => ReferenceEquals(i, item)))
            config.SelectedMagicItems.Add(item);
        return true;
    }

    /// <summary>Empty the slot of its item and every extra, locked or not; true when it held anything.</summary>
    public static bool Clear(UnitConfiguration config, ArmourySlot slot)
    {
        var removed = config.SelectedMagicItems.RemoveAll(i => i.Category == ArmourySlots.CategoryOf(slot)) > 0;
        if (slot != ArmourySlot.Banner || config.Loadout.SelectedBanner is null) return removed;

        config.Loadout.SelectedBanner = null;
        return true;
    }

    /// <summary>
    /// Why <paramref name="item"/>, held in <paramref name="state"/>'s slot, breaks the slot rules; null
    /// when it is the slot's one allowed item. The window and the unit summary mark it with this.
    /// </summary>
    public static string? NotAllowedReason(UnitConfiguration config, ArmourySlotState state, SelectedMagicItem item)
    {
        if (state.LockReason is { } locked) return locked;
        if (state.Slot == ArmourySlot.Banner && !ReferenceEquals(item, config.Loadout.SelectedBanner))
            return StandardAsItem;
        return ReferenceEquals(item, state.Item)
            ? null
            : $"Only one {ArmourySlots.Label(state.Slot).ToLowerInvariant()} per model.";
    }

    /// <summary>Take this exact <paramref name="item"/> off the unit, from its items or its banner; true when it was there.</summary>
    public static bool Remove(UnitConfiguration config, SelectedMagicItem item)
    {
        if (ReferenceEquals(config.Loadout.SelectedBanner, item))
        {
            config.Loadout.SelectedBanner = null;
            return true;
        }

        var index = config.SelectedMagicItems.FindIndex(i => ReferenceEquals(i, item));
        if (index < 0) return false;
        config.SelectedMagicItems.RemoveAt(index);
        return true;
    }

    /// <summary>Everything the slot holds in order: the banner first, then the selected items of its category.</summary>
    private static List<SelectedMagicItem> Held(UnitConfiguration config, ArmourySlot slot)
    {
        var category = ArmourySlots.CategoryOf(slot);
        var held = new List<SelectedMagicItem>();
        if (slot == ArmourySlot.Banner && config.Loadout.SelectedBanner is { } banner)
            held.Add(banner);
        held.AddRange(config.SelectedMagicItems.Where(i => i.Category == category));
        return held;
    }

    /// <summary>Whether <paramref name="item"/> is <paramref name="entry"/> at <paramref name="cost"/>; one name can carry two prices.</summary>
    private static bool IsSame(SelectedMagicItem? item, MagicItemEntry entry, double cost) =>
        item is not null && item.Name == entry.Name && item.PointsCost == cost;

    /// <summary>Why the unit may not fill the slot; null when it may.</summary>
    private static string? LockReasonOf(UnitConfiguration config, ArmourySlot slot) => slot switch
    {
        ArmourySlot.Arcane => config.CanCarryArcaneItems ? null : ArcaneLock,
        ArmourySlot.Banner => BannerLockReason(config),
        _ => null,
    };

    /// <summary>
    /// Open where the standard bearer has a banner allowance, as the old banner picker was, and on
    /// the Battle Standard Bearer where <see cref="UnitConfiguration.BattleStandardBannerOpen"/> grants one (WAR).
    /// </summary>
    private static string? BannerLockReason(UnitConfiguration config)
    {
        if (config.BannerBudget is int) return config.HasStandardBearer ? null : NoStandardBearerLock;
        if (config.Loadout.IsBattleStandardBearer) return config.BattleStandardBannerOpen ? null : BsbBannerLock;
        return config.IsBattleStandardEligible ? BsbOnlyBannerLock : NoBannerLock;
    }

    /// <summary>What <paramref name="entry"/> costs in place of everything <paramref name="held"/>; null when no copy may be taken.</summary>
    private static double? CostOf(
        UnitConfiguration config, ArmourySlot slot, List<SelectedMagicItem> held, MagicItemEntry entry) =>
        slot == ArmourySlot.Banner
            ? ParseBannerPoints(entry.Points)
            : MagicItemPricing.NextCopyCost(
                config.SelectedMagicItems.Where(i => !held.Any(h => ReferenceEquals(h, i))), entry);

    /// <summary>Whether <paramref name="cost"/> fits the budget once everything <paramref name="held"/> is given back; the BSB's standard has no points limit.</summary>
    private static bool Fits(UnitConfiguration config, ArmourySlot slot, List<SelectedMagicItem> held, double cost) =>
        slot == ArmourySlot.Banner
            ? config.BannerBudget is int cap ? cost <= cap : config.BattleStandardBannerOpen
            : cost <= (config.MagicItemAllowanceRemaining ?? 0) + held.Sum(i => i.PointsCost);

    // Same parse as MagicBannerSelector: a banner's points are one number, unparsed text is free.
    private static double ParseBannerPoints(string points) =>
        double.TryParse(points, out var v) ? v : 0;
}
