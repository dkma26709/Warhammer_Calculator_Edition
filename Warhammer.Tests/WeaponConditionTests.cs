using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Services;

namespace Warhammer.Tests;

/// <summary>
/// Weapon modifiers that WAR gates on a condition. A rule's marks tie it to the footnote with as
/// many asterisks, which states the condition, and footnote prose can arrive wrapped mid-phrase.
/// The first group feeds <see cref="ParsedWeaponRules.Parse"/> WAR's footnotes wrapped as a page
/// column wraps them; the later theories assert against the shipped table, every rule of which
/// must be one the parser reads.
/// </summary>
public class WeaponConditionTests
{

    // ─── Wrapped footnote prose ────────────────────────────────────

    [Fact]
    public void FirstRoundConditionSurvivesALineBreakMidPhrase()
    {
        // WAR's polearm, wrapped inside the phrase the parser looks for.
        var rules = ParsedWeaponRules.Parse(["Initiative (+1)", "Requires Two Hands"],
            new Dictionary<string, int> { ["Initiative (+1)"] = 1 },
            "*Only applies in the first round of\nclose combat.");

        Assert.Equal(WeaponCondition.FirstRound, rules.InitiativeModCondition);
    }

    [Fact]
    public void TwoWrappedFootnotesDoNotCrossContaminate()
    {
        // WAR's pike: Initiative (+2)** holds in the first round, Mighty Blow (1)* when charged to its front.
        var rules = ParsedWeaponRules.Parse(
            ["Fight in Extra Ranks (3)", "Initiative (+2)", "Mighty Blow (1)", "Requires Two Hands"],
            new Dictionary<string, int> { ["Initiative (+2)"] = 2, ["Mighty Blow (1)"] = 1 },
            "Model on foot only.\n*Only applies in turns the model is charged to its\nfront and chose either Hold or Stand & Shoot as a\n"
            + "charge reaction. Mighty Blow does not apply\ntowards Infantry, Swarms and Shrines. **Only\napplies in the first round of close combat.");

        Assert.Equal(2, rules.InitiativeMod);
        Assert.Equal(WeaponCondition.FirstRound, rules.InitiativeModCondition);
        Assert.Equal(WeaponCondition.WhenBeingCharged, rules.MightyBlowCondition);
        Assert.True(rules.MightyBlowExcludesLightTargets);
    }

    // ─── Holds() ───────────────────────────────────────────────────

    [Theory]
    [InlineData(WeaponCondition.Always, false, false, 3, true)]
    [InlineData(WeaponCondition.WhenCharging, true, false, 1, true)]
    [InlineData(WeaponCondition.WhenCharging, false, true, 1, false)]
    [InlineData(WeaponCondition.WhenBeingCharged, false, true, 1, true)]
    [InlineData(WeaponCondition.WhenBeingCharged, true, false, 1, false)]
    [InlineData(WeaponCondition.FirstRound, false, false, 1, true)]
    [InlineData(WeaponCondition.FirstRound, false, false, 2, false)]
    public void HoldsMatchesTheCondition(
        WeaponCondition condition, bool charging, bool beingCharged, int round, bool expected)
    {
        Assert.Equal(expected, ParsedWeaponRules.Holds(condition, charging, beingCharged, round));
    }

    // ─── The shipped weapon tables ─────────────────────────────────

    [Theory]
    [InlineData(GameSystems.War)]
    public void LancesOnlyBiteOnTheChargeInEverySystem(string systemKey)
    {
        var repo = TestHelpers.RepoFor(systemKey);

        foreach (var key in new[] { CloseCombatWeaponKey.LightLance, CloseCombatWeaponKey.HeavyLance })
        {
            var lance = repo.GetWeapon(key);
            Assert.NotNull(lance);
            Assert.Equal(WeaponCondition.WhenCharging, lance.Rules.MightyBlowCondition);
            Assert.Equal(WeaponCondition.WhenCharging, lance.Rules.InitiativeModCondition);
            Assert.True(lance.Rules.MightyBlow > 0, $"{key} should carry a Mighty Blow value");
            Assert.True(lance.Rules.InitiativeMod > 0, $"{key} should carry an Initiative bonus");
        }
    }

    [Theory]
    [InlineData(GameSystems.War)]
    public void GreatWeaponsAndPolearmsCarryTheirStrengthBonus(string systemKey)
    {
        // The Strength column reads "As user +1", written {"user": 1}. Reading only the "As
        // user" would leave the weapon a point of Strength short.
        var repo = TestHelpers.RepoFor(systemKey);

        foreach (var key in new[] { CloseCombatWeaponKey.GreatWeapon, CloseCombatWeaponKey.Polearm })
        {
            var weapon = repo.GetWeapon(key);
            Assert.NotNull(weapon);
            Assert.Equal(5, weapon.Strength.Resolve(4));
        }
    }

    [Theory]
    [InlineData(GameSystems.War)]
    public void GreatWeaponsStrikeLast(string systemKey)
    {
        var greatWeapon = TestHelpers.RepoFor(systemKey).GetWeapon(CloseCombatWeaponKey.GreatWeapon);

        Assert.NotNull(greatWeapon);
        Assert.Equal(-2, greatWeapon.Rules.InitiativeMod);
        Assert.Equal(3, greatWeapon.Rules.ApplyToInitiative(5, isCharging: false, isBeingCharged: false, combatRound: 1));
    }

    [Fact]
    public void EveryCloseCombatWeaponRule_IsOneTheParserReads()
    {
        // Parse skips a rule it does not know, so a new "Strength (+1)" would be dropped silently.
        var unread = TestHelpers.CoreData.Weapons!.CloseCombat.Items
            .SelectMany(w => w.SpecialRules
                .Where(rule => !ParsedWeaponRules.Reads(rule))
                .Select(rule => $"{w.Name}: {rule}"));

        Assert.Empty(unread);
    }
}
