using System.Text.Json;
using System.Text.Json.Nodes;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Services;

namespace Warhammer.Tests;

/// <summary>
/// The composition limits WAR's core-rules.json holds, as the repository resolves them: whole
/// percentages become fractions, and the Duplicate Choices chart comes from its formulas.
/// </summary>
public class WarCompositionTests
{
    private static Task<CompositionRules> WarRules() =>
        TestHelpers.RepoFor(GameSystems.War).GetCompositionRulesAsync();

    [Fact]
    public async Task Percentages_AreTheRulebooks_AsFractions()
    {
        var rules = await WarRules();

        Assert.Equal(0.35, rules.CharactersCombinedMaxPercent);
        Assert.Equal(0.25, rules.CoreMinPercent);
        Assert.Equal(0.50, rules.SpecialMaxPercent);
        Assert.Equal(0.25, rules.RareMaxPercent);
        Assert.Equal(0.25, rules.SingleUnitMaxPercent);
        // One Characters section: no Lords or Heroes caps.
        Assert.Null(rules.LordsMaxPercent);
        Assert.Null(rules.HeroesMaxPercent);
    }

    /// <summary>The hand-built constant the validator tests use must not drift from the data.</summary>
    [Fact]
    public async Task TestConstant_MatchesTheShippedData()
    {
        Assert.Equal(TestCompositionRules.War, await WarRules());
    }

    /// <summary>
    /// WAR's chart: Special is one more than the bands of 1000 points, Rare one fewer but at
    /// least one — the figures the builder had hard-coded before the chart became data.
    /// </summary>
    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(500, 1, 1)]
    [InlineData(999, 1, 1)]
    [InlineData(1000, 2, 1)]
    [InlineData(1999, 2, 1)]
    [InlineData(2000, 3, 1)]
    [InlineData(2500, 3, 1)]
    [InlineData(2999, 3, 1)]
    [InlineData(3000, 4, 2)]
    [InlineData(3999, 4, 2)]
    [InlineData(4000, 5, 3)]
    [InlineData(4500, 5, 3)]
    [InlineData(4999, 5, 3)]
    [InlineData(5000, 6, 4)]
    [InlineData(6000, 7, 5)]
    [InlineData(10_000, 11, 9)]
    public async Task DuplicateLimits_FollowTheChart(int points, int expectedSpecial, int expectedRare)
    {
        var (special, rare) = (await WarRules()).DuplicateLimits(points);

        Assert.Equal(expectedSpecial, special);
        Assert.Equal(expectedRare, rare);
    }

    [Fact]
    public async Task Resolve_TakesItsDuplicateLimitsFromTheChart()
    {
        var limits = (await WarRules()).Resolve(new CompositionOverrides(), 3000);

        Assert.Equal(4, limits.SpecialDuplicateLimit);
        Assert.Equal(2, limits.RareDuplicateLimit);
    }

    [Theory]
    [InlineData("core", "min", "composition.core.min")]
    [InlineData("characters", "max", "composition.characters.max")]
    [InlineData("special", "max", "composition.special.max")]
    [InlineData("rare", "max", "composition.rare.max")]
    [InlineData("cost-limit", "max", "composition.cost-limit.max")]
    public async Task AMissingLimit_FailsLoudly(string category, string key, string named)
    {
        var repo = CoreRulesEdits.Repository(root =>
            root["composition"]![category]!.AsObject().Remove(key));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(repo.GetCompositionRulesAsync);

        Assert.Contains("core-rules.json", error.Message);
        Assert.Contains(GameSystems.War, error.Message);
        Assert.Contains(named, error.Message);
    }

    [Fact]
    public async Task AMissingDuplicatesColumn_FailsLoudly()
    {
        var repo = CoreRulesEdits.Repository(root =>
            root["composition"]!["duplicates"]!.AsObject().Remove("rare"));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(repo.GetCompositionRulesAsync);

        Assert.Contains("core-rules.json", error.Message);
        Assert.Contains("composition.duplicates.rare", error.Message);
    }
}

/// <summary>A repository over the shipped WAR data with core-rules.json edited on the way in.</summary>
internal static class CoreRulesEdits
{
    /// <summary>An unloaded repository: its load fails where the edit breaks the file.</summary>
    public static GameDataRepository Repository(Action<JsonNode> edit)
    {
        var wwwroot = Path.Combine(TestHelpers.FindProjectRoot(), "wwwroot");
        var http = new HttpClient(new EditingHandler(wwwroot, edit)) { BaseAddress = new Uri("http://localhost/") };
        var system = new GameSystemService();
        system.Initialize(GameSystems.War);
        return new GameDataRepository(
            new CoreRulesService(http, system), new FactionDataService(http, system), system);
    }

