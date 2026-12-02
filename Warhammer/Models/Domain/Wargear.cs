using Warhammer.Models.Enums;
using Warhammer.Models.Json;
using Warhammer.Services;

namespace Warhammer.Models.Domain;

/// <summary>How a group of bought gear is picked: a checkbox, one of several or none, or any number.</summary>
public enum WargearControl { Checkbox, Pick, Many }

/// <summary>
/// One piece of gear a group offers, priced as the unit's points cost counts it.
/// <see cref="NotUsedReason"/> says why a selected choice does nothing beside the model's magic
/// items; null when it is used or not selected.
/// </summary>
public sealed record WargearChoice(
    int ChoiceIndex, string Name, double Points, bool PerModel, bool IsSelected, string? NotUsedReason);

/// <summary>One option of the unit as the Armoury offers it; <see cref="OptionIndex"/> indexes the unit's own options.</summary>
public sealed record WargearGroup(
    int OptionIndex, string Label, WargearControl Control, IReadOnlyList<WargearChoice> Choices);

/// <summary>A selected choice the model carries but does not use, with the group it sits in.</summary>
public sealed record UnusedWargear(WargearGroup Group, WargearChoice Choice);

/// <summary>
/// The bought-gear side of the Armoury: the weapon, armour and mount options the Builder's editor
/// shows in those sections, written with the editor's semantics, and which weapons and armour a
/// magic weapon, suit or shield leaves unused.
/// </summary>
public static class Wargear
{
    /// <summary>The sections that hold weapons and armour, which magic items can leave unused.</summary>
    private static readonly OptionSection[] GearSections = [OptionSection.Weapons, OptionSection.Armour];

    /// <summary>The editor sections the Armoury offers.</summary>
    private static readonly OptionSection[] ArmourySections = [.. GearSections, OptionSection.Mount];

    /// <summary>The unit's options in <paramref name="section"/>, in book order; empty for any section but weapons, armour and mount.</summary>
    public static IReadOnlyList<WargearGroup> Groups(UnitConfiguration config, OptionSection section)
    {
        if (!ArmourySections.Contains(section)) return [];

        return OptionLayout.Arrange(config.UnitEntry.Options)
            .Where(p => p.Section == section && ItemsOf(p.Option).Count > 0)
            .Select(p => GroupOf(config, p))
            .ToList();
    }

    /// <summary>
    /// Select or clear one choice as the Builder's editor would. When the option brings a close
    /// combat weapon, a choice turned on in a checkbox or dropdown makes the model fight with the
    /// bought weapon; otherwise it keeps its weapon while it still has it. Missile, armour and mount
    /// options leave <see cref="UnitConfiguration.SelectedWeapon"/> alone. False when the option is
    /// not weapon, armour or mount, the choice is out of range, or the choice is already as asked.
    /// </summary>
    public static bool Set(UnitConfiguration config, int optionIndex, int choiceIndex, bool on)
    {
        var options = config.UnitEntry.Options;
        if (options is null || optionIndex < 0 || optionIndex >= options.Count) return false;

        var option = options[optionIndex];
        var section = OptionLayout.SectionOf(option);
        if (section is not { } placed || !ArmourySections.Contains(placed)) return false;
        if (choiceIndex < 0 || choiceIndex >= ItemsOf(option).Count) return false;
        if (config.SelectedChoicesIn(optionIndex).Contains(choiceIndex) == on) return false;

        switch (ControlOf(option))
        {
            case WargearControl.Many:
                SetMany(config, optionIndex, choiceIndex, on);
                break;
            case WargearControl.Checkbox when !on:
            case WargearControl.Pick when !on:
                config.SelectedUpgrades.Remove(optionIndex);
                break;
            default:
                config.SelectedUpgrades[optionIndex] = choiceIndex;
                break;
        }

        if (section == OptionSection.Weapons && BringsCloseCombatWeapon(option))
        {
            bool picked = on && ControlOf(option) is WargearControl.Checkbox or WargearControl.Pick;
            if (picked || !config.EffectiveWeapons.Contains(config.SelectedWeapon))
                config.SelectedWeapon = config.ListedWeapon;
        }
        return true;
    }

    /// <summary>True when any choice of <paramref name="option"/> brings a close combat weapon.</summary>
    private static bool BringsCloseCombatWeapon(UnitOption option) =>
        ItemsOf(option).Any(items => items.Any(n => OptionLayout.KindOf(n) == GearKind.CloseCombatWeapon));

    /// <summary>Every selected weapon and armour choice the model does not use, with its group.</summary>
    public static IReadOnlyList<UnusedWargear> Unused(UnitConfiguration config) =>
        GearSections
            .SelectMany(section => Groups(config, section))
            .SelectMany(g => g.Choices.Where(c => c.NotUsedReason is not null).Select(c => new UnusedWargear(g, c)))
            .ToList();

    /// <summary>
    /// The names of the selected weapon or armour choices <paramref name="entry"/> would leave unused
    /// if the model took it: bought close combat weapons for a magic weapon, a bought suit for a magic
    /// suit, a bought shield for a magic shield. Empty for any other item, a magic missile weapon included.
    /// </summary>
    public static IReadOnlyList<string> Displaced(UnitConfiguration config, MagicItemEntry entry)
    {
        if (MagicItemGear.IsMissileWeapon(entry)) return [];

        Func<string, bool>? displaces = entry.Category switch
        {
            MagicItemCategories.MagicWeapon => n => OptionLayout.KindOf(n) == GearKind.CloseCombatWeapon,
            MagicItemCategories.MagicArmour => MagicItemGear.ArmourOf(entry) switch
            {
                var kind when MagicItemGear.IsSuit(kind) => n => ArmourKeyOf(n) is { } key && UnitConfiguration.IsBodyArmour(key),
                MagicArmourKind.Shield => n => ArmourKeyOf(n) == ArmourKey.Shields,
                _ => null,
            },
            _ => null,
        };
        if (displaces is null) return [];

        return OptionLayout.Arrange(config.UnitEntry.Options)
            .Where(p => GearSections.Contains(p.Section))
            .SelectMany(p =>
            {
                var items = ItemsOf(p.Option);
                var group = GroupOf(config, p);
                return config.SelectedChoicesIn(p.Index)
                    .Where(ci => ci < items.Count && items[ci].Any(displaces))
                    .Select(ci => group.Choices[ci].Name);
            })
            .ToList();
    }

