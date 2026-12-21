using Warhammer.Models.Domain;

namespace Warhammer.Tests;

public class WeaponRulesTests
{
    // Footnotes as core-rules.json words them, joined as CoreRulesService.FlattenText joins blocks.
    private const string SpearNotes =
        "Model on foot only.\n*Only applies in turns the model is charged to its front, chose either Hold or Stand & Shoot "
        + "as a charge reaction and the model chooses to use Requires Two Hands. Mighty Blow does not apply towards "
        + "Infantry, Swarms and Shrines. **Only applies in the first round of close combat.";

    private const string LanceNotes =
        "Mounted model only.\n*Only applies in turns that the model charges, and only against the unit they charged.";

    [Fact]
    public void Parse_TwoHandWeapons()
    {
        var rules = ParsedWeaponRules.Parse(["Attacks (+1)", "Parry (6+)", "Requires Two Hands"]);
        Assert.Equal(1, rules.ExtraAttacks);
        Assert.Equal(6, rules.Parry);
        Assert.True(rules.RequiresTwoHands);
    }

    [Fact]
    public void Parse_GreatWeapon()
    {
        var rules = ParsedWeaponRules.Parse(["Initiative (-2)", "Mighty Blow (1)", "Requires Two Hands"]);
        Assert.Equal(-2, rules.InitiativeMod);
        Assert.Equal(WeaponCondition.Always, rules.InitiativeModCondition);
        Assert.Equal(1, rules.MightyBlow);
        Assert.Equal(WeaponCondition.Always, rules.MightyBlowCondition);
        Assert.True(rules.RequiresTwoHands);
        Assert.Equal(0, rules.ExtraAttacks);
    }

    [Fact]
    public void Parse_Flail()
    {
        var rules = ParsedWeaponRules.Parse(["Mighty Blow (2)", "Requires Two Hands"]);
        Assert.Equal(2, rules.MightyBlow);
        Assert.Equal(WeaponCondition.Always, rules.MightyBlowCondition);
        Assert.True(rules.RequiresTwoHands);
        Assert.Equal(0, rules.InitiativeMod);
    }

    [Fact]
    public void Parse_Polearm_MarkedInitiativeIsFirstRound()
    {
        var rules = ParsedWeaponRules.Parse(["Initiative (+1)", "Requires Two Hands"],
            new Dictionary<string, int> { ["Initiative (+1)"] = 1 },
            "*Only applies in the first round of close combat.");
        Assert.Equal(1, rules.InitiativeMod);
        Assert.Equal(WeaponCondition.FirstRound, rules.InitiativeModCondition);
        Assert.True(rules.RequiresTwoHands);
        Assert.Null(rules.MightyBlow);
    }

    // The "*" footnote conditions Mighty Blow, the "**" one Initiative: neither answers for the other.
    [Fact]
    public void Parse_Spear_EachMarkedRuleTakesItsOwnFootnote()
    {
        var rules = ParsedWeaponRules.Parse(
            ["Fight in Extra Ranks (1)", "Initiative (+1)", "Mighty Blow (1)", "Requires Two Hands"],
            new Dictionary<string, int> { ["Initiative (+1)"] = 2, ["Mighty Blow (1)"] = 1, ["Requires Two Hands"] = 1 },
            SpearNotes);
        Assert.Equal(1, rules.FightInExtraRanks);
        Assert.Equal(1, rules.InitiativeMod);
        Assert.Equal(WeaponCondition.FirstRound, rules.InitiativeModCondition);
        Assert.Equal(1, rules.MightyBlow);
        Assert.Equal(WeaponCondition.WhenBeingCharged, rules.MightyBlowCondition);
        Assert.True(rules.MightyBlowExcludesLightTargets);
        Assert.True(rules.RequiresTwoHands);
    }

    [Theory]
    [InlineData("Initiative (+1)", "Mighty Blow (1)", 1, 1)]
    [InlineData("Initiative (+2)", "Mighty Blow (2)", 2, 2)]
    public void Parse_Lances_BiteOnlyWhenCharging(string initiative, string mightyBlow, int initMod, int mb)
    {
        var rules = ParsedWeaponRules.Parse([initiative, mightyBlow],
            new Dictionary<string, int> { [initiative] = 1, [mightyBlow] = 1 }, LanceNotes);
        Assert.Equal(initMod, rules.InitiativeMod);
        Assert.Equal(WeaponCondition.WhenCharging, rules.InitiativeModCondition);
        Assert.Equal(mb, rules.MightyBlow);
        Assert.Equal(WeaponCondition.WhenCharging, rules.MightyBlowCondition);
        Assert.False(rules.MightyBlowExcludesLightTargets);
    }