    private sealed class EditingHandler(string baseDir, Action<JsonNode> edit) : FileBasedHttpHandler(baseDir)
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await base.SendAsync(request, cancellationToken);
            if (!request.RequestUri!.AbsolutePath.EndsWith("/core-rules.json"))
                return response;

            var root = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken))!;
            edit(root);
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(root.ToJsonString(), System.Text.Encoding.UTF8, "application/json"),
            };
        }
    }
}

/// <summary>The single-unit cap, a single Characters section, and per-list overrides.</summary>
public class CompositionValidationTests
{
    private static readonly ArmyListValidator Validator = new();

    private static UnitConfiguration Entry(string name, UnitCategory category, double points, int count = 1)
    {
        var unit = TestHelpers.MakeUnit(name: name, points: points);
        unit = unit with
        {
            Category = category,
            RawEntry = unit.RawEntry with { Category = category.ToJsonKey() },
        };
        return new UnitConfiguration(unit) { ModelCount = count };
    }

    private static ArmyList List(int target, params UnitConfiguration[] units) => new()
    {
        Faction = FactionKey.Dwarfs,
        PointsTarget = target,
        Units = units.ToList(),
    };

    private static List<string> Codes(ArmyList list, CompositionRules rules) =>
        Validator.Validate(list, rules).Select(i => i.Code).ToList();

    private static LimitOverride Pct(double value) => new() { Value = value, Unit = LimitUnit.Percent };
    private static LimitOverride Pts(double value) => new() { Value = value, Unit = LimitUnit.Points };

    // ─── Single-unit cap ────────────────────────────────────────────

    [Fact]
    public void SingleUnit_OverQuarterOfTarget_IsAnError()
    {
        var lord = Entry("Overpriced Lord", UnitCategory.Lords, 501);
        lord.Loadout.IsGeneral = true;
        var list = List(2000, lord, Entry("Warriors", UnitCategory.Core, 500));

        Assert.Contains("SINGLE_UNIT_OVER_CAP", Codes(list, TestCompositionRules.WithLordsAndHeroes));
    }

    [Fact]
    public void SingleUnit_ExactlyAtTheCap_IsAllowed()
    {
        var lord = Entry("Lord", UnitCategory.Lords, 500);
        lord.Loadout.IsGeneral = true;
        var list = List(2000, lord, Entry("Warriors", UnitCategory.Core, 500));

        Assert.DoesNotContain("SINGLE_UNIT_OVER_CAP", Codes(list, TestCompositionRules.WithLordsAndHeroes));
    }

    [Fact]
    public void SingleUnit_CapNamesTheOffendingUnit()
    {
        var lord = Entry("Overpriced Lord", UnitCategory.Lords, 600);
        lord.Loadout.IsGeneral = true;
        var list = List(2000, lord, Entry("Warriors", UnitCategory.Core, 500));

        var issue = Validator.Validate(list, TestCompositionRules.WithLordsAndHeroes)
            .Single(i => i.Code == "SINGLE_UNIT_OVER_CAP");

        Assert.Same(lord, issue.RelatedUnit);
        Assert.Contains("Overpriced Lord", issue.Message);
    }

    [Fact]
    public void TwoCharactersEachUnderTheCap_DoNotTripIt()
    {
        // 400 + 400 = 800, over the 700 combined cap but neither is over 500 alone.
        var lord = Entry("Lord", UnitCategory.Lords, 400);
        lord.Loadout.IsGeneral = true;
        var list = List(2000, lord, Entry("Thane", UnitCategory.Heroes, 400),
            Entry("Warriors", UnitCategory.Core, 500));

        var codes = Codes(list, TestCompositionRules.WithLordsAndHeroes);

        Assert.DoesNotContain("SINGLE_UNIT_OVER_CAP", codes);
        Assert.Contains("CHARACTERS_OVER_CAP", codes);
    }

    [Fact]
    public void SingleUnit_CapAppliesToTheCharactersCategory()
    {
        var character = Entry("Verminlord", UnitCategory.Characters, 600);
        character.Loadout.IsGeneral = true;
        var list = List(2000, character, Entry("Clanrats", UnitCategory.Core, 500));

        Assert.Contains("SINGLE_UNIT_OVER_CAP", Codes(list, TestCompositionRules.War));
    }

