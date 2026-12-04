using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Services;

namespace Warhammer.Tests;

/// <summary>
/// The item spots on the unit cards, kept by hand in wwwroot/data/item-pins.json: faction key →
/// portrait slug → category key → [x, y] in card pixels. The PortraitFetcher never writes it.
/// </summary>
public class ItemPinTests
{
    private const string Sample = """
        {
          "the-empire": {
            "karl-franz": { "magic_weapon": [97, 350], "talisman": [160, 140] },
            "witch-hunter-general": { "arcane_item": [0, 480] }
          },
          "high-elves": { "teclis": {} }
        }
        """;

    private static string Wwwroot => Path.Combine(TestHelpers.FindProjectRoot(), "wwwroot");

    [Fact]
    public void Parse_ReadsEveryFactionCardAndPoint()
    {
        var pins = ItemPins.Parse(Sample);

        Assert.Equal(["high-elves", "the-empire"], pins.Keys.Order(StringComparer.Ordinal));
        var karl = pins["the-empire"]["karl-franz"];
        Assert.Equal(new Dictionary<ArmourySlot, CardPoint>
        {
            [ArmourySlot.Weapon] = new(97, 350),
            [ArmourySlot.Talisman] = new(160, 140),
        }, karl.Points);
        Assert.False(karl.TryGet(ArmourySlot.Armour, out _));
        Assert.True(pins["the-empire"]["witch-hunter-general"].TryGet(ArmourySlot.Arcane, out var arcane));
        Assert.Equal(new CardPoint(0, 480), arcane);
        Assert.Empty(pins["high-elves"]["teclis"].Points);
    }

    [Theory]
    [InlineData("magic_wand")]
    [InlineData("weapon_rune")]
    [InlineData("magic_standard")]
    public void Parse_Throws_OnACategoryThatHasNoPin(string category)
    {
        Assert.Throws<FormatException>(() =>
            ItemPins.Parse($$"""{ "the-empire": { "karl-franz": { "{{category}}": [1, 2] } } }"""));
    }