    /// <summary>What the selected weapon, armour and mount choices cost the unit, as its points cost counts them.</summary>
    public static double Points(UnitConfiguration config) =>
        ArmourySections
            .SelectMany(section => Groups(config, section))
            .SelectMany(g => g.Choices)
            .Where(c => c.IsSelected)
            .Sum(c => c.PerModel ? c.Points * config.ModelCount : c.Points);

    /// <summary>The model's unmodified armour save, as the roster prints it; null when it has none.</summary>
    public static int? ArmourSave(UnitConfiguration config)
    {
        int modifier = config.ComputeBaseArmourModifier();
        return modifier > 0 ? 7 - modifier : null;
    }

    /// <summary>The editor's control: a mount is a dropdown; one choice or a flat upgrade a checkbox; "choose any" checkboxes; else a dropdown.</summary>
    private static WargearControl ControlOf(UnitOption option) =>
        option.IsType(OptionType.Mount) ? WargearControl.Pick
        : !option.IsType(OptionType.Equipment) || option.Choices is not { Count: > 1 } ? WargearControl.Checkbox
        : option.AllowsMultipleChoices ? WargearControl.Many
        : WargearControl.Pick;

    /// <summary>True for options whose choices are listed: equipment and mounts, as opposed to a flat upgrade.</summary>
    private static bool HasChoices(UnitOption option) =>
        option.IsType(OptionType.Equipment) || option.IsType(OptionType.Mount);

    /// <summary>The item names each choice brings, by choice index; a flat upgrade is one choice naming itself.</summary>
    private static IReadOnlyList<IReadOnlyList<string>> ItemsOf(UnitOption option) =>
        HasChoices(option)
            ? (option.Choices ?? []).Select(c => (IReadOnlyList<string>)c.Name).ToList()
            : [[option.Upgrade ?? ""]];

    private static WargearGroup GroupOf(UnitConfiguration config, OptionPlacement placement)
    {
        var option = placement.Option;
        var selected = config.SelectedChoicesIn(placement.Index).ToHashSet();
        var items = ItemsOf(option);
        var choices = new List<WargearChoice>();

        for (int ci = 0; ci < items.Count; ci++)
        {
            bool isSelected = selected.Contains(ci);
            var (name, points, perModel) = HasChoices(option)
                ? (OptionLayout.ChoiceName(option.Choices![ci]), option.Choices[ci].Points ?? 0, option.Choices[ci].PerModel)
                : (OptionLayout.UpgradeName(option), option.Points ?? 0, option.PerModel ?? false);
            // A mount is always ridden, so only weapons and armour can go unused.
            var reason = isSelected && placement.Section != OptionSection.Mount ? NotUsedReason(config, items[ci]) : null;
            choices.Add(new WargearChoice(ci, name, points, perModel, isSelected, reason));
        }

        return new WargearGroup(placement.Index, placement.Label, ControlOf(option), choices);
    }

    /// <summary>The editor's "choose any" toggle, which first absorbs a pick saved while the group was a dropdown.</summary>
    private static void SetMany(UnitConfiguration config, int optionIndex, int choiceIndex, bool on)
    {
        if (!config.SelectedMultiUpgrades.TryGetValue(optionIndex, out var picks))
        {
            picks = [];
            if (config.SelectedUpgrades.TryGetValue(optionIndex, out var legacy) && legacy >= 0)
                picks.Add(legacy);
            config.SelectedUpgrades.Remove(optionIndex);
            config.SelectedMultiUpgrades[optionIndex] = picks;
        }

        if (on && !picks.Contains(choiceIndex)) picks.Add(choiceIndex);
        else if (!on) picks.Remove(choiceIndex);
    }

    /// <summary>Why gear bringing <paramref name="items"/> is not used beside the model's magic items; null when it is.</summary>
    private static string? NotUsedReason(UnitConfiguration config, IReadOnlyList<string> items)
    {
        if (config.MagicWeapon is { } weapon && items.Any(n => OptionLayout.KindOf(n) == GearKind.CloseCombatWeapon))
            return $"Not used in combat: the model fights with {The(weapon.Name)}.";
        if (config.MagicBodyArmour is { } suit && items.Any(n => ArmourKeyOf(n) is { } key && UnitConfiguration.IsBodyArmour(key)))
            return $"Replaced by {The(suit.Name)}: a model wears one suit of armour.";
        if (config.MagicShield is { } shield && items.Any(n => ArmourKeyOf(n) == ArmourKey.Shields))
            return $"Replaced by {The(shield.Name)}: a model carries one shield.";
        return null;
    }

    private static ArmourKey? ArmourKeyOf(string itemName) =>
        EquipmentParser.TryNormalize(itemName, out var key, out bool isWeapon)
        && !isWeapon
        && ArmourKeyExtensions.TryFromJsonKey(key, out var armour)
            ? armour
            : null;

    /// <summary>"the Sword of Might"; a name that starts with its own article ("The Grail Shield") stays as it is.</summary>
    private static string The(string name) =>
        name.StartsWith("The ", StringComparison.OrdinalIgnoreCase) ? name : $"the {name}";
}
