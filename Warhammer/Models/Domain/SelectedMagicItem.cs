using Warhammer.Models.Enums;

namespace Warhammer.Models.Domain;

/// <summary>
/// A magic item selected by the user, with its manually-configured combat modifier.
/// Points cost is tracked for budget enforcement.
/// </summary>
public record SelectedMagicItem
{
    /// <summary>Item name as it appears in the army book.</summary>
    public required string Name { get; init; }

    /// <summary>Item category: magic_weapon, magic_armour, talisman, arcane_item, enchanted_item, magic_standard.</summary>
    public required string Category { get; init; }

    /// <summary>Points cost of the item.</summary>
    public required double PointsCost { get; init; }

    /// <summary>The combat modifier this item applies. Configured by the user via the modifier editor.</summary>
    public UnitModifier Modifier { get; init; } = new();

    /// <summary>
    /// The close combat weapon a magic weapon counts as; null for a hand weapon. Read from the
    /// item pool by <see cref="MagicItemGear"/>, never saved with a list.
    /// </summary>
    public CloseCombatWeaponKey? CountsAs { get; init; }

    /// <summary>
    /// The weapon a magic weapon counts as on a mounted model where that differs (the lance of a
    /// "Spear/light lance"); null when it is <see cref="CountsAs"/>. Never saved with a list.
    /// </summary>
    public CloseCombatWeaponKey? CountsAsMounted { get; init; }

    /// <summary>
    /// True for a magic weapon used for shooting (a bow, a pistol), which leaves the weapon the model
    /// fights with alone. Read from the item pool by <see cref="MagicItemGear"/>, never saved with a list.
    /// </summary>
    public bool IsMissile { get; init; }

    /// <summary>What a magic armour is worn as. Read from the item pool by <see cref="MagicItemGear"/>, never saved with a list.</summary>
    public MagicArmourKind ArmourKind { get; init; }
}
