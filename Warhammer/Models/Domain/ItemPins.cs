using System.Text.Json;

namespace Warhammer.Models.Domain;

/// <summary>A spot on a unit card, in pixels of the 320×480 portrait.</summary>
public readonly record struct CardPoint(int X, int Y);

/// <summary>Where each item sits on one unit card; a slot without a point has no pin on it.</summary>
public sealed class ItemPinSet
{
    public const int CardWidth = 320, CardHeight = 480;

    public ItemPinSet(IReadOnlyDictionary<ArmourySlot, CardPoint> points) =>
        Points = new Dictionary<ArmourySlot, CardPoint>(points);

    /// <summary>The pinned slots and their spots.</summary>
    public IReadOnlyDictionary<ArmourySlot, CardPoint> Points { get; }

    /// <summary>The spot of <paramref name="slot"/>'s item, when the card has one.</summary>
    public bool TryGet(ArmourySlot slot, out CardPoint point) => Points.TryGetValue(slot, out point);

    /// <summary>
    /// True for an image in the card's 2:3 shape, at any size; the wiki portraits (60×130, 120×260)
    /// are taller and would stretch in the card's frame, so the window draws the figure instead.
    /// </summary>
    public static bool IsCardShaped(int width, int height) =>
        width > 0 && height > 0
        && Math.Abs((double)width / height - (double)CardWidth / CardHeight) <= 0.01;

    /// <summary>The spots on the drawn figure shown while a unit has no card yet.</summary>
    public static ItemPinSet Placeholder { get; } = new(new Dictionary<ArmourySlot, CardPoint>
    {
        [ArmourySlot.Weapon] = new(97, 350),
        [ArmourySlot.Armour] = new(160, 190),
        [ArmourySlot.Talisman] = new(160, 140),
        [ArmourySlot.Enchanted] = new(148, 252),
        [ArmourySlot.Arcane] = new(206, 252),
    });
}

/// <summary>Reads <c>wwwroot/data/item-pins.json</c>: faction key → portrait slug → category key → [x, y].</summary>
public static class ItemPins
{
    /// <summary>
    /// Faction json key → portrait slug → pins. Throws <see cref="JsonException"/> on bad JSON and
    /// <see cref="FormatException"/> on a wrong shape, an unknown or banner category, or a bad point.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, ItemPinSet>> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var factions = new Dictionary<string, IReadOnlyDictionary<string, ItemPinSet>>();

        foreach (var faction in ObjectProperties(doc.RootElement, "the file"))
        {
            var cards = new Dictionary<string, ItemPinSet>();
            foreach (var card in ObjectProperties(faction.Value, faction.Name))
            {
                var where = $"{faction.Name}/{card.Name}";
                var points = new Dictionary<ArmourySlot, CardPoint>();
                foreach (var pin in ObjectProperties(card.Value, where))
                {
                    if (ArmourySlots.FromCategory(pin.Name) is not { } slot || !ArmourySlots.HasPin(slot))
                        throw new FormatException($"{where}: \"{pin.Name}\" is not a pinned item category");
                    if (!points.TryAdd(slot, ReadPoint(pin.Value, $"{where}/{pin.Name}")))
                        throw new FormatException($"{where}: \"{pin.Name}\" is listed twice");
                }
                if (!cards.TryAdd(card.Name, new ItemPinSet(points)))
                    throw new FormatException($"{where}: listed twice");
            }
            if (!factions.TryAdd(faction.Name, cards))
                throw new FormatException($"{faction.Name}: listed twice");
        }

        return factions;
    }

    /// <summary>The properties of a JSON object; throws when <paramref name="element"/> is not one.</summary>
    private static JsonElement.ObjectEnumerator ObjectProperties(JsonElement element, string where) =>
        element.ValueKind == JsonValueKind.Object
            ? element.EnumerateObject()
            : throw new FormatException($"{where}: expected an object, found {element.ValueKind}");

    /// <summary>An [x, y] pair of whole numbers.</summary>
    private static CardPoint ReadPoint(JsonElement element, string where)
    {
        if (element.ValueKind == JsonValueKind.Array && element.GetArrayLength() == 2
            && element[0].ValueKind == JsonValueKind.Number && element[0].TryGetInt32(out var x)
            && element[1].ValueKind == JsonValueKind.Number && element[1].TryGetInt32(out var y))
            return new CardPoint(x, y);
        throw new FormatException($"{where}: expected [x, y] in whole card pixels, found {element.GetRawText()}");
    }
}
