using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;
using Warhammer.Services;

namespace Warhammer.Tests;

/// <summary>
/// The collection check on real WAR data: Empire Spearmen for equipment pins and command
/// models, the Saurus Scar-Veteran for mounts and the Battle Standard.
/// </summary>
public class CollectionMatcherTests
{
    private const string Spearmen = "Spearmen";
    private const string ScarVeteran = "Scar-Veteran";

    private readonly CollectionMatcher _matcher = new();

    [Fact]
    public async Task Check_UnpinnedEntryWithEnoughModels_IsCovered()
    {
        CollectionEntry owned = await SpearmenEntry(models: 20);
        ArmyList list = await SpearmenList(await SpearmenBlock(models: 20, choice: "Shields"));

        CollectionCheckResult result = _matcher.Check(list, CollectionOf(owned));

        Assert.True(result.IsBuildable);
        Assert.Equal(20, result.Units[0].ModelsSupplied);
    }

    [Fact]
    public async Task Check_EntryPinnedToPikeListWantsShield_IsShortAndNamesBoth()
    {
        CollectionEntry owned = await SpearmenEntry(models: 20, pinnedChoice: "pikes");
        ArmyList list = await SpearmenList(await SpearmenBlock(models: 20, choice: "Shields"));

        CollectionCheckResult result = _matcher.Check(list, CollectionOf(owned));

        Assert.False(result.IsBuildable);
        string reason = Assert.Single(result.Units[0].ShortfallTexts);
        Assert.Contains("needs Shields", reason);
        Assert.Contains("pinned to Pikes", reason);
    }

    [Fact]
    public async Task Check_EntryPinnedToPikeListWantsPike_IsCovered()
    {
        CollectionEntry owned = await SpearmenEntry(models: 20, pinnedChoice: "pikes");
        ArmyList list = await SpearmenList(await SpearmenBlock(models: 20, choice: "pikes"));

        CollectionCheckResult result = _matcher.Check(list, CollectionOf(owned));

        Assert.True(result.IsBuildable);
    }

    [Fact]
    public async Task Check_OneEntrySplitAcrossTwoBlocks_CoversBoth()
    {
        CollectionEntry owned = await SpearmenEntry(models: 20);
        ArmyList list = await SpearmenList(
            await SpearmenBlock(models: 10, choice: "Shields"),
            await SpearmenBlock(models: 10, choice: "Shields"));

        CollectionCheckResult result = _matcher.Check(list, CollectionOf(owned));

        Assert.True(result.IsBuildable);
        Assert.All(result.Units, unit => Assert.Equal(10, unit.ModelsSupplied));
    }

    [Fact]
    public async Task Check_TooFewModels_IsShortByTheDifference()
    {
        CollectionEntry owned = await SpearmenEntry(models: 16);
        ArmyList list = await SpearmenList(await SpearmenBlock(models: 20, choice: "Shields"));

        CollectionCheckResult result = _matcher.Check(list, CollectionOf(owned));

        UnitCoverage coverage = result.Units[0];
        Assert.Equal(16, coverage.ModelsSupplied);
        Assert.Equal("4 models short: only 16 owned that fit", Assert.Single(coverage.ShortfallTexts));
    }

    [Fact]
    public async Task Check_TooFewModelsAndSomeTakenByAnEarlierBlock_SaysHowManyWereTaken()
    {
        CollectionEntry owned = await SpearmenEntry(models: 16);
        ArmyList list = await SpearmenList(
            await SpearmenBlock(models: 10, choice: "Shields"),
            await SpearmenBlock(models: 20, choice: "Shields"));

        CollectionCheckResult result = _matcher.Check(list, CollectionOf(owned));

        Assert.True(result.Units[0].IsCovered);
        Assert.Equal(
            "14 models short: only 16 owned that fit, and 10 of them are used by other units",
            Assert.Single(result.Units[1].ShortfallTexts));
    }

    [Fact]
    public async Task Check_TooFewModelsAndSomeTaken_ReportsTheCountsAsData()
    {
        CollectionEntry owned = await SpearmenEntry(models: 16);
        ArmyList list = await SpearmenList(
            await SpearmenBlock(models: 10, choice: "Shields"),
            await SpearmenBlock(models: 20, choice: "Shields"));

        CollectionCheckResult result = _matcher.Check(list, CollectionOf(owned));

        ModelsShort modelsShort = Assert.IsType<ModelsShort>(Assert.Single(result.Units[1].Shortfalls));
        Assert.Equal(14, modelsShort.Count);
        Assert.Equal(new TooFewFit { ModelsThatFit = 16, UsedByOtherUnits = 10 }, Assert.Single(modelsShort.Reasons));
    }

