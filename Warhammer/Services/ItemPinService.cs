using System.Net;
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

    /// <summary>Load <c>/data/item-pins.json</c>; a fetch that fails other than by 404 is tried again on the next call.</summary>
    public async Task EnsureLoadedAsync()
    {
        if (_loaded) return;

        string json;
        try
        {
            json = await _http.GetStringAsync("data/item-pins.json");
        }
        catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            // No file — behave as "no card has pins" for the session.
            _loaded = true;
            return;
        }
        catch
        {
            // Offline, a server error or a timeout — not cached, so the next call tries again.
            return;
        }

        try
        {
            _pinsByFaction = ItemPins.Parse(json);
        }
        catch
        {
            // Malformed — a broken file stays broken, so behave as "no card has pins".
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
