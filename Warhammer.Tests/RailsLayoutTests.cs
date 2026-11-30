using System.Globalization;
using System.Text.RegularExpressions;
using Warhammer.Models.Domain;

namespace Warhammer.Tests;

/// <summary>
/// The rails geometry of the Armoury window: the card centred on a 528×792 stage, three slot
/// boxes in a column either side, each beside its item's spot and joined to it by a leader.
/// </summary>
public class RailsLayoutTests
{
    private const double Step = RailsLayout.Tile + 16;
    private const double Top = 60, Bottom = 732;

    private static readonly Regex Leader = new(@"^M(\S+) (\S+) H(\S+) L(\S+) (\S+)$");

    private static IEnumerable<ArmourySlot> Column(RailsPlan plan, bool left) =>
        plan.Boxes.Where(b => b.IsLeft == left).Select(b => b.Slot);

    [Fact]
    public void Card_IsScaledTo85PercentOfTheStageHeight_AndCentred()
    {
        var card = RailsLayout.Compute(null).Card;

        Assert.Equal(448.8, card.Width, 6);
        Assert.Equal(673.2, card.Height, 6);
        Assert.Equal(39.6, card.X, 6);
        Assert.Equal(59.4, card.Y, 6);
    }

    [Fact]
    public void Placeholder_SplitsTheSlotsAcrossTheRails_WithTheBannerTopRight()
    {
        var plan = RailsLayout.Compute(ItemPinSet.Placeholder);

        Assert.Equal(ArmourySlots.All, plan.Boxes.Select(b => b.Slot));
        Assert.Equal(
            new HashSet<ArmourySlot> { ArmourySlot.Weapon, ArmourySlot.Enchanted, ArmourySlot.Armour },
            Column(plan, left: true).ToHashSet());
        Assert.Equal(
            new HashSet<ArmourySlot> { ArmourySlot.Talisman, ArmourySlot.Arcane, ArmourySlot.Banner },
            Column(plan, left: false).ToHashSet());

        var right = plan.Boxes.Where(b => !b.IsLeft).ToList();
        Assert.Equal(ArmourySlot.Banner, right.MinBy(b => b.CentreY)!.Slot);
        Assert.All(plan.Boxes, b => Assert.Equal(b.IsLeft ? 48 : 480, b.CentreX));
    }

    [Fact]
    public void Placeholder_PutsEachBoxBesideItsSpot()
    {
        var y = RailsLayout.Compute(ItemPinSet.Placeholder).Boxes.ToDictionary(b => b.Slot, b => b.CentreY);

        // Spot y × 1.4025 + 59.4, rounded; the banner starts at the top of the rail.
        Assert.Equal(326, y[ArmourySlot.Armour]);
        Assert.Equal(413, y[ArmourySlot.Enchanted]);
        Assert.Equal(550, y[ArmourySlot.Weapon]);
        Assert.Equal(256, y[ArmourySlot.Talisman]);
        Assert.Equal(413, y[ArmourySlot.Arcane]);
        Assert.Equal(Top, y[ArmourySlot.Banner]);
    }

    public static TheoryData<string> PinSets => new() { "placeholder", "crowded", "low", "none" };

    [Theory]
    [MemberData(nameof(PinSets))]
    public void Boxes_InAColumn_AreAStepApartAndInsideTheRail(string pinSet)
    {
        var plan = RailsLayout.Compute(Pins(pinSet));

        foreach (var left in new[] { true, false })
        {
            var ys = plan.Boxes.Where(b => b.IsLeft == left).Select(b => b.CentreY).Order().ToList();
            Assert.Equal(3, ys.Count);
            Assert.All(ys, cy => Assert.InRange(cy, Top, Bottom));
            for (var i = 1; i < ys.Count; i++)
                Assert.True(ys[i] - ys[i - 1] >= Step, $"{pinSet}: {ys[i - 1]} and {ys[i]} are closer than {Step}");
        }
    }

