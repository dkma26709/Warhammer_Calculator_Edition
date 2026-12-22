using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Services;

namespace Warhammer.Tests;

/// <summary>
/// WAR's Rot Knights are "Monstrous Cavalry (Special Character, Human)" but a Rare unit of 3-6
/// models, so what the troop type calls them must not make them one model.
/// </summary>
public class SpecialCharacterUnitTests
{
    [Fact]
    public async Task RotKnights_AreAUnitOfThreeOrMore()
    {
        Unit rotKnights = await CollectionMatcherTests.UnitNamed(FactionKey.WarriorsOfChaos, "Rot Knights");

        UnitConfiguration configuration = new(rotKnights);

        Assert.False(configuration.TroopType.IsCharacter);
        Assert.Equal(3, configuration.ModelCount);
        Assert.Equal(3, configuration.PhysicalModelCount());
        Assert.Equal(3 * 65, configuration.TotalPointsCost);
    }

    [Fact]
    public async Task RotKnights_InACollection_AreCountedModelByModel()
    {
        Unit rotKnights = await CollectionMatcherTests.UnitNamed(FactionKey.WarriorsOfChaos, "Rot Knights");
        CollectionEntry owned = new()
        {
            Faction = FactionKey.WarriorsOfChaos,
            Configuration = new UnitConfiguration(rotKnights) { ModelCount = 4 },
        };
        ArmyList list = new() { Faction = FactionKey.WarriorsOfChaos, PointsTarget = 2000 };
        list.Units.Add(new UnitConfiguration(rotKnights) { ModelCount = 6 });

        CollectionCheckResult result = new CollectionMatcher().Check(list, CollectionMatcherTests.CollectionOf(owned));

        Assert.Equal("2 models short: only 4 owned that fit", Assert.Single(result.Units[0].ShortfallTexts));
    }

    [Fact]
    public async Task EveryWarUnit_IsACharacterExactlyWhenItsCategoryHoldsCharacters()
    {
        GameDataRepository repo = TestHelpers.RepoFor(GameSystems.War);
        List<string> mismatched = new();
        foreach (FactionKey faction in repo.AllFactions)
        {
            IReadOnlyList<Unit> units = await repo.GetUnitsAsync(faction);
            mismatched.AddRange(units
                .Where(unit => unit.Category is not UnitCategory.CharacterMounts)
                .Where(unit => unit.BaseModel.TroopType.IsCharacter != unit.Category.IsCharacterCategory())
                .Select(unit => $"{faction}: {unit.Name} ({unit.Category})"));
        }

        Assert.Empty(mismatched);
    }
}