    [Theory]
    [InlineData("[1]")]
    [InlineData("[1, 2, 3]")]
    [InlineData("[1.5, 2]")]
    [InlineData("[\"1\", 2]")]
    [InlineData("{ \"x\": 1, \"y\": 2 }")]
    [InlineData("null")]
    public void Parse_Throws_OnABadPoint(string point)
    {
        Assert.Throws<FormatException>(() =>
            ItemPins.Parse($$"""{ "the-empire": { "karl-franz": { "magic_weapon": {{point}} } } }"""));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""{ "the-empire": [] }""")]
    [InlineData("""{ "the-empire": { "karl-franz": [97, 350] } }""")]
    public void Parse_Throws_OnTheWrongShape(string json)
    {
        Assert.Throws<FormatException>(() => ItemPins.Parse(json));
    }

    [Fact]
    public void Parse_Throws_OnMalformedJson()
    {
        Assert.ThrowsAny<JsonException>(() => ItemPins.Parse("""{ "the-empire": """));
    }

    [Fact]
    public void Placeholder_HasTheDrawnFiguresSpots_AndNoBanner()
    {
        Assert.Equal(new Dictionary<ArmourySlot, CardPoint>
        {
            [ArmourySlot.Weapon] = new(97, 350),
            [ArmourySlot.Armour] = new(160, 190),
            [ArmourySlot.Talisman] = new(160, 140),
            [ArmourySlot.Enchanted] = new(148, 252),
            [ArmourySlot.Arcane] = new(206, 252),
        }, ItemPinSet.Placeholder.Points);
    }

    [Theory]
    [InlineData(320, 480, true)]
    [InlineData(640, 960, true)]
    [InlineData(60, 130, false)]
    [InlineData(120, 260, false)]
    [InlineData(64, 152, false)]
    [InlineData(480, 320, false)]
    [InlineData(0, 0, false)]
    public void IsCardShaped_AcceptsOnlyTheCardsTwoByThreeShape(int width, int height, bool expected)
    {
        Assert.Equal(expected, ItemPinSet.IsCardShaped(width, height));
    }

    [Theory]
    [InlineData("the-empire/captain.webp", 320, 480)]
    // The next two are old wiki portraits: when one gets a watercolour card, swap in another of that size.
    [InlineData("dark-elves/dreadlord.webp", 60, 130)]
    [InlineData("beastmen/bestigor.webp", 120, 260)]
    public void WebPSize_ReadsTheShippedImages(string file, int width, int height)
    {
        Assert.Equal((width, height), WebPSize(Path.Combine(Wwwroot, "images", "units", file)));
    }

    /// <summary>The pixel size in a WebP file's header (lossy VP8, lossless VP8L or extended VP8X).</summary>
    private static (int Width, int Height) WebPSize(string path)
    {
        var b = new byte[30];
        using (var stream = File.OpenRead(path)) stream.ReadExactly(b);
        var chunk = System.Text.Encoding.ASCII.GetString(b, 12, 4);
        return chunk switch
        {
            "VP8 " => (BitConverter.ToUInt16(b, 26) & 0x3FFF, BitConverter.ToUInt16(b, 28) & 0x3FFF),
            "VP8L" => ((int)(BitConverter.ToUInt32(b, 21) & 0x3FFF) + 1, (int)((BitConverter.ToUInt32(b, 21) >> 14) & 0x3FFF) + 1),
            "VP8X" => ((b[24] | b[25] << 8 | b[26] << 16) + 1, (b[27] | b[28] << 8 | b[29] << 16) + 1),
            _ => throw new InvalidDataException($"{path}: unknown WebP chunk '{chunk}'"),
        };
    }

    [Fact]
    public void ShippedFile_PinsRealCardsWithinTheCard()
    {
        var pins = ItemPins.Parse(File.ReadAllText(Path.Combine(Wwwroot, "data", "item-pins.json")));
        var problems = new List<string>();

        foreach (var (faction, cards) in pins)
        {
            if (!FactionKeyExtensions.TryFromJsonKey(faction, out _))
                problems.Add($"{faction}: not a faction key");
            foreach (var (slug, set) in cards)
            {
                var image = Path.Combine(Wwwroot, "images", "units", faction, $"{slug}.webp");
                if (!File.Exists(image))
                    problems.Add($"{faction}/{slug}: no card images/units/{faction}/{slug}.webp");
                else if (WebPSize(image) is var (w, h) && !ItemPinSet.IsCardShaped(w, h))
                    problems.Add($"{faction}/{slug}: {w}×{h} is not a 2:3 card, so the window draws the figure and hides these spots");
                foreach (var (slot, p) in set.Points)
                    if (p.X is < 0 or > ItemPinSet.CardWidth || p.Y is < 0 or > ItemPinSet.CardHeight)
                        problems.Add($"{faction}/{slug}: {slot} ({p.X}, {p.Y}) is off the 320×480 card");
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void ShippedFile_GivesByteIdenticalCardsTheSameSpots()
    {
        // One painting is often filed under each system's name (wizard-lord, battle-wizard-lord);
        // a spot fixed on one copy and not the other would differ between game systems.
        var pins = ItemPins.Parse(File.ReadAllText(Path.Combine(Wwwroot, "data", "item-pins.json")));
        var problems = new List<string>();

        foreach (var (faction, cards) in pins)
        {
            var folder = Path.Combine(Wwwroot, "images", "units", faction);
            if (!Directory.Exists(folder)) continue; // reported by the card check
            var twinGroups = Directory.GetFiles(folder, "*.webp")
                .GroupBy(file => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))))
                .Select(g => g.Select(Path.GetFileNameWithoutExtension).OfType<string>().Order().ToList())
                .Where(slugs => slugs.Count > 1 && slugs.Any(cards.ContainsKey));

            foreach (var slugs in twinGroups)
            {
                var first = slugs.First(cards.ContainsKey);
                foreach (var slug in slugs.Where(s => s != first))
                {
                    if (!cards.TryGetValue(slug, out var set))
                        problems.Add($"{faction}/{slug}: the same painting as {first}, but without its spots");
                    else if (!SameSpots(cards[first], set))
                        problems.Add($"{faction}/{slug}: the same painting as {first}, but with other spots");
                }
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    // The window's circles in stage pixels: 13 at rest, 17 for the selected slot, each with a
    // stroke of about 2. A circle must clear every box, every other item's leader and every other circle.
    private const double ActivePin = 17, RestingPin = 13;

    [Fact]
    public void ShippedFileAndPlaceholder_KeepEveryCircleClearOfTheBoxesLeadersAndOtherCircles()
    {
        var pins = ItemPins.Parse(File.ReadAllText(Path.Combine(Wwwroot, "data", "item-pins.json")));
        var sets = pins
            .SelectMany(f => f.Value.Select(c => (Name: $"{f.Key}/{c.Key}", Set: c.Value)))
            .Append((Name: "placeholder", Set: ItemPinSet.Placeholder));
        var problems = new List<string>();

        foreach (var (name, set) in sets)
        {
            var plan = RailsLayout.Compute(set);
            var pinned = plan.Boxes.Where(b => b.PinX is not null).ToList();
            foreach (var box in pinned)
            {
                var pin = (X: box.PinX!.Value, Y: box.PinY!.Value);
                foreach (var other in plan.Boxes)
                    if (DistanceToBox(pin, other) is var d && d < ActivePin + 1)
                        problems.Add($"{name}: the {box.Slot} circle is {d:F0}px from the {other.Slot} box");

                foreach (var other in pinned.Where(o => o.Slot != box.Slot))
                {
                    var otherPin = (X: other.PinX!.Value, Y: other.PinY!.Value);
                    if (DistanceToLeader(otherPin, box) is var d && d < ActivePin + 3)
                        problems.Add($"{name}: the {box.Slot} leader passes {d:F0}px from the {other.Slot} circle");
                    if (other.Slot > box.Slot && double.Hypot(pin.X - otherPin.X, pin.Y - otherPin.Y) is var gap
                        && gap < ActivePin + RestingPin + 2)
                        problems.Add($"{name}: the {box.Slot} and {other.Slot} circles are {gap:F0}px apart");
                }
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    private static bool SameSpots(ItemPinSet a, ItemPinSet b) =>
        a.Points.Count == b.Points.Count
        && a.Points.All(kv => b.Points.TryGetValue(kv.Key, out var p) && p == kv.Value);

    private static double DistanceToBox((double X, double Y) p, RailsBox box)
    {
        var dx = Math.Max(Math.Abs(p.X - box.CentreX) - RailsLayout.Tile / 2, 0);
        var dy = Math.Max(Math.Abs(p.Y - box.CentreY) - RailsLayout.Tile / 2, 0);
        return double.Hypot(dx, dy);
    }

    // A leader is "M{edge} {y} H{elbow} L{pinX} {pinY}": a stub out of the box, then a line to the pin.
    private static double DistanceToLeader((double X, double Y) p, RailsBox box)
    {
        var n = Regex.Matches(box.LeaderPath!, @"-?\d+(\.\d+)?")
            .Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToArray();
        var (edge, y, elbow, pinX, pinY) = (n[0], n[1], n[2], n[3], n[4]);
        return Math.Min(DistanceToSegment(p, (edge, y), (elbow, y)), DistanceToSegment(p, (elbow, y), (pinX, pinY)));
    }

    private static double DistanceToSegment((double X, double Y) p, (double X, double Y) a, (double X, double Y) b)
    {
        var (dx, dy) = (b.X - a.X, b.Y - a.Y);
        var length2 = dx * dx + dy * dy;
        var t = length2 == 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / length2, 0, 1);
        return double.Hypot(p.X - a.X - t * dx, p.Y - a.Y - t * dy);
    }

    [Fact]
    public async Task Service_FindsACardsPinsByFactionAndSluggedUnitName()
    {
        var service = new ItemPinService(Client(new StubHandler(Sample)));
        await service.EnsureLoadedAsync();

        var karl = service.GetPins(FactionKey.TheEmpire, "Karl Franz");
        Assert.NotNull(karl);
        Assert.Equal(new CardPoint(97, 350), karl.Points[ArmourySlot.Weapon]);
        var witchHunter = service.GetPins(FactionKey.TheEmpire, "Witch Hunter  General!");
        Assert.NotNull(witchHunter);
        Assert.True(witchHunter.TryGet(ArmourySlot.Arcane, out _));
        Assert.Null(service.GetPins(FactionKey.TheEmpire, "Empire Archers"));
        Assert.Null(service.GetPins(FactionKey.HighElves, "Karl Franz"));
    }

    [Fact]
    public async Task Service_LoadsOnce()
    {
        var handler = new StubHandler(Sample);
        var service = new ItemPinService(Client(handler));

        await service.EnsureLoadedAsync();
        await service.EnsureLoadedAsync();

        Assert.Equal(1, handler.Requests);
        Assert.Equal("/data/item-pins.json", handler.LastPath);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{ "the-empire": { "karl-franz": { "magic_standard": [1, 2] } } }""")]
    [InlineData("not json")]
    public async Task Service_WithAMissingOrMalformedFile_HasNoPins(string? body)
    {
        var service = new ItemPinService(Client(new StubHandler(body)));

        await service.EnsureLoadedAsync();

        Assert.Null(service.GetPins(FactionKey.TheEmpire, "Karl Franz"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not json")]
    public async Task Service_AfterAMissingOrMalformedFile_DoesNotAskAgain(string? body)
    {
        var handler = new StubHandler(body);
        var service = new ItemPinService(Client(handler));

        await service.EnsureLoadedAsync();
        await service.EnsureLoadedAsync();

        Assert.Equal(1, handler.Requests);
    }

    [Theory]
    [InlineData(FlakyHandler.Failure.ServerError)]
    [InlineData(FlakyHandler.Failure.Unreachable)]
    [InlineData(FlakyHandler.Failure.Timeout)]
    public async Task Service_AfterATransientFailure_TriesAgainOnTheNextCall(FlakyHandler.Failure failure)
    {
        var handler = new FlakyHandler(failure, Sample);
        var service = new ItemPinService(Client(handler));

        await service.EnsureLoadedAsync();
        Assert.Null(service.GetPins(FactionKey.TheEmpire, "Karl Franz"));

        await service.EnsureLoadedAsync();
        Assert.Equal(new CardPoint(97, 350), service.GetPins(FactionKey.TheEmpire, "Karl Franz")?.Points[ArmourySlot.Weapon]);

        await service.EnsureLoadedAsync();
        Assert.Equal(2, handler.Requests);
    }

    private static HttpClient Client(HttpMessageHandler handler) =>
        new(handler) { BaseAddress = new Uri("http://localhost/") };

    /// <summary>Serves <c>body</c> for every request, or 404 when it is null, and counts the requests.</summary>
    private sealed class StubHandler(string? body) : HttpMessageHandler
    {
        public int Requests { get; private set; }
        public string? LastPath { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            LastPath = request.RequestUri?.AbsolutePath;
            return Task.FromResult(body is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    /// <summary>Fails the first request the way <c>failure</c> names, then serves <c>body</c>, and counts the requests.</summary>
    public sealed class FlakyHandler(FlakyHandler.Failure failure, string body) : HttpMessageHandler
    {
        /// <summary>How the first request fails: a 503, no connection (no status), or a timeout.</summary>
        public enum Failure { ServerError, Unreachable, Timeout }

        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (++Requests > 1)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });

            return failure switch
            {
                Failure.ServerError => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)),
                Failure.Unreachable => throw new HttpRequestException("No connection could be made."),
                _ => throw new TaskCanceledException("The request timed out."),
            };
        }
    }
}