    [Fact]
    public async Task Check_StandardMissing_ReportsTheRoleAsData()
    {
        CollectionEntry owned = await SpearmenEntry(models: 20);
        owned.Pins.StandardBearer = true;
        UnitConfiguration block = await SpearmenBlock(models: 20, choice: "Shields");
        block.HasStandardBearer = true;

        CollectionCheckResult result = _matcher.Check(await SpearmenList(block), CollectionOf(owned));

        Assert.Equal(new MissingCommandModel(CommandRole.StandardBearer), Assert.Single(result.Units[0].Shortfalls));
    }

    [Fact]
    public async Task Check_NoneOwned_SaysNoneInTheCollection()
    {
        ArmyList list = await SpearmenList(await SpearmenBlock(models: 10, choice: "Shields"));

        CollectionCheckResult result = _matcher.Check(list, CollectionOf());

        Assert.Contains("none in the collection", Assert.Single(result.Units[0].ShortfallTexts));
    }

    [Fact]
    public async Task Check_OneStandardTwoBlocksWantingOne_OnlyOneBlockGetsIt()
    {
        CollectionEntry owned = await SpearmenEntry(models: 20);
        owned.Configuration.HasStandardBearer = true;
        owned.Pins.StandardBearer = true;
        UnitConfiguration first = await SpearmenBlock(models: 10, choice: "Shields");
        first.HasStandardBearer = true;
        UnitConfiguration second = await SpearmenBlock(models: 10, choice: "Shields");
        second.HasStandardBearer = true;

        CollectionCheckResult result = _matcher.Check(await SpearmenList(first, second), CollectionOf(owned));

        Assert.True(result.Units[0].IsCovered);
        Assert.Contains("needs a standard bearer", result.Units[1].ShortfallTexts);
    }

    [Fact]
    public async Task Check_StandardPinnedAbsentListWantsOne_IsShort()
    {
        CollectionEntry owned = await SpearmenEntry(models: 20);
        owned.Pins.StandardBearer = true;
        UnitConfiguration block = await SpearmenBlock(models: 20, choice: "Shields");
        block.HasStandardBearer = true;

        CollectionCheckResult result = _matcher.Check(await SpearmenList(block), CollectionOf(owned));

        Assert.Contains("needs a standard bearer", result.Units[0].ShortfallTexts);
    }