    // A literal search for "model charges" would miss the wrap and fail loudly instead.
    [Fact]
    public void Parse_AFootnoteWrappedMidPhrase_StillGivesWhenCharging()
    {
        var rules = ParsedWeaponRules.Parse(["Initiative (+2)", "Mighty Blow (2)"],
            new Dictionary<string, int> { ["Initiative (+2)"] = 1, ["Mighty Blow (2)"] = 1 },
            "Mounted model only.\n*Only applies in turns that the\nmodel charges, and only against the unit they charged.");
        Assert.Equal(WeaponCondition.WhenCharging, rules.InitiativeModCondition);
        Assert.Equal(WeaponCondition.WhenCharging, rules.MightyBlowCondition);
    }

    // No asterisks, no footnote: the notes' conditions belong to other rules.
    [Fact]
    public void Parse_AnUnmarkedModifier_IsAlwaysWhateverTheNotesSay()
    {
        var rules = ParsedWeaponRules.Parse(["Initiative (+1)", "Mighty Blow (1)"], null,
            "*Only applies in turns that the model charges. **Only applies in the first round of close combat.");
        Assert.Equal(WeaponCondition.Always, rules.InitiativeModCondition);
        Assert.Equal(WeaponCondition.Always, rules.MightyBlowCondition);
    }

    [Fact]
    public void Parse_AUnicodeMinus_IsAMinus()
    {
        Assert.Equal(-2, ParsedWeaponRules.Parse(["Initiative (−2)"]).InitiativeMod);
    }

    [Fact]
    public void Parse_NoRules_IsTheDefaultRecord()
    {
        Assert.Equal(new ParsedWeaponRules(), ParsedWeaponRules.Parse([]));
        Assert.Equal(new ParsedWeaponRules(), ParsedWeaponRules.Parse([], null, null));
    }

    // ─── A marked rule never goes silently unconditional ────────────

    [Fact]
    public void Parse_AMarkedRuleWithNoFootnoteOfItsCount_Throws()
    {
        var ex = Assert.Throws<FormatException>(() => ParsedWeaponRules.Parse(["Initiative (+1)"],
            new Dictionary<string, int> { ["Initiative (+1)"] = 2 },
            "*Only applies in the first round of close combat."));
        Assert.Contains("Initiative (+1)", ex.Message);
    }

    [Fact]
    public void Parse_AMarkedRuleWhoseFootnoteStatesNoKnownCondition_Throws()
    {
        var ex = Assert.Throws<FormatException>(() => ParsedWeaponRules.Parse(["Mighty Blow (1)"],
            new Dictionary<string, int> { ["Mighty Blow (1)"] = 1 },
            "*Only applies against Monsters."));
        Assert.Contains("Mighty Blow (1)", ex.Message);
    }

    [Fact]
    public void Parse_AFootnoteStatingTwoConditions_Throws()
    {
        var ex = Assert.Throws<FormatException>(() => ParsedWeaponRules.Parse(["Mighty Blow (1)"],
            new Dictionary<string, int> { ["Mighty Blow (1)"] = 1 },
            "*Only applies in turns that the model charges, in the first round of close combat."));
        Assert.Contains("Mighty Blow (1)", ex.Message);
    }

    // These have no condition of their own to hold one.
    [Theory]
    [InlineData("Attacks (+1)")]
    [InlineData("Fight in Extra Ranks (1)")]
    [InlineData("Parry (6+)")]
    public void Parse_AMarkedRuleThatTakesNoCondition_Throws(string rule)
    {
        var ex = Assert.Throws<FormatException>(() => ParsedWeaponRules.Parse([rule],
            new Dictionary<string, int> { [rule] = 1 },
            "*Only applies in the first round of close combat."));
        Assert.Contains(rule, ex.Message);
    }

    // Marks are looked up by the exact entry, so a near miss would leave its rule unmarked.
    [Theory]
    [InlineData("initiative (+1)")]
    [InlineData("Initiative (+1) ")]
    public void Parse_AMarkThatNamesNoEntry_Throws(string key)
    {
        var ex = Assert.Throws<FormatException>(() => ParsedWeaponRules.Parse(["Initiative (+1)"],
            new Dictionary<string, int> { [key] = 1 },
            "*Only applies in the first round of close combat."));
        Assert.Contains(key, ex.Message);
    }

    // ─── Reads ──────────────────────────────────────────────────────

    [Theory]
    [InlineData("Attacks (+1)")]
    [InlineData("Initiative (+1)")]
    [InlineData("Initiative (-2)")]
    [InlineData("Initiative (−2)")]
    [InlineData("Mighty Blow (1)")]
    [InlineData("Fight in Extra Ranks (3)")]
    [InlineData("Parry (6+)")]
    [InlineData("Requires Two Hands")]
    [InlineData(" requires two hands ")]
    public void Reads_IsTrueForTheSixForms(string rule)
    {
        Assert.True(ParsedWeaponRules.Reads(rule));
    }

    [Theory]
    [InlineData("+1 Initiative")]
    [InlineData("+1 Attack")]
    [InlineData("Strength (+1)")]
    [InlineData("Movement (-1)")]
    [InlineData("Armour Bane (1)")]
    public void Reads_IsFalseForAnyOtherRule(string rule)
    {
        Assert.False(ParsedWeaponRules.Reads(rule));
    }
}
