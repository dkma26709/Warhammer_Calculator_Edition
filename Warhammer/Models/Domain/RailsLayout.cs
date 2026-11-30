using System.Globalization;

namespace Warhammer.Models.Domain;

/// <summary>A rectangle on the Armoury stage, in stage pixels.</summary>
public readonly record struct StageRect(double X, double Y, double Width, double Height);

/// <summary>
/// One slot box on a rail: its centre, and when the card pins its item, the pin on the painting
/// and the SVG path of the leader line from the box edge to it.
/// </summary>
public sealed record RailsBox(ArmourySlot Slot, bool IsLeft, double CentreX, double CentreY,
                              double? PinX, double? PinY, string? LeaderPath);

/// <summary>Where the card and the six boxes go; <see cref="Boxes"/> follow <see cref="ArmourySlots.All"/>.</summary>
public sealed record RailsPlan(StageRect Card, IReadOnlyList<RailsBox> Boxes);

/// <summary>
/// The rails geometry of the Armoury window: the card centred on the stage, the six boxes in a
/// column either side, each beside its item's spot on the painting and clear of the others.
/// </summary>
public static class RailsLayout
{
    public const double StageWidth = 528, StageHeight = 792, Tile = 68;

    private const double Margin = 14, Inset = 26, Gap = 16, Stub = 16;

    /// <summary>Lay out the stage for a card with <paramref name="pins"/>; null for a card without pins.</summary>
    public static RailsPlan Compute(ItemPinSet? pins)
    {
        var scale = StageHeight * 0.85 / ItemPinSet.CardHeight;
        var width = ItemPinSet.CardWidth * scale;
        var height = ItemPinSet.CardHeight * scale;
        var card = new StageRect((StageWidth - width) / 2, (StageHeight - height) / 2, width, height);

        (double X, double Y) ToStage(CardPoint p) => (
            Math.Round(p.X * scale + card.X, MidpointRounding.AwayFromZero),
            Math.Round(p.Y * scale + card.Y, MidpointRounding.AwayFromZero));

        // The banner has no spot; it orders last across and first down, so it tops the right rail.
        var ordering = ArmourySlots.All.ToDictionary(slot => slot, slot =>
            !ArmourySlots.HasPin(slot) ? (X: double.PositiveInfinity, Y: double.NegativeInfinity)
            : ToStage(pins is not null && pins.TryGet(slot, out var pin) ? pin : ItemPinSet.Placeholder.Points[slot]));

        var across = ArmourySlots.All.OrderBy(slot => ordering[slot].X).ThenBy(slot => slot).ToList();
        var left = across.Take(3).ToHashSet();
        var centreY = new Dictionary<ArmourySlot, double>();
        Stack(across.Take(3), ordering, centreY);
        Stack(across.Skip(3), ordering, centreY);

        var boxes = ArmourySlots.All.Select(slot =>
        {
            var isLeft = left.Contains(slot);
            var cx = isLeft ? Margin + Tile / 2 : StageWidth - Margin - Tile / 2;
            var cy = centreY[slot];
            if (pins is null || !ArmourySlots.HasPin(slot) || !pins.TryGet(slot, out var pin))
                return new RailsBox(slot, isLeft, cx, cy, null, null, null);

            var (px, py) = ToStage(pin);
            var edge = isLeft ? cx + Tile / 2 : cx - Tile / 2;
            var elbow = isLeft ? edge + Stub : edge - Stub;
            var path = string.Create(CultureInfo.InvariantCulture, $"M{edge} {cy} H{elbow} L{px} {py}");
            return new RailsBox(slot, isLeft, cx, cy, px, py, path);
        }).ToList();

        return new RailsPlan(card, boxes);
    }

    /// <summary>Put a rail's boxes in spot order, as near their spots as a step apart within the rail allows.</summary>
    private static void Stack(
        IEnumerable<ArmourySlot> column,
        Dictionary<ArmourySlot, (double X, double Y)> ordering,
        Dictionary<ArmourySlot, double> centreY)
    {
        const double lo = Tile / 2 + Inset, hi = StageHeight - Tile / 2 - Inset, step = Tile + Gap;
        var slots = column.OrderBy(slot => ordering[slot].Y).ThenBy(slot => slot).ToList();
        var y = slots.Select(slot => ordering[slot].Y).ToArray();

        for (var i = 0; i < y.Length; i++)
            y[i] = Math.Max(y[i], i > 0 ? y[i - 1] + step : lo);
        for (var i = y.Length - 1; i >= 0; i--)
            y[i] = Math.Min(y[i], i < y.Length - 1 ? y[i + 1] - step : hi);

        for (var i = 0; i < slots.Count; i++)
            centreY[slots[i]] = Math.Round(y[i], MidpointRounding.AwayFromZero);
    }
}