    [Fact]
    public void SingleUnit_CapAppliesToNonCharacterUnits()
    {
        // "No single character or unit …" — a rank-and-file block is capped like a character.
        var lord = Entry("Lord", UnitCategory.Lords, 200);
        lord.Loadout.IsGeneral = true;
        // 15 pts a model × 40 models = 600, over the 500 cap at a 2000-point target.
        var horde = Entry("Warrior Horde", UnitCategory.Core, 15, count: 40);
        var list = List(2000, lord, horde);

        var issue = Validator.Validate(list, TestCompositionRules.WithLordsAndHeroes)
            .Single(i => i.Code == "SINGLE_UNIT_OVER_CAP");

        Assert.Same(horde, issue.RelatedUnit);
    }

    // ─── WAR's single Characters section ────────────────────────────

    [Fact]
    public void War_HasNoLordsOrHeroesCaps()
    {
        // 600 in Lords would breach a 25% sub-cap; WAR declares no such limit.
        var lord = Entry("Grey Seer", UnitCategory.Lords, 400);
        lord.Loadout.IsGeneral = true;
        var list = List(2000, lord, Entry("Thane", UnitCategory.Heroes, 200),
            Entry("Clanrats", UnitCategory.Core, 500));

        var codes = Codes(list, TestCompositionRules.War);

        Assert.DoesNotContain("LORDS_OVER_CAP", codes);
        Assert.DoesNotContain("HEROES_OVER_CAP", codes);
    }

    [Fact]
    public void War_StillEnforcesTheCombinedCharactersCap()
    {
        var character = Entry("Verminlord", UnitCategory.Characters, 450);
        character.Loadout.IsGeneral = true;
        var list = List(2000, character, Entry("Warlock Master", UnitCategory.Characters, 300),
            Entry("Clanrats", UnitCategory.Core, 500));

        // 750 > 700 (35% of 2000)
        Assert.Contains("CHARACTERS_OVER_CAP", Codes(list, TestCompositionRules.War));
    }

    [Fact]
    public void ALordsSubCap_IsEnforcedWhereDeclared()
    {
        var lord = Entry("Lord", UnitCategory.Lords, 600);
        lord.Loadout.IsGeneral = true;
        var list = List(2000, lord, Entry("Warriors", UnitCategory.Core, 500));

        Assert.Contains("LORDS_OVER_CAP", Codes(list, TestCompositionRules.WithLordsAndHeroes));
    }

    // ─── Per-list overrides ─────────────────────────────────────────

    [Fact]
    public void RareOverride_TightensTheCap()
    {
        var lord = Entry("Lord", UnitCategory.Lords, 200);
        lord.Loadout.IsGeneral = true;
        var list = List(2000, lord, Entry("Warriors", UnitCategory.Core, 500),
            Entry("Gyrocopter", UnitCategory.Rare, 400));

        // 400 is inside the stock 25% (500) but outside a house 15% (300).
        Assert.DoesNotContain("RARE_OVER_CAP", Codes(list, TestCompositionRules.WithLordsAndHeroes));

        list.Overrides = new CompositionOverrides { RareMax = Pct(15) };
        Assert.Contains("RARE_OVER_CAP", Codes(list, TestCompositionRules.WithLordsAndHeroes));
    }

    [Fact]
    public void SpecialOverride_CanLoosenTheCap()
    {
        var lord = Entry("Lord", UnitCategory.Lords, 200);
        lord.Loadout.IsGeneral = true;
        var list = List(2000, lord, Entry("Warriors", UnitCategory.Core, 500),
            Entry("Hammerers", UnitCategory.Special, 1100));

        Assert.Contains("SPECIAL_OVER_CAP", Codes(list, TestCompositionRules.WithLordsAndHeroes));

        list.Overrides = new CompositionOverrides { SpecialMax = Pct(60) };
        Assert.DoesNotContain("SPECIAL_OVER_CAP", Codes(list, TestCompositionRules.WithLordsAndHeroes));
    }

    [Fact]
    public void CoreMinimumOverride_IsHonoured()
    {
        var lord = Entry("Lord", UnitCategory.Lords, 200);
        lord.Loadout.IsGeneral = true;
        var list = List(2000, lord, Entry("Warriors", UnitCategory.Core, 300));

        // 300 is under the stock 25% floor (500) but clears a relaxed 10% (200).
        Assert.Contains("CORE_BELOW_MIN", Codes(list, TestCompositionRules.WithLordsAndHeroes));

        list.Overrides = new CompositionOverrides { CoreMin = Pct(10) };
        Assert.DoesNotContain("CORE_BELOW_MIN", Codes(list, TestCompositionRules.WithLordsAndHeroes));
    }

