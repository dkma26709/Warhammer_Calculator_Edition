using Warhammer.Models.Domain;

namespace Warhammer.Tests;

/// <summary>
/// Ward saves combine rather than one masking the other: they "may be combined with other Ward
/// saves as normal", but "no model may have a Ward save better than 4+ by combining multiple Ward
/// saves regardless of source" (2.32 p38; 3.11 p38 says the same of invulnerable saves, which is
/// what v3 calls them). The engine used to take the best single ward and never combine, so a
/// Tzeentch daemon with Daemonic's 5+ and its mark's 6+ saved on 5+ where the books give 4+.
/// </summary>
public class WardSaveCombiningTests
{
    private static int? Combine(params int[] wards) =>
        wards.Aggregate((ParsedSpecialRules?)null, (acc, w) =>
                (acc ?? new ParsedSpecialRules()).Merge(new ParsedSpecialRules { WardSave = w }))!
            .WardSave;

    [Fact]
    public void TwoSixesMakeAFive()
    {
        Assert.Equal(5, Combine(6, 6));
    }

    [Fact]
    public void TwoFivesAreCappedAtFour()
    {
        // 2 + 2 points would be a 3+; combining cannot beat 4+.
        Assert.Equal(4, Combine(5, 5));
    }

    /// <summary>The books' own worked example.</summary>
    [Fact]
    public void TwoSixesAndAFiveMakeAFour()
    {
        Assert.Equal(4, Combine(6, 6, 5));
    }

    [Fact]
    public void ManySixesStillCapAtFour()
    {
        Assert.Equal(4, Combine(6, 6, 6));
        Assert.Equal(4, Combine(6, 6, 6, 6, 6));
    }

    /// <summary>
    /// "Note that this does not stop single Ward saves from being used, such as a model having a
    /// listed 2+ or 3+ Ward save; the above limitation only applies to combining Ward saves."
    /// </summary>
    [Fact]
    public void ASingleWardKeepsItsListedValue()
    {
        Assert.Equal(2, Combine(2));
        Assert.Equal(3, Combine(3));
    }

    /// <summary>
    /// The player "may choose which Ward saves are used in any given situation", so a good listed
    /// ward is never made worse by acquiring a poor one.
    /// </summary>
    [Theory]
    [InlineData(2, 6, 2)]
    [InlineData(3, 6, 3)]
    [InlineData(2, 5, 2)]
    [InlineData(4, 6, 4)]
    public void AddingAPoorWardNeverWorsensAGoodOne(int listed, int extra, int expected)
    {
        Assert.Equal(expected, Combine(listed, extra));
        Assert.Equal(expected, Combine(extra, listed));
    }

    [Fact]
    public void OneSourceOnEitherSideIsKept()
    {
        Assert.Equal(6, new ParsedSpecialRules { WardSave = 6 }
            .Merge(new ParsedSpecialRules()).WardSave);
        Assert.Equal(6, new ParsedSpecialRules()
            .Merge(new ParsedSpecialRules { WardSave = 6 }).WardSave);
        Assert.Null(new ParsedSpecialRules().Merge(new ParsedSpecialRules()).WardSave);
    }

    /// <summary>
    /// A rule list carrying two ward sources combines them. Daemonic grants 5+ and the Mark of
    /// Tzeentch 6+, and Warriors of Chaos units routinely carry both.
    /// </summary>
    [Fact]
    public void TwoWardSourcesInOneRuleListCombine()
    {
        Assert.Equal(4, ParsedSpecialRules.Parse("Daemonic, Daemon of Tzeentch").WardSave);
        Assert.Equal(5, ParsedSpecialRules.Parse("Mark of Tzeentch, Blessing of the Lady").MagicalWard);
    }

    // REGENERATION "is cumulative with other sources of Regeneration": a 5+ and a 6+ make a 4+.
    [Fact]
    public void RegenerationSourcesCombine()
    {
        var merged = new ParsedSpecialRules { Regeneration = 5 }
            .Merge(new ParsedSpecialRules { Regeneration = 6 });

        Assert.Equal(4, merged.Regeneration);
    }

    // PARRY and DODGE are each "cumulative with other sources" of their kind: a 5+ and a 6+ make a 4+, a 6+ and a 6+ a 5+.
    [Fact]
    public void ParryAndDodgeSourcesCombine()
    {
        var merged = new ParsedSpecialRules { Parry = 6, Dodge = 5 }
            .Merge(new ParsedSpecialRules { Parry = 5, Dodge = 6 });

        Assert.Equal(4, merged.Parry);
        Assert.Equal(4, merged.Dodge);

        var sixes = new ParsedSpecialRules { Parry = 6, Dodge = 6 }
            .Merge(new ParsedSpecialRules { Parry = 6, Dodge = 6 });

        Assert.Equal(5, sixes.Parry);
        Assert.Equal(5, sixes.Dodge);
    }