    [Theory]
    [MemberData(nameof(PinSets))]
    public void EveryPinnedBox_HasALeaderFromItsEdgeToItsPin(string pinSet)
    {
        var pins = Pins(pinSet);
        var plan = RailsLayout.Compute(pins);
        var scale = RailsLayout.StageHeight * 0.85 / ItemPinSet.CardHeight;

        foreach (var box in plan.Boxes)
        {
            if (pins is null || !ArmourySlots.HasPin(box.Slot) || !pins.TryGet(box.Slot, out var spot))
            {
                Assert.Null(box.LeaderPath);
                Assert.Null(box.PinX);
                Assert.Null(box.PinY);
                continue;
            }

            Assert.Equal(Math.Round(spot.X * scale + plan.Card.X, MidpointRounding.AwayFromZero), box.PinX);
            Assert.Equal(Math.Round(spot.Y * scale + plan.Card.Y, MidpointRounding.AwayFromZero), box.PinY);

            var m = Leader.Match(box.LeaderPath!);
            Assert.True(m.Success, $"{box.Slot}: unexpected leader \"{box.LeaderPath}\"");
            double At(int group) => double.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture);
            var edge = box.IsLeft ? box.CentreX + RailsLayout.Tile / 2 : box.CentreX - RailsLayout.Tile / 2;
            Assert.Equal(edge, At(1));
            Assert.Equal(box.CentreY, At(2));
            Assert.Equal(box.IsLeft ? edge + 16 : edge - 16, At(3));
            Assert.Equal(box.PinX, At(4));
            Assert.Equal(box.PinY, At(5));
        }
    }

    [Fact]
    public void Placeholder_LeaderOfTheWeapon_IsTheExactPath()
    {
        var weapon = RailsLayout.Compute(ItemPinSet.Placeholder).Boxes.Single(b => b.Slot == ArmourySlot.Weapon);

        // (97, 350) on the card is (175.6425, 550.275) on the stage.
        Assert.Equal("M82 550 H98 L176 550", weapon.LeaderPath);
    }

    [Fact]
    public void NoPins_GiveThePlaceholderBoxes_WithoutPinsOrLeaders()
    {
        var withPins = RailsLayout.Compute(ItemPinSet.Placeholder);
        var without = RailsLayout.Compute(null);

        Assert.Equal(withPins.Card, without.Card);
        Assert.Equal(
            withPins.Boxes.Select(b => (b.Slot, b.IsLeft, b.CentreX, b.CentreY)),
            without.Boxes.Select(b => (b.Slot, b.IsLeft, b.CentreX, b.CentreY)));
        Assert.All(without.Boxes, b =>
        {
            Assert.Null(b.PinX);
            Assert.Null(b.PinY);
            Assert.Null(b.LeaderPath);
        });
    }

    [Fact]
    public void PinsCrowdedAtOneHeight_ArePushedApart()
    {
        var plan = RailsLayout.Compute(Pins("crowded"));

        Assert.Equal([ArmourySlot.Weapon, ArmourySlot.Armour, ArmourySlot.Talisman], Column(plan, left: true));
        var left = plan.Boxes.Where(b => b.IsLeft).Select(b => b.CentreY).ToList();
        // All three spots are at stage y 396; ties keep enum order down the rail.
        Assert.Equal([396.0, 396 + Step, 396 + 2 * Step], left);
        Assert.All(plan.Boxes.Where(b => b.Slot != ArmourySlot.Banner), b => Assert.Equal(396, b.PinY));
    }

    [Fact]
    public void ASlotTheCardDoesNotPin_IsPlacedByThePlaceholderSpot_WithoutALeader()
    {
        var pins = new ItemPinSet(ItemPinSet.Placeholder.Points
            .Where(p => p.Key != ArmourySlot.Talisman)
            .ToDictionary(p => p.Key, p => p.Value));

        var withPins = RailsLayout.Compute(ItemPinSet.Placeholder).Boxes;
        var boxes = RailsLayout.Compute(pins).Boxes;

        var talisman = boxes.Single(b => b.Slot == ArmourySlot.Talisman);
        Assert.Null(talisman.LeaderPath);
        Assert.Equal(withPins.Select(b => b.CentreY), boxes.Select(b => b.CentreY));
    }

    private static ItemPinSet? Pins(string name) => name switch
    {
        "placeholder" => ItemPinSet.Placeholder,
        // Five spots at y 240 (stage 396), spread across the card.
        "crowded" => new ItemPinSet(new Dictionary<ArmourySlot, CardPoint>
        {
            [ArmourySlot.Weapon] = new(40, 240),
            [ArmourySlot.Armour] = new(100, 240),
            [ArmourySlot.Talisman] = new(160, 240),
            [ArmourySlot.Enchanted] = new(220, 240),
            [ArmourySlot.Arcane] = new(280, 240),
        }),
        // Everything at the foot of the card, so the rails are pushed up from the bottom.
        "low" => new ItemPinSet(new Dictionary<ArmourySlot, CardPoint>
        {
            [ArmourySlot.Weapon] = new(0, 480),
            [ArmourySlot.Armour] = new(80, 470),
            [ArmourySlot.Talisman] = new(160, 480),
            [ArmourySlot.Enchanted] = new(240, 475),
            [ArmourySlot.Arcane] = new(320, 480),
        }),
        _ => null,
    };
}
