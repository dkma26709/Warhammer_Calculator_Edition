using Warhammer.Models.Domain;
using Warhammer.Models.Enums;

namespace Warhammer.Services;

/// <summary>
/// Looks up where each magic item sits on a unit card, from the hand-kept
/// <c>wwwroot/data/item-pins.json</c>; a card missing from it simply has no pins.
/// </summary>
public sealed class ItemPinService
{
    private readonly HttpClient _http;
    private IReadOnlyDictionary<string, IReadOnlyDictionary<string, ItemPinSet>> _pinsByFaction =
        new Dictionary<string, IReadOnlyDictionary<string, ItemPinSet>>();
    private bool _loaded;

    public ItemPinService(HttpClient http) => _http = http;

    /// <summary>Load <c>/data/item-pins.json</c>. Safe to call repeatedly.</summary>
    public async Task EnsureLoadedAsync()
    {
        if (_loaded) return;
        try
        {
            _pinsByFaction = ItemPins.Parse(await _http.GetStringAsync("data/item-pins.json"));
        }
        catch
        {
            // File missing or malformed — behave as "no card has pins".
        }
        _loaded = true;
    }

    /// <summary>The pins on this faction + unit name's card, keyed like its portrait; null when it has none.</summary>
    public ItemPinSet? GetPins(FactionKey faction, string unitName) =>
        _pinsByFaction.TryGetValue(faction.ToJsonKey(), out var cards)
        && cards.TryGetValue(PortraitService.Slugify(unitName), out var pins)
            ? pins
            : null;
}
