using Warhammer.Models.Domain;
using Warhammer.Services;

namespace Warhammer.Tests;

/// <summary>
/// WAR's charts as the engine sees them, loaded over HTTP as the app loads them and computed
/// from core-rules.json's formulas. The to-wound chart carries compound results and immunity:
/// a score past 6 is a 6 and then the score less 5, up to 11, and past that it cannot succeed.
/// </summary>
public class WarRollChartsTests
{
    private static CoreRulesService Load()
    {
        var wwwroot = Path.Combine(TestHelpers.FindProjectRoot(), "wwwroot");
        var http = new HttpClient(new FileBasedHttpHandler(wwwroot))
        {
            BaseAddress = new Uri("http://localhost/"),
        };

        var system = new GameSystemService();
        system.Initialize(GameSystems.War);
        Assert.Equal(GameSystems.War, system.CurrentSystem);

        var service = new CoreRulesService(http, system);
        service.EnsureLoadedAsync().GetAwaiter().GetResult();
        return service;
    }

    // 4 + T - S: S1 T4 is 7, a 6 then a 2+; S1 T8 is 11, a 6 then a 6+.
    [Theory]
    [InlineData(1, 4, "6+/2+")]
    [InlineData(1, 8, "6+/6+")]
    [InlineData(3, 6, "6+/2+")]
    [InlineData(4, 7, "6+/2+")]
    [InlineData(10, 10, "4+")]
    [InlineData(3, 3, "4+")]
    public void ToWound_CarriesTheBooksNotation(int strength, int toughness, string expected)
    {
        var requirement = Load().GetToWoundRequirement(strength, toughness);
        Assert.Equal(expected, requirement.ToString());
    }

    // Past 11 the to-wound chart's second roll is "impossible".
    [Theory]
    [InlineData(1, 9)]
    [InlineData(1, 10)]
    [InlineData(2, 10)]
    public void ToWound_MarksTheImpossibleCellsImpossible(int strength, int toughness)
    {
        var requirement = Load().GetToWoundRequirement(strength, toughness);

        Assert.False(requirement.CanSucceed);
        Assert.Equal(0.0, requirement.Probability);
    }

    [Fact]
    public void ToWound_CompoundCellsAreHarderThanAFlatSix()
    {
        var requirement = Load().GetToWoundRequirement(1, 4);

        Assert.True(requirement.NeedsSecondRoll);
        Assert.True(requirement.Probability < 1.0 / 6.0);
        Assert.Equal(0.1389, requirement.Probability, 4);
    }

    [Fact]
    public void ToHitIsPlainThroughout()
    {
        var service = Load();

        for (int attacker = 1; attacker <= 10; attacker++)
        {
            for (int defender = 1; defender <= 10; defender++)
            {
                var requirement = service.GetToHitRequirement(attacker, defender);
                Assert.True(requirement.CanSucceed);
                Assert.False(requirement.NeedsSecondRoll);
            }
        }
    }

    [Fact]
    public void ArmourSaveModifiersAreLoaded()
    {
        var service = Load();

        Assert.Equal(0, service.GetArmourSaveModifier(3));
        Assert.Equal(-1, service.GetArmourSaveModifier(4));
        Assert.Equal(-2, service.GetArmourSaveModifier(5));
        Assert.Equal(-3, service.GetArmourSaveModifier(6));
        Assert.Equal(-7, service.GetArmourSaveModifier(10));
    }

    [Fact]
    public void AMissingChart_FailsLoudly()
    {
        var repo = CoreRulesEdits.Repository(root => root["rolls"]!.AsObject().Remove("to-wound"));

        var error = Assert.Throws<InvalidOperationException>(
            () => repo.EnsureLoadedAsync().GetAwaiter().GetResult());

        Assert.Contains("core-rules.json", error.Message);
        Assert.Contains(GameSystems.War, error.Message);
        Assert.Contains("rolls.to-wound", error.Message);
    }

    [Fact]
    public void ACompoundToHitCell_IsRefusedOnLoad()
    {
        // A step scoring past 6 is not allowed by upstream; the engine refuses one regardless.
        var repo = CoreRulesEdits.Repository(root =>
        {
            var hit = root["rolls"]!["to-hit-combat"]!;
            hit["steps"]!.AsArray()[^1]!["score"] = 8;
            hit["second-roll"] = System.Text.Json.Nodes.JsonNode.Parse("""{"to": 10, "beyond": "as-last"}""");
        });

        var error = Assert.Throws<InvalidOperationException>(
            () => repo.EnsureLoadedAsync().GetAwaiter().GetResult());

        Assert.Contains("to-hit-combat", error.Message);
        Assert.Contains("second roll", error.Message);
    }
}