    // Combining sources of one kind never beats 4+, and a single better one stands: 5+ and 5+ make 4+, 4+ and 6+ stay 4+, 3+ and 6+ stay 3+.
    [Theory]
    [InlineData(5, 5, 4)]
    [InlineData(4, 6, 4)]
    [InlineData(3, 6, 3)]
    public void SourcesOfOneKind_CombineNoBetterThanFour(int first, int second, int expected)
    {
        var merged = new ParsedSpecialRules { Regeneration = first, Parry = first, Dodge = first }
            .Merge(new ParsedSpecialRules { Regeneration = second, Parry = second, Dodge = second });

        Assert.Equal(expected, merged.Regeneration);
        Assert.Equal(expected, merged.Parry);
        Assert.Equal(expected, merged.Dodge);
    }

    // A second Parry, Regeneration or Dodge in one rule list combines with the first, as a second ward does; the defaults stay 4+ and 6+.
    [Theory]
    [InlineData("Parry (6+), Parry (6+)", null, 5, null)]
    [InlineData("Parry (3+), Parry (6+)", null, 3, null)]
    [InlineData("Regeneration (5+), Regeneration (6+)", 4, null, null)]
    [InlineData("Regeneration, Regeneration (6+)", 4, null, null)]
    [InlineData("Dodge (6+), Dodge (6+)", null, null, 5)]
    [InlineData("Dodge, Dodge (5+)", null, null, 4)]
    public void ASecondSourceInOneRuleList_Combines(string rules, int? regeneration, int? parry, int? dodge)
    {
        var parsed = ParsedSpecialRules.Parse(rules);

        Assert.Equal((regeneration, parry, dodge), (parsed.Regeneration, parsed.Parry, parsed.Dodge));
    }

    // PARRY "is cumulative with other sources of Parry": the model's own 6+ and its shield's 6+ make a 5+.
    [Fact]
    public void AModelsOwnParryAndItsShieldsCombine()
    {
        UnitConfiguration Spearmen(string? rules) =>
            new(TestHelpers.MakeUnit(name: "Spearmen", equipment: "Hand weapon, Shields", specialRules: rules));
        var weapon = TestHelpers.Repo.GetWeapon(Spearmen(null).SelectedWeapon);

        Assert.Equal(6, Spearmen(null).BaseParry(weapon));
        Assert.Equal(5, Spearmen("Parry (6+)").BaseParry(weapon));
    }

    // ─── Invulnerable saves of different kinds (#101) ───────────────

    // INVULNERABLE SAVES of any kind combine, never better than 4+ by combining; a single 2+ or 3+ stands. 7 is no save.
    [Theory]
    [InlineData(6, 5, 4)]   // Magical Ward (6+) and Forest Spirit (5+)
    [InlineData(6, 6, 5)]   // Parry (6+) and Dodge (6+)
    [InlineData(5, 6, 4)]   // Regeneration (5+) and Magical Ward (6+)
    [InlineData(3, 5, 3)]   // Ethereal (3+) and Parry (5+): the single save
    [InlineData(2, 6, 2)]
    [InlineData(7, 5, 5)]   // no save and a 5+
    [InlineData(7, 7, 7)]   // none
    public void InvulnerableSaves_OfTwoKinds_Combine(int a, int b, int expected)
    {
        Assert.Equal(expected, InvulnerableSave.Combine(a, b));
        Assert.Equal(expected, InvulnerableSave.Combine(b, a));
    }

    // The rulebook's own example, two 6+ saves and a 5+, and folding stays exact over three and four saves.
    [Theory]
    [InlineData(6, 6, 5, 7, 4)]
    [InlineData(5, 6, 6, 7, 4)]
    [InlineData(6, 6, 7, 7, 5)]
    [InlineData(6, 6, 6, 7, 4)]
    [InlineData(7, 7, 7, 7, 7)]
    [InlineData(6, 6, 6, 3, 3)]
    public void InvulnerableSaves_OfSeveralKinds_Combine(int a, int b, int c, int d, int expected)
    {
        Assert.Equal(expected, InvulnerableSave.Combine(a, b, c, d));
        Assert.Equal(expected, InvulnerableSave.Combine(d, c, b, a));
        if (d == 7) Assert.Equal(expected, InvulnerableSave.Combine(a, b, c));
    }

    // A model's wards combine by the same arithmetic as saves of different kinds.
    [Fact]
    public void WardsCombine_AsInvulnerableSavesDo()
    {
        Assert.Equal(InvulnerableSave.Combine(6, 5), ParsedSpecialRules.Parse("Forest Spirit, Magical Ward (6+)").MagicalWard);
    }
}
