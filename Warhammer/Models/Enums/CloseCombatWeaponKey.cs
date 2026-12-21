namespace Warhammer.Models.Enums;

/// <summary>
/// Identifies a close combat weapon from core-rules.json, by its JSON key or by its name there.
/// </summary>
public enum CloseCombatWeaponKey
{
    HandWeapon,
    TwoAdditionalHandWeapons,
    Polearm,
    GreatWeapon,
    Flail,
    Spear,
    Pike,
    LightLance,
    HeavyLance,
}

public static class CloseCombatWeaponKeyExtensions
{
    private static readonly Dictionary<string, CloseCombatWeaponKey> FromJson = new(StringComparer.OrdinalIgnoreCase)
    {
        ["handWeapon"] = CloseCombatWeaponKey.HandWeapon,
        ["two_additionalHandWeapons"] = CloseCombatWeaponKey.TwoAdditionalHandWeapons,
        ["polearm"] = CloseCombatWeaponKey.Polearm,
        ["greatWeapon"] = CloseCombatWeaponKey.GreatWeapon,
        ["flail"] = CloseCombatWeaponKey.Flail,
        ["spear"] = CloseCombatWeaponKey.Spear,
        ["pike"] = CloseCombatWeaponKey.Pike,
        ["lightLance"] = CloseCombatWeaponKey.LightLance,
        ["heavyLance"] = CloseCombatWeaponKey.HeavyLance,
    };

    private static readonly Dictionary<CloseCombatWeaponKey, string> ToJson = FromJson
        .ToDictionary(kv => kv.Value, kv => kv.Key);

    /// <summary>Each weapon's name in core-rules.json, whose items have names and no keys.</summary>
    private static readonly Dictionary<string, CloseCombatWeaponKey> FromName = new(StringComparer.OrdinalIgnoreCase)
    {
        ["HAND WEAPON"] = CloseCombatWeaponKey.HandWeapon,
        ["TWO/ADDITIONAL HAND WEAPONS"] = CloseCombatWeaponKey.TwoAdditionalHandWeapons,
        ["POLEARM"] = CloseCombatWeaponKey.Polearm,
        ["GREAT WEAPON"] = CloseCombatWeaponKey.GreatWeapon,
        ["FLAIL"] = CloseCombatWeaponKey.Flail,
        ["SPEAR"] = CloseCombatWeaponKey.Spear,
        ["PIKE"] = CloseCombatWeaponKey.Pike,
        ["LIGHT LANCE"] = CloseCombatWeaponKey.LightLance,
        ["HEAVY LANCE"] = CloseCombatWeaponKey.HeavyLance,
    };

    public static string ToJsonKey(this CloseCombatWeaponKey key) => ToJson[key];

    public static bool TryFromJsonKey(string jsonKey, out CloseCombatWeaponKey result)
        => FromJson.TryGetValue(jsonKey, out result);

    public static bool TryFromName(string name, out CloseCombatWeaponKey result)
        => FromName.TryGetValue(name.Trim(), out result);
}
