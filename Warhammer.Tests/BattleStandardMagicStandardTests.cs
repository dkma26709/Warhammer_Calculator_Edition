using Warhammer.Models.Domain;
using Warhammer.Models.Enums;

namespace Warhammer.Tests;

/// <summary>
/// WAR prints on each eligible character that its Battle Standard Bearer may also carry a magic
/// standard (or "magic banner") with no points limit, in addition to any other magic items. These
/// cover reading that note, and only in WAR.
/// </summary>
public class BattleStandardMagicStandardTests
{
    private const string WarNote =
        "The Battle Standard Bearer can have a Magic Standard with no points limit in addition to any other Magic Items they might have.";

    // The Slann's note says "magic banner" and adds its Disciplines of the Old Ones.
    private const string SlannNote =
        "Battle Standard: The Battle Standard Bearer can have a magic banner with no points limit in addition to any other magic items and/or Disciplines of the Old Ones they might have. A Slann carrying the Battle Standard may still be the Army General.";

    // wap-v3 prints the sentence as a bullet, broken across a line.
    private const string WapV3Note =
        "• The Battle Standard Bearer can have a Magic Standard with no points limit in addition to any other Magic\nItems they might have.\nCHARACTERS";

    // Bloodmaster and Crypt Ghast: other items capped at 25 points.
    private const string CappedNote =
        "A Battle Standard Bearer can have a magic banner with no points limit. However, a model carrying a magic standard can only carry other magic items up to a total of 25 points.";

    [Fact]
    public void War_WithTheNote_IsTrue()
    {
        Assert.True(Unit.ResolveBattleStandardMagicStandard(GameSystems.War, WarNote));
        Assert.True(Unit.ResolveBattleStandardMagicStandard(GameSystems.War, WarNote.ToUpperInvariant()));
        Assert.True(Unit.ResolveBattleStandardMagicStandard(GameSystems.War, WapV3Note));
    }

    [Fact]
    public void War_WithTheSlannsMagicBannerNote_IsTrue()
    {
        Assert.True(Unit.ResolveBattleStandardMagicStandard(GameSystems.War, SlannNote));
    }

    [Fact]
    public void WapV3_WithTheSameSentence_IsFalse()
    {
        Assert.False(Unit.ResolveBattleStandardMagicStandard(GameSystems.WapV3, WapV3Note));
        Assert.False(Unit.ResolveBattleStandardMagicStandard(GameSystems.WapV3, WarNote));
        Assert.False(Unit.ResolveBattleStandardMagicStandard(GameSystems.WapV2, WarNote));
    }

    [Fact]
    public void War_WithTheTwentyFivePointNote_IsFalse()
    {
        Assert.False(Unit.ResolveBattleStandardMagicStandard(GameSystems.War, CappedNote));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void War_WithNoNote_IsFalse(string? notes)
    {
        Assert.False(Unit.ResolveBattleStandardMagicStandard(GameSystems.War, notes));
    }

    // ─── Shipped data ────────────────────────────────────────────

    private static async Task<List<Unit>> UnitsOf(string system)
    {
        var repo = TestHelpers.CreateRepository(system);
        var units = new List<Unit>();
        foreach (var faction in repo.AllFactions)
            units.AddRange(await repo.GetUnitsAsync(faction));
        return units;
    }

    [Fact]
    public async Task War_EveryBsbCharacter_HasTheFlag_SaveThoseWhoseNoteSaysOtherwise()
    {
        var eligible = (await UnitsOf(GameSystems.War))
            .Where(u => u.Options.Any(o => o.IsType(OptionType.BattleStandard)))
            .ToList();

        var unflagged = eligible
            .Where(u => !u.BattleStandardMagicStandard)
            .Select(u => $"{u.Faction.ToJsonKey()}/{u.Name}")
            .Order(StringComparer.Ordinal)
            .ToList();

        // Bloodmaster and Crypt Ghast print the 25-point wording; the Dwarf Thane prints no note.
        Assert.Equal(
            ["daemons-of-chaos/BLOODMASTER", "dwarfs/Thane", "vampire-counts/CRYPT GHAST"],
            unflagged);
        Assert.Equal(32, eligible.Count(u => u.BattleStandardMagicStandard));
    }

    [Fact]
    public async Task WapV3_NoUnitHasTheFlag()
    {
        var units = await UnitsOf(GameSystems.WapV3);

        Assert.Contains(units, u => u.RawEntry.Notes?.Contains("no points limit in addition") == true);
        Assert.DoesNotContain(units, u => u.BattleStandardMagicStandard);
    }
}
