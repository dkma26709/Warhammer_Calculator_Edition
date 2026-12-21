namespace Warhammer.Models.Enums;

/// <summary>
/// Identifies an armour piece from core-rules.json, by its JSON key or by its name there.
/// </summary>
public enum ArmourKey
{
    LightArmour,
    MediumArmour,
    HeavyArmour,
    Shields,
    Buckler,
    Barding,
}

public static class ArmourKeyExtensions
{
    private static readonly Dictionary<string, ArmourKey> FromJson = new(StringComparer.OrdinalIgnoreCase)
    {
        ["lightArmour"] = ArmourKey.LightArmour,
        ["mediumArmour"] = ArmourKey.MediumArmour,
        ["heavyArmour"] = ArmourKey.HeavyArmour,
        ["shields"] = ArmourKey.Shields,
        ["buckler"] = ArmourKey.Buckler,
        ["barding"] = ArmourKey.Barding,
    };

    private static readonly Dictionary<ArmourKey, string> ToJson = FromJson
        .ToDictionary(kv => kv.Value, kv => kv.Key);

    /// <summary>Each armour's name in core-rules.json, whose items have names and no keys.</summary>
    private static readonly Dictionary<string, ArmourKey> FromName = new(StringComparer.OrdinalIgnoreCase)
    {
        ["LIGHT ARMOUR"] = ArmourKey.LightArmour,
        ["MEDIUM ARMOUR"] = ArmourKey.MediumArmour,
        ["HEAVY ARMOUR"] = ArmourKey.HeavyArmour,
        ["SHIELDS"] = ArmourKey.Shields,
        ["BUCKLER"] = ArmourKey.Buckler,
        ["BARDING"] = ArmourKey.Barding,
    };

    public static string ToJsonKey(this ArmourKey key) => ToJson[key];

    public static bool TryFromJsonKey(string jsonKey, out ArmourKey result)
        => FromJson.TryGetValue(jsonKey, out result);

    public static bool TryFromName(string name, out ArmourKey result)
        => FromName.TryGetValue(name.Trim(), out result);
}