    [Fact]
    public void SingleUnitOverride_IsHonoured()
    {
        var lord = Entry("Lord", UnitCategory.Lords, 450);
        lord.Loadout.IsGeneral = true;
        var list = List(2000, lord, Entry("Warriors", UnitCategory.Core, 500));

        Assert.DoesNotContain("SINGLE_UNIT_OVER_CAP", Codes(list, TestCompositionRules.WithLordsAndHeroes));

        list.Overrides = new CompositionOverrides { SingleUnitMax = Pct(20) };
        Assert.Contains("SINGLE_UNIT_OVER_CAP", Codes(list, TestCompositionRules.WithLordsAndHeroes));
    }

    [Fact]
    public void DuplicateLimitOverride_ReplacesThePointsBracketFigure()
    {
        var lord = Entry("Lord", UnitCategory.Lords, 200);
        lord.Loadout.IsGeneral = true;
        var list = List(2000,
            lord,
            Entry("Warriors", UnitCategory.Core, 500),
            Entry("Hammerers", UnitCategory.Special, 100),
            Entry("Hammerers", UnitCategory.Special, 100));

        // 2000 pts allows 3 Special duplicates, so two is fine by default.
        Assert.DoesNotContain("DUPLICATE_LIMIT_EXCEEDED", Codes(list, TestCompositionRules.WithLordsAndHeroes));

        list.Overrides = new CompositionOverrides { SpecialDuplicateLimit = 1 };
        Assert.Contains("DUPLICATE_LIMIT_EXCEEDED", Codes(list, TestCompositionRules.WithLordsAndHeroes));
    }

    [Fact]
    public void LordsOverride_AppliesEvenWhereTheSystemDeclaresNoCap()
    {
        // A house ruleset may reintroduce a sub-cap WAR does not have.
        var lord = Entry("Grey Seer", UnitCategory.Lords, 400);
        lord.Loadout.IsGeneral = true;
        var list = List(2000, lord, Entry("Clanrats", UnitCategory.Core, 500));

        Assert.DoesNotContain("LORDS_OVER_CAP", Codes(list, TestCompositionRules.War));

        list.Overrides = new CompositionOverrides { LordsMax = Pct(10) };
        Assert.Contains("LORDS_OVER_CAP", Codes(list, TestCompositionRules.War));
    }

    [Fact]
    public void NoOverrides_ResolveToTheSystemPercentages()
    {
        var limits = TestCompositionRules.WithLordsAndHeroes.Resolve(new CompositionOverrides(), 2000);

        Assert.Equal(500, limits.LordsMax!.Points);
        Assert.Equal(700, limits.CharactersCombinedMax.Points);
        Assert.Equal(500, limits.CoreMin.Points);
        Assert.Equal(1000, limits.SpecialMax.Points);
        Assert.Equal(500, limits.RareMax.Points);
        Assert.Equal(500, limits.SingleUnitMax!.Points);
        Assert.Equal(3, limits.SpecialDuplicateLimit);
        Assert.Equal(1, limits.RareDuplicateLimit);
        Assert.True(new CompositionOverrides().IsEmpty);
    }

    // ─── Fixed points overrides ─────────────────────────────────────

    [Fact]
    public void PointsOverride_CapsAtAFlatFigure()
    {
        var lord = Entry("Lord", UnitCategory.Lords, 200);
        lord.Loadout.IsGeneral = true;
        var list = List(2000, lord, Entry("Warriors", UnitCategory.Core, 500),
            Entry("Gyrocopter", UnitCategory.Rare, 400));

        // 400 clears the stock 25% (500) but breaches a flat 300.
        Assert.DoesNotContain("RARE_OVER_CAP", Codes(list, TestCompositionRules.WithLordsAndHeroes));

        list.Overrides = new CompositionOverrides { RareMax = Pts(300) };
        Assert.Contains("RARE_OVER_CAP", Codes(list, TestCompositionRules.WithLordsAndHeroes));
    }

    [Fact]
    public void PointsOverride_DoesNotScaleWithThePointsTarget()
    {
        var overrides = new CompositionOverrides { RareMax = Pts(300) };

        Assert.Equal(300, TestCompositionRules.WithLordsAndHeroes.Resolve(overrides, 1000).RareMax.Points);
        Assert.Equal(300, TestCompositionRules.WithLordsAndHeroes.Resolve(overrides, 2000).RareMax.Points);
        Assert.Equal(300, TestCompositionRules.WithLordsAndHeroes.Resolve(overrides, 6000).RareMax.Points);
    }

