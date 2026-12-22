using Warhammer.Models.Domain;
using Warhammer.Models.Json;

namespace Warhammer.Tests;

public class OptionFingerprintTests
{
    [Fact]
    public void Of_SameOptions_GivesTheSameDigest()
    {
        Assert.Equal(OptionFingerprint.Of(Weapons("Spears", "Halberds")), OptionFingerprint.Of(Weapons("Spears", "Halberds")));
    }

    [Fact]
    public void Of_ChoicesReordered_GivesAnotherDigest()
    {
        Assert.NotEqual(OptionFingerprint.Of(Weapons("Spears", "Halberds")), OptionFingerprint.Of(Weapons("Halberds", "Spears")));
    }

    [Fact]
    public void Of_OnlyPricesChanged_GivesTheSameDigest()
    {
        List<UnitOption> cheaper = Weapons("Spears", "Halberds");
        List<UnitOption> dearer =
        [
            cheaper[0] with { Choices = cheaper[0].Choices!.Select(choice => choice with { Points = 5 }).ToList() },
        ];

        Assert.Equal(OptionFingerprint.Of(cheaper), OptionFingerprint.Of(dearer));
    }

    [Fact]
    public void Of_ChoiceRenamed_GivesAnotherDigest()
    {
        Assert.NotEqual(OptionFingerprint.Of(Weapons("Spears")), OptionFingerprint.Of(Weapons("Pikes")));
    }

    [Fact]
    public void Of_TypeRoleOrSubOptionsChanged_GivesAnotherDigest()
    {
        UnitOption option = Weapons("Spears")[0];
        string original = OptionFingerprint.Of([option]);

        Assert.NotEqual(original, OptionFingerprint.Of([option with { Type = "mount" }]));
        Assert.NotEqual(original, OptionFingerprint.Of([option with { Role = "Leader" }]));
        Assert.NotEqual(original, OptionFingerprint.Of([option with { SubOptions = Weapons("Pistol") }]));
        Assert.NotEqual(
            OptionFingerprint.Of([option with { SubOptions = Weapons("Pistol") }]),
            OptionFingerprint.Of([option with { SubOptions = Weapons("Handgun") }]));
    }

    [Fact]
    public void Of_NoOptions_IsTheEmptyDigest()
    {
        Assert.Equal(OptionFingerprint.Of([]), OptionFingerprint.Of(null));
        Assert.Equal("cbf29ce484222325", OptionFingerprint.Of([]));
    }

    [Fact]
    public void Of_KnownOptions_GivesTheDigestSavedCollectionsCarry()
    {
        // Every saved entry carries this digest; a change to what goes into it, or how, would make
        // every collection warn on its next load. Change this value only on purpose.
        Assert.Equal("2431545c37c44eee", OptionFingerprint.Of(Weapons("Spears", "Halberds")));
    }

    private static List<UnitOption> Weapons(params string[] names)
    {
        List<OptionChoice> choices = names.Select(name => new OptionChoice { Name = [name], Points = 1 }).ToList();
        return [new UnitOption { Type = "equipment", Choices = choices }];
    }
}
