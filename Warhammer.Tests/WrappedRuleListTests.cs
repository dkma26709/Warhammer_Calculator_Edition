using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Services;

namespace Warhammer.Tests;

/// <summary>
/// The army books wrap a unit's comma-separated SPECIAL RULES list at the column edge, and
/// extract_pdf.py used to keep only the first line — everything after it was filed under
/// specialRuleDescriptions, so the tail never reached the parser. 135 wap-v2 and 161 wap-v3 rule
/// lists were affected. WAR's lists are exported rather than extracted, so the guard below is
/// what remains: no list may end mid-list.
/// </summary>
public class WrappedRuleListTests
{
    /// <summary>
    /// A rule list ending in a comma means its tail never made it into the field. The export
    /// drops the trailing comma three army books print (Flesh Hounds among them, Daemons of Chaos
    /// p32), so WAR needs no exception.
    /// </summary>
    private static readonly Dictionary<string, string[]> TailLostInExtraction = new()
    {
        [GameSystems.War] = [],
    };

    /// <summary>
    /// No unit's rule list should end mid-list beyond the known-lost cases above. This guards
    /// every faction at once rather than only named units.
    /// </summary>
    [Theory]
    [InlineData(GameSystems.War)]
    public async Task NoUnitsRuleListEndsMidList(string system)
    {
        var repo = TestHelpers.RepoFor(system);
        var stranded = new List<string>();

        foreach (var faction in repo.AllFactions)
        {
            var units = await repo.GetUnitsAsync(faction);

            foreach (var unit in units)
            {
                var raw = unit.RawEntry?.SpecialRules;
                if (!string.IsNullOrWhiteSpace(raw) && raw.TrimEnd().EndsWith(','))
                    stranded.Add($"{faction}/{unit.Name}");
            }
        }

        Assert.Equal(TailLostInExtraction[system].OrderBy(s => s), stranded.OrderBy(s => s));
    }
}