    [Fact]
    public async Task Check_StandardUnpinned_CountsAsPresent()
    {
        CollectionEntry owned = await SpearmenEntry(models: 20);
        UnitConfiguration block = await SpearmenBlock(models: 20, choice: "Shields");
        block.HasStandardBearer = true;
        block.HasMusician = true;
        block.HasChampion = true;

        CollectionCheckResult result = _matcher.Check(await SpearmenList(block), CollectionOf(owned));

        Assert.True(result.IsBuildable);
        Assert.Equal(20, result.Units[0].ModelsSupplied);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Check_PinnedAndAnyEntryCompeting_EachGoesWhereItFits(bool pikeBlockFirst)
    {
        CollectionEntry pikes = await SpearmenEntry(models: 10, pinnedChoice: "pikes");
        CollectionEntry any = await SpearmenEntry(models: 10);
        UnitConfiguration pikeBlock = await SpearmenBlock(models: 10, choice: "pikes");
        UnitConfiguration shieldBlock = await SpearmenBlock(models: 10, choice: "Shields");
        ArmyList list = pikeBlockFirst
            ? await SpearmenList(pikeBlock, shieldBlock)
            : await SpearmenList(shieldBlock, pikeBlock);

        CollectionCheckResult result = _matcher.Check(list, CollectionOf(any, pikes));

        Assert.True(result.IsBuildable);
        UnitCoverage pikeCoverage = result.Units.Single(unit => unit.ListUnit == pikeBlock);
        Assert.Same(pikes, Assert.Single(pikeCoverage.Draws).Entry);
    }

    [Fact]
    public async Task Check_TiedDemands_PinnedEntryIsDrawnBeforeTheAnyEntry()
    {
        // Both blocks have two compatible entries, so neither goes first for being harder to fill;
        // only drawing the pinned pikes before the "any" models leaves enough for the shields.
        CollectionEntry pikes = await SpearmenEntry(models: 10, pinnedChoice: "pikes");
        CollectionEntry shields = await SpearmenEntry(models: 5, pinnedChoice: "Shields");
        CollectionEntry any = await SpearmenEntry(models: 10);
        ArmyList list = await SpearmenList(
            await SpearmenBlock(models: 10, choice: "pikes"),
            await SpearmenBlock(models: 15, choice: "Shields"));

        CollectionCheckResult result = _matcher.Check(list, CollectionOf(any, shields, pikes));

        Assert.True(result.IsBuildable);
    }

    [Fact]
    public async Task Check_ScarVeteranPinnedOnFootListMounted_IsShort()
    {
        CollectionEntry owned = await ScarVeteranEntry(mount: null, pinMount: true);
        ArmyList list = await LizardmenList(await ScarVeteranUnit(mount: "Cold One"));

        CollectionCheckResult result = _matcher.Check(list, CollectionOf(owned));

        Assert.Contains("needs Cold One, but 1 is pinned to none", Assert.Single(result.Units[0].ShortfallTexts));
    }

    [Fact]
    public async Task Check_ScarVeteranPinnedOnColdOneListOnFoot_IsShort()
    {
        CollectionEntry owned = await ScarVeteranEntry(mount: "Cold One", pinMount: true);
        ArmyList list = await LizardmenList(await ScarVeteranUnit(mount: null));

        CollectionCheckResult result = _matcher.Check(list, CollectionOf(owned));

        Assert.False(result.IsBuildable);
    }

    [Fact]
    public async Task Check_ScarVeteranMountUnpinned_CoversMounted()
    {
        CollectionEntry owned = await ScarVeteranEntry(mount: null, pinMount: false);
        ArmyList list = await LizardmenList(await ScarVeteranUnit(mount: "Aggradon"));

        CollectionCheckResult result = _matcher.Check(list, CollectionOf(owned));

        Assert.True(result.IsBuildable);
    }

    [Fact]
    public async Task Check_BattleStandardNotMarkedOnEntry_IsShort()
    {
        CollectionEntry owned = await ScarVeteranEntry(mount: null, pinMount: false);
        UnitConfiguration bsb = await ScarVeteranUnit(mount: null);
        bsb.Loadout.IsBattleStandardBearer = true;

        CollectionCheckResult result = _matcher.Check(await LizardmenList(bsb), CollectionOf(owned));

        Assert.Contains("carry the Battle Standard", Assert.Single(result.Units[0].ShortfallTexts));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Check_EntryMarkedAsBattleStandardBearer_CoversWithOrWithoutTheStandard(bool listUnitIsBsb)
    {
        CollectionEntry owned = await ScarVeteranEntry(mount: null, pinMount: false);
        owned.Configuration.Loadout.IsBattleStandardBearer = true;
        UnitConfiguration listUnit = await ScarVeteranUnit(mount: null);
        listUnit.Loadout.IsBattleStandardBearer = listUnitIsBsb;

        CollectionCheckResult result = _matcher.Check(await LizardmenList(listUnit), CollectionOf(owned));

        Assert.True(result.IsBuildable);
    }

    [Fact]
    public async Task Check_EntriesOfAnotherFaction_AreIgnored()
    {
        CollectionEntry lizardman = await ScarVeteranEntry(mount: null, pinMount: false);
        ArmyList list = await SpearmenList(await SpearmenBlock(models: 10, choice: "Shields"));

        CollectionCheckResult result = _matcher.Check(list, CollectionOf(lizardman));

        Assert.Contains("none in the collection", Assert.Single(result.Units[0].ShortfallTexts));
    }

    [Fact]
    public async Task Check_OneScarVeteranTwoInList_SecondIsShort()
    {
        CollectionEntry owned = await ScarVeteranEntry(mount: null, pinMount: false);
        ArmyList list = await LizardmenList(
            await ScarVeteranUnit(mount: null),
            await ScarVeteranUnit(mount: null));

        CollectionCheckResult result = _matcher.Check(list, CollectionOf(owned));

        Assert.True(result.Units[0].IsCovered);
        Assert.Contains("used by other units", Assert.Single(result.Units[1].ShortfallTexts));
    }

    [Fact]
    public async Task ToValidationIssues_OneUnitShort_GivesOneWarningNamingItAndWhy()
    {
        CollectionEntry owned = await SpearmenEntry(models: 10);
        UnitConfiguration covered = await SpearmenBlock(models: 10, choice: "Shields");
        UnitConfiguration shortBlock = await SpearmenBlock(models: 10, choice: "Shields");
        CollectionCheckResult result = _matcher.Check(await SpearmenList(covered, shortBlock), CollectionOf(owned));

        List<ValidationIssue> issues = result.ToValidationIssues();

        ValidationIssue issue = Assert.Single(issues);
        Assert.Equal(ValidationSeverity.Warning, issue.Severity);
        Assert.Same(shortBlock, issue.RelatedUnit);
        Assert.Equal("Not in the collection: Spearmen — 10 models short: the rest are used by other units.", issue.Message);
    }

    [Fact]
    public async Task ToValidationIssues_Buildable_IsEmpty()
    {
        CollectionEntry owned = await SpearmenEntry(models: 10);
        CollectionCheckResult result = _matcher.Check(
            await SpearmenList(await SpearmenBlock(models: 10, choice: "Shields")),
            CollectionOf(owned));

        Assert.Empty(result.ToValidationIssues());
    }

    [Fact]
    public async Task DescribePins_NothingPinned_IsEmpty()
    {
        CollectionEntry owned = await SpearmenEntry(models: 20);

        Assert.Empty(owned.DescribePins());
    }

    [Fact]
    public async Task DescribePins_GearAndCommandPinned_NamesEachInEditorSpelling()
    {
        CollectionEntry owned = await SpearmenEntry(models: 20, pinnedChoice: "pikes");
        owned.Configuration.HasStandardBearer = true;
        owned.Pins.StandardBearer = true;
        owned.Pins.Musician = true;

        IReadOnlyList<string> phrases = owned.DescribePins();

        Assert.Equal(3, phrases.Count);
        Assert.EndsWith(": Pikes", phrases[0]);
        Assert.Equal("no Musician", phrases[1]);
        Assert.Equal("Standard", phrases[2]);
    }

    [Fact]
    public async Task DescribePins_MountPinnedOnFoot_SaysNone()
    {
        CollectionEntry owned = await ScarVeteranEntry(mount: null, pinMount: true);

        Assert.Equal("Mount: none", Assert.Single(owned.DescribePins()));
    }

    [Fact]
    public async Task DescribeChoicesIn_MountPicked_UsesTheChoiceName()
    {
        UnitConfiguration mounted = await ScarVeteranUnit(mount: "Horned One");
        (int mountOptionIndex, _) = FindChoice(mounted.ResolvedUnit, "mount", "Cold One");

        Assert.Equal("Horned One", mounted.DescribeChoicesIn(mountOptionIndex));
    }

    [Fact]
    public async Task Check_CharacterEntryCountingThree_SuppliesOneModel()
    {
        CollectionEntry owned = await ScarVeteranEntry(mount: null, pinMount: false);
        owned.Configuration.ModelCount = 3;
        ArmyList list = await LizardmenList(
            await ScarVeteranUnit(mount: null),
            await ScarVeteranUnit(mount: null));

        CollectionCheckResult result = _matcher.Check(list, CollectionOf(owned));

        Assert.True(result.Units[0].IsCovered);
        Assert.False(result.Units[1].IsCovered);
    }

    [Fact]
    public async Task Check_OneModelUnitWithFullCommand_DrawsOneModel()
    {
        CollectionEntry owned = await SpearmenEntry(models: 10);
        UnitConfiguration block = await SpearmenBlock(models: 1, choice: "Shields");
        block.HasChampion = true;
        block.HasStandardBearer = true;
        block.HasMusician = true;

        CollectionCheckResult result = _matcher.Check(await SpearmenList(block), CollectionOf(owned));

        Assert.Equal(1, result.Units[0].ModelsSupplied);
        Assert.True(result.Units[0].IsCovered);
    }

    [Fact]
    public async Task PhysicalModelCount_CharacterCountingThree_IsOne()
    {
        UnitConfiguration character = await ScarVeteranUnit(mount: "Cold One");
        character.ModelCount = 3;

        Assert.Equal(1, character.PhysicalModelCount());
    }

    [Fact]
    public async Task Check_CommandGearPinnedListBlockHasNoLeader_RankAndFileStillCover()
    {
        CollectionEntry owned = await SpearmenEntry(models: 20);
        owned.Configuration.HasChampion = true;
        GiveLeaderPistol(owned.Configuration);
        owned.Pins.Champion = true;
        owned.Pins.CommandUpgrades = true;
        UnitConfiguration block = await SpearmenBlock(models: 10, choice: "Shields");

        CollectionCheckResult result = _matcher.Check(await SpearmenList(block), CollectionOf(owned));

        Assert.True(result.Units[0].IsCovered);
    }

    [Fact]
    public async Task Check_CommandGearPinnedListLeaderWithoutIt_IsShortOfALeaderOnly()
    {
        CollectionEntry owned = await SpearmenEntry(models: 20);
        owned.Configuration.HasChampion = true;
        GiveLeaderPistol(owned.Configuration);
        owned.Pins.Champion = true;
        owned.Pins.CommandUpgrades = true;
        UnitConfiguration block = await SpearmenBlock(models: 10, choice: "Shields");
        block.HasChampion = true;

        CollectionCheckResult result = _matcher.Check(await SpearmenList(block), CollectionOf(owned));

        Assert.Equal(["needs a Leader"], result.Units[0].ShortfallTexts);
    }

    /// <summary>Crossbowmen may buy a magic standard, which is not gear a model is built with.</summary>
    [Theory]
    [InlineData("Spearmen", true)]
    [InlineData("Crossbowmen", false)]
    public async Task OffersCommandGear_OnlyWhereACommandModelHasGearToChoose(string unitName, bool expected)
    {
        Unit unit = await UnitNamed(FactionKey.TheEmpire, unitName);

        Assert.Equal(expected, new UnitConfiguration(unit).OffersCommandGear);
    }

    [Fact]
    public async Task Check_CommandGearPinnedListLeaderWithIt_IsCovered()
    {
        CollectionEntry owned = await SpearmenEntry(models: 20);
        owned.Configuration.HasChampion = true;
        GiveLeaderPistol(owned.Configuration);
        owned.Pins.Champion = true;
        owned.Pins.CommandUpgrades = true;
        UnitConfiguration block = await SpearmenBlock(models: 10, choice: "Shields");
        block.HasChampion = true;
        GiveLeaderPistol(block);

        CollectionCheckResult result = _matcher.Check(await SpearmenList(block), CollectionOf(owned));

        Assert.True(result.Units[0].IsCovered);
    }

    // ─── Builders over real WAR data ─────────────────────────

    /// <summary>Gives the unit's Leader the first gear its command option offers (a pistol, for Spearmen).</summary>
    internal static void GiveLeaderPistol(UnitConfiguration configuration)
    {
        int leaderOptionIndex = configuration.ResolvedUnit.Options.ToList()
            .FindIndex(option => option.Type == "command" && option.Role == "Leader");
        configuration.SelectCommandUpgrade(leaderOptionIndex, subOptionIndex: 0, choiceIndex: 0);
        Assert.Single(configuration.TakenCommandUpgrades);
    }

    internal static async Task<Unit> UnitNamed(FactionKey faction, string name)
    {
        IReadOnlyList<Unit> factionUnits = await TestHelpers.RepoFor(GameSystems.War).GetUnitsAsync(faction);
        return factionUnits.First(unit => unit.Name == name);
    }

    /// <summary>The option group of <paramref name="type"/> offering <paramref name="choice"/>, and the choice's index in it.</summary>
    internal static (int OptionIndex, int ChoiceIndex) FindChoice(Unit unit, string type, string choice)
    {
        for (int optionIndex = 0; optionIndex < unit.Options.Count; optionIndex++)
        {
            UnitOption option = unit.Options[optionIndex];
            int choiceIndex = (option.Choices ?? []).FindIndex(c => c.DisplayName == choice);
            if (option.Type == type && choiceIndex >= 0)
            {
                return (optionIndex, choiceIndex);
            }
        }

        throw new InvalidOperationException($"{unit.Name} offers no {type} choice '{choice}'.");
    }

    /// <summary>The block without command must not use up the only box that has command models.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Check_CommandBoxAndPlainBox_CoverBothBlocksInEitherOrder(bool commandBoxFirst)
    {
        CollectionEntry commandBox = await BoxWithCommandPinned(models: 10, present: true);
        CollectionEntry plainBox = await BoxWithCommandPinned(models: 10, present: false);
        ArmyList list = await SpearmenList(
            await SpearmenBlock(models: 10, choice: "Shields"),
            WithFullCommand(await SpearmenBlock(models: 10, choice: "Shields")));
        Collection collection = commandBoxFirst ? CollectionOf(commandBox, plainBox) : CollectionOf(plainBox, commandBox);

        CollectionCheckResult result = _matcher.Check(list, collection);

        Assert.True(result.IsBuildable);
    }

    [Fact]
    public async Task Check_PlainBlockHasFewerCandidates_StillLeavesTheCommandModels()
    {
        CollectionEntry onePike = await BoxWithCommandPinned(models: 1, present: false, pinnedChoice: "pikes");
        ArmyList list = await SpearmenList(
            await SpearmenBlock(models: 10, choice: "Shields"),
            WithFullCommand(await SpearmenBlock(models: 10, choice: "pikes")));

        CollectionCheckResult result = _matcher.Check(list, CollectionOf(
            await BoxWithCommandPinned(models: 10, present: true),
            await BoxWithCommandPinned(models: 10, present: false),
            onePike));

        Assert.True(result.IsBuildable);
    }

    [Fact]
    public async Task Check_CommandFitsEitherBox_ComesFromTheOneThePlainBlockCannotUse()
    {
        ArmyList list = await SpearmenList(
            await SpearmenBlock(models: 10, choice: "Shields"),
            WithFullCommand(await SpearmenBlock(models: 10, choice: "pikes")));

        CollectionCheckResult result = _matcher.Check(list, CollectionOf(
            await BoxWithCommandPinned(models: 10, present: true),
            await SpearmenEntry(models: 10, pinnedChoice: "pikes")));

        Assert.True(result.IsBuildable);
    }

    [Fact]
    public async Task Check_NoCommandWanted_PinnedBoxIsUsedUpBeforeTheAnyBox()
    {
        ArmyList list = await SpearmenList(
            await SpearmenBlock(models: 10, choice: "Shields"),
            await SpearmenBlock(models: 15, choice: "pikes"));

        CollectionCheckResult result = _matcher.Check(list, CollectionOf(
            await SpearmenEntry(models: 10, pinnedChoice: "Shields"),
            await SpearmenEntry(models: 10),
            await SpearmenEntry(models: 5, pinnedChoice: "pikes")));

        Assert.True(result.IsBuildable);
    }

    /// <summary>
    /// Over random lists and collections: reversing the collection never changes whether the
    /// list can be built, no entry gives more models than it has, and what a unit draws is what it is supplied.
    /// </summary>
    [Fact]
    public async Task Check_RandomCollections_OrderNeverMattersAndNothingIsDrawnTwice()
    {
        Random random = new(20261222);
        string?[] pinnedChoices = [null, "Shields", "pikes"];
        int buildable = 0;
        const int Rounds = 400;
        for (int round = 0; round < Rounds; round++)
        {
            List<CollectionEntry> entries = new();
            for (int i = random.Next(1, 6); i > 0; i--)
            {
                string? pinnedChoice = pinnedChoices[random.Next(3)];
                entries.Add(random.Next(3) == 0
                    ? await SpearmenEntry(random.Next(1, 9), pinnedChoice)
                    : await BoxWithCommandPinned(random.Next(1, 9), random.Next(2) == 0, pinnedChoice));
            }

            List<UnitConfiguration> blocks = new();
            for (int i = random.Next(1, 5); i > 0; i--)
            {
                UnitConfiguration block = await SpearmenBlock(random.Next(1, 9), pinnedChoices[random.Next(1, 3)]!);
                blocks.Add(random.Next(2) == 0 ? block : WithFullCommand(block));
            }

            ArmyList list = await SpearmenList(blocks.ToArray());

            CollectionCheckResult result = _matcher.Check(list, CollectionOf(entries.ToArray()));
            CollectionCheckResult reversed = _matcher.Check(list, CollectionOf(entries.AsEnumerable().Reverse().ToArray()));

            Assert.Equal(result.IsBuildable, reversed.IsBuildable);
            Assert.All(result.Units, unit => Assert.Equal(unit.ModelsSupplied, unit.Draws.Sum(draw => draw.Models)));
            Assert.All(entries, entry => Assert.True(
                result.Units.SelectMany(unit => unit.Draws).Where(draw => draw.Entry == entry).Sum(draw => draw.Models)
                    <= entry.Configuration.PhysicalModelCount()));
            buildable += result.IsBuildable ? 1 : 0;
        }

        // Both outcomes must occur, or the rounds above prove little.
        Assert.InRange(buildable, Rounds / 20, Rounds * 19 / 20);
    }

    [Fact]
    public async Task Check_EveryModelButNoLeader_IsNotCovered()
    {
        CollectionEntry box = await BoxWithCommandPinned(models: 20, present: false);
        UnitConfiguration block = await SpearmenBlock(models: 20, choice: "Shields");
        block.HasChampion = true;

        CollectionCheckResult result = _matcher.Check(await SpearmenList(block), CollectionOf(box));

        UnitCoverage coverage = result.Units[0];
        Assert.False(coverage.IsCovered);
        Assert.Equal(20, coverage.ModelsSupplied);
        Assert.Equal(["needs a Leader"], coverage.ShortfallTexts);
    }

    [Fact]
    public async Task Check_FittingModelsTakenAndOthersPinnedElsewhere_NamesBothReasons()
    {
        ArmyList list = await SpearmenList(
            await SpearmenBlock(models: 10, choice: "Shields"),
            await SpearmenBlock(models: 10, choice: "Shields"));

        CollectionCheckResult result = _matcher.Check(list, CollectionOf(
            await SpearmenEntry(models: 10),
            await SpearmenEntry(models: 10, pinnedChoice: "pikes")));

        Assert.True(result.Units[0].IsCovered);
        Assert.Equal(
            "10 models short: needs Shields, but 10 are pinned to Pikes; the rest are used by other units",
            Assert.Single(result.Units[1].ShortfallTexts));
    }

    [Fact]
    public async Task Check_CommandGearPinnedWhereThereIsNone_ChangesNothing()
    {
        Unit crossbowmen = await UnitNamed(FactionKey.TheEmpire, "Crossbowmen");
        UnitConfiguration owned = WithFullCommand(new UnitConfiguration(crossbowmen) { ModelCount = 10 });
        CollectionEntry entry = new() { Faction = FactionKey.TheEmpire, Configuration = owned };
        entry.Pins.CommandUpgrades = true;
        UnitConfiguration block = WithFullCommand(new UnitConfiguration(crossbowmen) { ModelCount = 10 });

        CollectionCheckResult result = _matcher.Check(await SpearmenList(block), CollectionOf(entry));

        Assert.True(result.IsBuildable);
    }

    /// <summary>A "choose any" group is one pin: the whole set of picks must match.</summary>
    [Theory]
    [InlineData(new[] { 0, 1 }, true)]
    [InlineData(new[] { 1, 0 }, true)]
    [InlineData(new[] { 0 }, false)]
    public async Task Check_ChooseAnyGroupPinned_NeedsTheSameSetOfPicks(int[] listPicks, bool expected)
    {
        Unit warriors = await UnitNamed(FactionKey.Dwarfs, "Warriors");
        (int optionIndex, _) = FindChoice(warriors, "equipment", "Shields");
        CollectionEntry entry = new() { Faction = FactionKey.Dwarfs, Configuration = new UnitConfiguration(warriors) { ModelCount = 20 } };
        entry.Configuration.SelectedMultiUpgrades[optionIndex] = [0, 1];
        entry.Pins.OptionIndices.Add(optionIndex);
        UnitConfiguration block = new(warriors) { ModelCount = 20 };
        block.SelectedMultiUpgrades[optionIndex] = listPicks.ToList();

        CollectionCheckResult result = _matcher.Check(ListOf(FactionKey.Dwarfs, [block]), CollectionOf(entry));

        Assert.Equal(expected, result.IsBuildable);
        Assert.Equal("Shields & Great weapons", entry.Configuration.DescribeChoicesIn(optionIndex));
        if (!expected)
        {
            Assert.Contains("needs Shields, but 20 are pinned to Shields & Great weapons", Assert.Single(result.Units[0].ShortfallTexts));
        }
    }

    [Fact]
    public async Task Check_UpgradeGroupAndFlatUpgradePinned_AreNamedByWhatTheyBuy()
    {
        Unit beastlord = await UnitNamed(FactionKey.Beastmen, "Beastlord");
        List<UnitOption> options = beastlord.Options.ToList();
        int markOptionIndex = options.FindIndex(option => option.Type == "upgrade" && option.SubOptions is { Count: > 0 });
        int ambushersOptionIndex = options.FindIndex(option => option.Upgrade == "Ambushers");
        CollectionEntry entry = new() { Faction = FactionKey.Beastmen, Configuration = new UnitConfiguration(beastlord) };
        entry.Configuration.SelectedUpgrades[markOptionIndex] = 0;
        entry.Configuration.SelectedUpgrades[ambushersOptionIndex] = 0;
        entry.Pins.OptionIndices.Add(markOptionIndex);
        UnitConfiguration unmarked = new(beastlord);

        CollectionCheckResult result = _matcher.Check(ListOf(FactionKey.Beastmen, [unmarked]), CollectionOf(entry));

        Assert.Equal("Ambushers", entry.Configuration.DescribeChoicesIn(ambushersOptionIndex));
        Assert.Equal("1 model short: needs none, but 1 is pinned to Mark of Khorne", Assert.Single(result.Units[0].ShortfallTexts));
    }

    [Fact]
    public async Task DescribeChoicesIn_OptionTheUnitNoLongerHas_SaysSo()
    {
        UnitConfiguration spearmen = (await SpearmenEntry(models: 10)).Configuration;
        spearmen.SelectedUpgrades[999] = 0;

        Assert.Equal("an option the unit no longer has", spearmen.DescribeChoicesIn(999));
    }

    private static UnitConfiguration WithFullCommand(UnitConfiguration block)
    {
        block.HasChampion = true;
        block.HasStandardBearer = true;
        block.HasMusician = true;
        return block;
    }

    private static async Task<CollectionEntry> BoxWithCommandPinned(int models, bool present, string? pinnedChoice = null)
    {
        CollectionEntry box = await SpearmenEntry(models, pinnedChoice);
        box.Configuration.HasChampion = present;
        box.Configuration.HasStandardBearer = present;
        box.Configuration.HasMusician = present;
        box.Pins.Champion = true;
        box.Pins.StandardBearer = true;
        box.Pins.Musician = true;
        return box;
    }

    internal static Collection CollectionOf(params CollectionEntry[] entries)
    {
        Collection collection = new() { System = GameSystems.War };
        collection.Entries.AddRange(entries);
        return collection;
    }

    internal static async Task<CollectionEntry> SpearmenEntry(int models, string? pinnedChoice = null)
    {
        Unit unit = await UnitNamed(FactionKey.TheEmpire, Spearmen);
        UnitConfiguration configuration = new(unit) { ModelCount = models };
        CollectionEntry entry = new() { Faction = FactionKey.TheEmpire, Configuration = configuration };
        if (pinnedChoice is not null)
        {
            (int optionIndex, int choiceIndex) = FindChoice(unit, "equipment", pinnedChoice);
            configuration.SelectedUpgrades[optionIndex] = choiceIndex;
            entry.Pins.OptionIndices.Add(optionIndex);
        }

        return entry;
    }

    private static async Task<UnitConfiguration> SpearmenBlock(int models, string choice)
    {
        Unit unit = await UnitNamed(FactionKey.TheEmpire, Spearmen);
        UnitConfiguration block = new(unit) { ModelCount = models };
        (int optionIndex, int choiceIndex) = FindChoice(unit, "equipment", choice);
        block.SelectedUpgrades[optionIndex] = choiceIndex;
        return block;
    }

    private static Task<ArmyList> SpearmenList(params UnitConfiguration[] units)
    {
        return Task.FromResult(ListOf(FactionKey.TheEmpire, units));
    }

    internal static async Task<CollectionEntry> ScarVeteranEntry(string? mount, bool pinMount)
    {
        UnitConfiguration configuration = await ScarVeteranUnit(mount);
        CollectionEntry entry = new() { Faction = FactionKey.Lizardmen, Configuration = configuration };
        if (pinMount)
        {
            (int mountOptionIndex, _) = FindChoice(configuration.ResolvedUnit, "mount", "Cold One");
            entry.Pins.OptionIndices.Add(mountOptionIndex);
        }

        return entry;
    }

    private static async Task<UnitConfiguration> ScarVeteranUnit(string? mount)
    {
        Unit unit = await UnitNamed(FactionKey.Lizardmen, ScarVeteran);
        UnitConfiguration character = new(unit);
        if (mount is not null)
        {
            (int optionIndex, int choiceIndex) = FindChoice(unit, "mount", mount);
            character.SelectedUpgrades[optionIndex] = choiceIndex;
        }

        return character;
    }

    private static Task<ArmyList> LizardmenList(params UnitConfiguration[] units)
    {
        return Task.FromResult(ListOf(FactionKey.Lizardmen, units));
    }

    private static ArmyList ListOf(FactionKey faction, UnitConfiguration[] units)
    {
        ArmyList list = new() { Faction = faction, PointsTarget = 2000 };
        list.Units.AddRange(units);
        return list;
    }
}