    [Fact]
    public void PercentOverride_ScalesWithThePointsTarget()
    {
        var overrides = new CompositionOverrides { RareMax = Pct(15) };

        Assert.Equal(150, TestCompositionRules.WithLordsAndHeroes.Resolve(overrides, 1000).RareMax.Points);
        Assert.Equal(300, TestCompositionRules.WithLordsAndHeroes.Resolve(overrides, 2000).RareMax.Points);
        Assert.Equal(900, TestCompositionRules.WithLordsAndHeroes.Resolve(overrides, 6000).RareMax.Points);
    }

    [Fact]
    public void PointsOverride_WorksForAMinimumToo()
    {
        var lord = Entry("Lord", UnitCategory.Lords, 200);
        lord.Loadout.IsGeneral = true;
        var list = List(2000, lord, Entry("Warriors", UnitCategory.Core, 300));

        Assert.Contains("CORE_BELOW_MIN", Codes(list, TestCompositionRules.WithLordsAndHeroes));

        list.Overrides = new CompositionOverrides { CoreMin = Pts(250) };
        Assert.DoesNotContain("CORE_BELOW_MIN", Codes(list, TestCompositionRules.WithLordsAndHeroes));
    }

    [Fact]
    public void PointsOverride_CapsASingleUnit()
    {
        var lord = Entry("Lord", UnitCategory.Lords, 450);
        lord.Loadout.IsGeneral = true;
        var list = List(2000, lord, Entry("Warriors", UnitCategory.Core, 500));

        Assert.DoesNotContain("SINGLE_UNIT_OVER_CAP", Codes(list, TestCompositionRules.WithLordsAndHeroes));

        list.Overrides = new CompositionOverrides { SingleUnitMax = Pts(400) };
        Assert.Contains("SINGLE_UNIT_OVER_CAP", Codes(list, TestCompositionRules.WithLordsAndHeroes));
    }

    [Theory]
    [InlineData(800)]
    [InlineData(2500)]
    [InlineData(100000)]
    public void PointsOverride_IsNotClampedToOneHundred(double points)
    {
        var limits = TestCompositionRules.WithLordsAndHeroes.Resolve(
            new CompositionOverrides { RareMax = Pts(points) }, 2000);

        Assert.Equal(points, limits.RareMax.Points);
    }

    [Fact]
    public void PercentOverride_AboveOneHundred_IsAllowed()
    {
        // A house ruleset is entitled to say "Special up to 120%".
        var limits = TestCompositionRules.WithLordsAndHeroes.Resolve(
            new CompositionOverrides { SpecialMax = Pct(120) }, 2000);

        Assert.Equal(2400, limits.SpecialMax.Points);
    }

    [Fact]
    public void PointsOverride_LargerThanTheTarget_StillResolves()
    {
        var lord = Entry("Lord", UnitCategory.Lords, 200);
        lord.Loadout.IsGeneral = true;
        var list = List(2000, lord, Entry("Warriors", UnitCategory.Core, 500),
            Entry("Gyrocopter", UnitCategory.Rare, 800));
        list.Overrides = new CompositionOverrides { RareMax = Pts(900) };

        Assert.DoesNotContain("RARE_OVER_CAP", Codes(list, TestCompositionRules.WithLordsAndHeroes));
    }

    [Theory]
    [InlineData(15, LimitUnit.Percent, "15% of 2000")]
    [InlineData(300, LimitUnit.Points, "300 pts")]
    public void Messages_NameTheSourceOfTheLimit(double value, LimitUnit unit, string expected)
    {
        var lord = Entry("Lord", UnitCategory.Lords, 200);
        lord.Loadout.IsGeneral = true;
        var list = List(2000, lord, Entry("Warriors", UnitCategory.Core, 500),
            Entry("Gyrocopter", UnitCategory.Rare, 400));
        list.Overrides = new CompositionOverrides { RareMax = new() { Value = value, Unit = unit } };

        var message = Validator.Validate(list, TestCompositionRules.WithLordsAndHeroes)
            .Single(i => i.Code == "RARE_OVER_CAP").Message;

        Assert.Contains(expected, message);
    }

    [Fact]
    public void SystemLimit_MessageStillReadsAsAPercentage()
    {
        var lord = Entry("Lord", UnitCategory.Lords, 200);
        lord.Loadout.IsGeneral = true;
        var list = List(2000, lord, Entry("Warriors", UnitCategory.Core, 500),
            Entry("Gyrocopter", UnitCategory.Rare, 600));

        var message = Validator.Validate(list, TestCompositionRules.WithLordsAndHeroes)
            .Single(i => i.Code == "RARE_OVER_CAP").Message;

        Assert.Contains("25% of 2000", message);
    }
}
