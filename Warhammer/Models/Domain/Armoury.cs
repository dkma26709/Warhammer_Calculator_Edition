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
    /// <summary>True when the unit may not take an item in this slot.</summary>
    public bool IsLocked => LockReason is not null;

    /// <summary>Equipped wins over Locked, so an item a loaded list carries in a locked slot still shows.</summary>
    public ArmourySlotStatus Status => Item is not null ? ArmourySlotStatus.Equipped
        : IsLocked ? ArmourySlotStatus.Locked : ArmourySlotStatus.Empty;
}

/// <summary>An item offered for a slot, at what it would cost the unit now.</summary>
public sealed record ArmouryChoice(MagicItemEntry Entry, double Cost, bool IsAffordable, bool IsEquipped);

/// <summary>
/// The slot rules of the Armoury window: one item per printed category, the arcane slot for
/// wizards, the banner slot where the unit has one. Rune lists keep the old picker instead.
/// </summary>
public static class Armoury
{
    private const string ArcaneLock = "Only a Wizard may carry an arcane item.";
    private const string BsbBannerLock = "The builder can't give the Battle Standard Bearer a magic standard yet.";
    private const string BsbOnlyBannerLock = "Only the Battle Standard Bearer may carry a magic standard.";
    private const string NoBannerLock = "This character can't carry a magic standard.";

    /// <summary>True when the list holds runes, which combine on one model and so need the old picker.</summary>
    public static bool UsesRunePicker(IEnumerable<MagicItemEntry> items) =>
        items.Any(i => !MagicItemCategories.HasOnePerModelLimit(i.Category));

    /// <summary>The state of one slot of <paramref name="config"/>.</summary>
    public static ArmourySlotState Slot(UnitConfiguration config, ArmourySlot slot) =>
        new(slot, CurrentItem(config, slot), LockReasonOf(config, slot));

    /// <summary>The six slots of <paramref name="config"/> in enum order.</summary>
    public static IReadOnlyList<ArmourySlotState> Slots(UnitConfiguration config) =>
        ArmourySlots.All.Select(slot => Slot(config, slot)).ToList();

    /// <summary>The items of the slot's category, priced for the unit, cheapest first.</summary>
    public static IReadOnlyList<ArmouryChoice> Choices(
        UnitConfiguration config, IEnumerable<MagicItemEntry> items, ArmourySlot slot)
    {
        var state = Slot(config, slot);
        var category = ArmourySlots.CategoryOf(slot);
        var choices = new List<ArmouryChoice>();

        foreach (var entry in items.Where(e => e.Category == category))
        {
            var cost = CostOf(config, slot, state.Item, entry);
            if (cost is null) continue;
            choices.Add(new ArmouryChoice(
                entry,
                cost.Value,
                !state.IsLocked && Fits(config, slot, state.Item, cost.Value),
                state.Item is not null && entry.Name == state.Item.Name));
        }

        return choices
            .OrderBy(c => c.Cost)
            .ThenBy(c => c.Entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Put <paramref name="entry"/> in the slot in place of whatever it holds; false when refused.</summary>
    public static bool Equip(UnitConfiguration config, ArmourySlot slot, MagicItemEntry entry)
    {
        var state = Slot(config, slot);
        var category = ArmourySlots.CategoryOf(slot);
        if (state.IsLocked || entry.Category != category) return false;

        var cost = CostOf(config, slot, state.Item, entry);
        if (cost is null || !Fits(config, slot, state.Item, cost.Value)) return false;

        // The item already there keeps the effect the user configured on it.
        if (state.Item is not null && state.Item.Name == entry.Name) return true;

        var item = new SelectedMagicItem { Name = entry.Name, Category = entry.Category, PointsCost = cost.Value };
        if (slot == ArmourySlot.Banner)
        {
            config.Loadout.SelectedBanner = item;
        }
        else
        {
            config.SelectedMagicItems.RemoveAll(i => i.Category == category);
            config.SelectedMagicItems.Add(item);
        }
        return true;
    }

    /// <summary>Empty the slot, locked or not; true when it held anything.</summary>
    public static bool Clear(UnitConfiguration config, ArmourySlot slot)
    {
        if (slot != ArmourySlot.Banner)
            return config.SelectedMagicItems.RemoveAll(i => i.Category == ArmourySlots.CategoryOf(slot)) > 0;

        var had = config.Loadout.SelectedBanner is not null;
        config.Loadout.SelectedBanner = null;
        return had;
    }

    /// <summary>The banner, or the first selected item of the slot's category.</summary>
    private static SelectedMagicItem? CurrentItem(UnitConfiguration config, ArmourySlot slot) =>
        slot == ArmourySlot.Banner
            ? config.Loadout.SelectedBanner
            : config.SelectedMagicItems.FirstOrDefault(i => i.Category == ArmourySlots.CategoryOf(slot));

    /// <summary>Why the unit may not fill the slot; null when it may.</summary>
    private static string? LockReasonOf(UnitConfiguration config, ArmourySlot slot) => slot switch
    {
        ArmourySlot.Arcane => config.CanCarryArcaneItems ? null : ArcaneLock,
        ArmourySlot.Banner => BannerLockReason(config),
        _ => null,
    };

    /// <summary>Open where the standard bearer has a banner allowance, as the old banner picker was.</summary>
    private static string? BannerLockReason(UnitConfiguration config)
    {
        if (config.HasStandardBearer && config.BannerBudget is int) return null;
        if (config.Loadout.IsBattleStandardBearer) return BsbBannerLock;
        return config.IsBattleStandardEligible ? BsbOnlyBannerLock : NoBannerLock;
    }

    /// <summary>What <paramref name="entry"/> costs in place of <paramref name="current"/>; null when no copy may be taken.</summary>
    private static double? CostOf(
        UnitConfiguration config, ArmourySlot slot, SelectedMagicItem? current, MagicItemEntry entry) =>
        slot == ArmourySlot.Banner
            ? ParseBannerPoints(entry.Points)
            : MagicItemPricing.NextCopyCost(
                config.SelectedMagicItems.Where(i => !ReferenceEquals(i, current)), entry);

    /// <summary>Whether <paramref name="cost"/> fits the budget once <paramref name="current"/> is given back.</summary>
    private static bool Fits(UnitConfiguration config, ArmourySlot slot, SelectedMagicItem? current, double cost) =>
        slot == ArmourySlot.Banner
            ? config.BannerBudget is int cap && cost <= cap
            : cost <= (config.MagicItemAllowanceRemaining ?? 0) + (current?.PointsCost ?? 0);

    // Same parse as MagicBannerSelector: a banner's points are one number, unparsed text is free.
    private static double ParseBannerPoints(string points) =>
        double.TryParse(points, out var v) ? v : 0;
}
