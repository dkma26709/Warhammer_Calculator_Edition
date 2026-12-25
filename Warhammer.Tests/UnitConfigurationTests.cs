using Warhammer.Calculator;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;
using Warhammer.Services;

namespace Warhammer.Tests;

public class UnitConfigurationTests
{
    private static Unit MakeUnit(
        string name = "Test Unit",
        string troopType = "Infantry",
        int m = 4, int ws = 4, int bs = 3, int s = 3, int t = 3, int w = 1, int i = 3, int a = 1, int ld = 7,
        double? points = 8,
        string? equipment = "Hand weapon",
        string? specialRules = null,
        string? unitSize = "10+",
        string? baseSize = "25x25",
        ProfileEntry? mountProfile = null,
        List<UnitOption>? options = null)
        => TestHelpers.MakeUnit(name, troopType, m, ws, bs, s, t, w, i, a, ld, points,
            equipment, specialRules, unitSize, baseSize, mountProfile, options);

    [Fact]
    public void TotalAttacks_BasicInfantry_10Models_Frontage5()
    {
        var unit = MakeUnit(a: 1, unitSize: "10+");
        var config = new UnitConfiguration(unit) { ModelCount = 10, Frontage = 5 };
        // 5 front rank + 5 support (1 support rank, 1 attack each)
        Assert.Equal(10, config.TotalAttacks(false, 1));
    }

    [Fact]
    public void TotalAttacks_WithFrenzy_DoublesBaseAttacks()
    {
        var unit = MakeUnit(a: 1, specialRules: "Frenzy");
        var config = new UnitConfiguration(unit) { ModelCount = 10, Frontage = 5 };
        // Frenzy +1A: each model has 2 attacks
        // 5 front * 2 = 10, 5 support * min(2, 1) = 5
        Assert.Equal(15, config.TotalAttacks(false, 1));
    }

    [Fact]
    public void TotalAttacks_NoChampionBonus()
    {
        var unit = MakeUnit(a: 1);
        var config = new UnitConfiguration(unit) { ModelCount = 10, Frontage = 5, HasChampion = true };
        // Champion does NOT add +1 attack in WAP
        // 5 front * 1 = 5, 5 support * 1 = 5
        Assert.Equal(10, config.TotalAttacks(false, 1));
    }

    [Fact]
    public void RankBonus_20Models_Frontage5_Equals3()
    {
        var unit = MakeUnit(unitSize: "20+");
        var config = new UnitConfiguration(unit) { ModelCount = 20, Frontage = 5 };
        // 20/5 = 4 ranks, rank bonus = 4-1 = 3 (capped at 3)
        Assert.Equal(3, config.RankBonus);
    }

    [Fact]
    public void RankBonus_15Models_Frontage5_Equals2()
    {
        var unit = MakeUnit(unitSize: "15+");
        var config = new UnitConfiguration(unit) { ModelCount = 15, Frontage = 5 };
        // 15/5 = 3 ranks, rank bonus = 3-1 = 2
        Assert.Equal(2, config.RankBonus);
    }

    [Fact]
    public void RankBonus_CappedAt3()
    {
        var unit = MakeUnit(unitSize: "30+");
        var config = new UnitConfiguration(unit) { ModelCount = 30, Frontage = 5 };
        // 30/5 = 6 ranks, rank bonus = min(5, 3) = 3
        Assert.Equal(3, config.RankBonus);
    }

    [Fact]
    public void RankBonus_BelowMinWidth_ReturnsZero()
    {
        var unit = MakeUnit(); // Infantry, MinRankWidth = 5
        var config = new UnitConfiguration(unit) { ModelCount = 9, Frontage = 3 };
        // Frontage 3 < Infantry min width 5 → no rank bonus
        Assert.Equal(0, config.RankBonus);
    }

    // COMPLETE RANKS: a rear rank of five Infantry counts, so 26 seven wide (7·7·7·5) get +3, 25 (7·7·7·4) +2.
    [Theory]
    [InlineData(30, 3)]
    [InlineData(27, 3)]
    [InlineData(26, 3)]
    [InlineData(25, 2)]
    [InlineData(20, 2)]
    [InlineData(19, 2)]
    [InlineData(18, 1)]
    [InlineData(12, 1)]
    [InlineData(11, 0)]
    public void RankBonus_Infantry_Frontage7_CountsARearRankOfFive(int models, int bonus)
    {
        var config = new UnitConfiguration(MakeUnit(unitSize: "10+")) { ModelCount = models, Frontage = 7 };
        Assert.Equal(bonus, config.RankBonus);
    }

    [Fact]
    public void CompleteRanks_Infantry_Frontage7_CountsARearRankOfFive()
    {
        var config = new UnitConfiguration(MakeUnit(unitSize: "10+")) { ModelCount = 27, Frontage = 7 };
        Assert.Equal(4, config.CompleteRanks(27));
        Assert.Equal(3, config.CompleteRanks(19));
    }

    // Five wide no incomplete rear rank holds five models: 24 form four ranks, as before.
    [Fact]
    public void RankBonus_Infantry_24Models_Frontage5_Equals3()
    {
        var config = new UnitConfiguration(MakeUnit(unitSize: "20+")) { ModelCount = 24, Frontage = 5 };
        Assert.Equal(3, config.RankBonus);
        Assert.Equal(4, config.CompleteRanks(24));
    }

    // Monstrous Infantry need three for a complete rank: 8 Bulls three wide (3·3·2) form two.
    [Theory]
    [InlineData(9, 2)]
    [InlineData(8, 1)]
    [InlineData(6, 1)]
    [InlineData(5, 0)]
    public void RankBonus_MonstrousInfantry_Frontage3(int models, int bonus)
    {
        var config = new UnitConfiguration(MakeUnit(troopType: "Monstrous Infantry", unitSize: "3+", baseSize: "40x40"))
            { ModelCount = models, Frontage = 3 };
        Assert.Equal(bonus, config.RankBonus);
    }

    // EXTRA RANKS: a unit that charged this turn claims at most +2.
    [Fact]
    public void RankBonusFor_ACharge_CapsAt2()
    {
        var config = new UnitConfiguration(MakeUnit(unitSize: "20+")) { ModelCount = 20, Frontage = 5 };
        Assert.Equal(2, config.RankBonusFor(charging: true));
        Assert.Equal(3, config.RankBonusFor(charging: false));
    }

    // ─── Complete ranks (Steadfast) ──────────────────────────────

    [Fact]
    public void CompleteRanks_Infantry_20Models_Frontage5_Counts4()
    {
        var config = new UnitConfiguration(MakeUnit(unitSize: "20+")) { ModelCount = 20, Frontage = 5 };
        Assert.Equal(4, config.CompleteRanks(20));
    }

    // A type with no ranks in core-rules.json counts none, at any model count: a 3-model unit of
    // Grimhorn Rhinox Riders, frontage 1, used to count 3.
    [Theory]
    [InlineData(FactionKey.HighElves, "Flamespyre Phoenix", 1)]
    [InlineData(FactionKey.OgreKingdoms, "Grimhorn Rhinox Riders", 3)]
    [InlineData(FactionKey.Skaven, "Plague Furnace", 1)]
    [InlineData(FactionKey.Dwarfs, "Bolt Thrower", 1)]
    public async Task CompleteRanks_ATypeThatFormsNoRanks_CountsNone(FactionKey faction, string name, int models)
    {
        var units = await TestHelpers.Repo.GetUnitsAsync(faction);
        var config = new UnitConfiguration(units.Single(u => u.Name == name)) { ModelCount = models };

        Assert.False(config.TroopType.FormsRanks);
        Assert.Equal(1, config.Frontage);
        Assert.Equal(0, config.CompleteRanks(models));
    }

    // Narrower than a complete rank counts no ranks, as for the rank bonus: 20 Infantry four wide.
    [Fact]
    public void CompleteRanks_Infantry_20Models_Frontage4_CountsNone()
    {
        var config = new UnitConfiguration(MakeUnit(unitSize: "20+")) { ModelCount = 20, Frontage = 4 };
        Assert.Equal(0, config.CompleteRanks(20));
    }

    // A lone character stands at frontage 1, no complete rank of its type: against a Monster's 0
    // it must not count 1 and be Steadfast.
    [Theory]
    [InlineData(FactionKey.Dwarfs, "King")]
    [InlineData(FactionKey.TombKings, "Settra the Imperishable")]
    public async Task CompleteRanks_ALoneCharacter_CountsNone(FactionKey faction, string name)
    {
        var units = await TestHelpers.Repo.GetUnitsAsync(faction);
        var character = new UnitConfiguration(units.Single(u => u.Name == name)) { ModelCount = 1 };

        Assert.True(character.TroopType.FormsRanks);
        Assert.Equal(1, character.Frontage);
        Assert.Equal(0, character.CompleteRanks(1));
    }

    [Fact]
    public async Task CompleteRanks_ALoneChariot_CountsNone()
    {
        // Chariots form ranks three wide: one chariot is no complete rank.
        var units = await TestHelpers.Repo.GetUnitsAsync(FactionKey.HighElves);
        var chariot = new UnitConfiguration(units.Single(u => u.Name == "Tiranoc Chariot")) { ModelCount = 1 };

        Assert.True(chariot.TroopType.FormsRanks);
        Assert.Equal(0, chariot.CompleteRanks(1));
    }

    // ─── Steadfast ranks ─────────────────────────────────────────

    private static UnitConfiguration InfantryFiveWide(int models) =>
        new(MakeUnit(unitSize: "5+")) { ModelCount = models, Frontage = 5 };

    private static UnitConfiguration OgreBulls(int models) =>
        new(MakeUnit(troopType: "Monstrous Infantry", specialRules: "Ogre Charge", unitSize: "3+", baseSize: "40x40"))
            { ModelCount = models, Frontage = 3 };

    private static readonly ProfileEntry Warhorse = new() { Name = "Warhorse", M = 8, WS = 3, S = 3, T = 3, W = 1, I = 3, A = 1 };

    private static UnitConfiguration Knights(int models, int frontage, bool lance = true, int a = 1) =>
        new(MakeUnit(troopType: "Cavalry", a: a, specialRules: lance ? "Lance Formation" : null, unitSize: "3+",
            baseSize: "25x50", mountProfile: Warhorse)) { ModelCount = models, Frontage = frontage };

    // As BreakTestResolver compares them: the loser's figure must beat the winner's.
    private static bool Steadfast(UnitConfiguration loser, bool loserCharged, UnitConfiguration winner, bool winnerCharged) =>
        loser.SteadfastRanks(loser.ModelCount, loserCharged, testing: true)
            > winner.SteadfastRanks(winner.ModelCount, winnerCharged, testing: false);

    [Theory]
    [InlineData(5, 0)]
    [InlineData(10, 1)]
    [InlineData(15, 2)]
    [InlineData(20, 3)]
    public void SteadfastRanks_Infantry_CountRanksAfterTheFirst(int models, int ranks)
    {
        var infantry = InfantryFiveWide(models);
        Assert.Equal(ranks, infantry.SteadfastRanks(models, charging: false, testing: true));
        Assert.Equal(ranks, infantry.SteadfastRanks(models, charging: true, testing: true));
    }

    // STEADFAST: "a higher number of complete ranks after the first than all individual enemy units".
    [Fact]
    public void Steadfast_ComparesRanksAfterTheFirst()
    {
        var monster = new UnitConfiguration(MakeUnit(troopType: "Monster", unitSize: "1+")) { ModelCount = 1, Frontage = 1 };
        Assert.Equal(0, monster.SteadfastRanks(1, charging: false, testing: false));

        Assert.False(Steadfast(InfantryFiveWide(5), false, monster, false));
        Assert.True(Steadfast(InfantryFiveWide(10), false, monster, false));
        Assert.True(Steadfast(InfantryFiveWide(20), false, InfantryFiveWide(15), false));
        Assert.False(Steadfast(InfantryFiveWide(15), false, InfantryFiveWide(15), false));
    }

    // OGRE CHARGE: one more rank for Steadfast in a turn they charge, testing or as the winner.
    [Fact]
    public void SteadfastRanks_OgreCharge_AddsARankOnTheCharge()
    {
        var bulls = OgreBulls(9);
        Assert.Equal(3, bulls.SteadfastRanks(9, charging: true, testing: true));
        Assert.Equal(2, bulls.SteadfastRanks(9, charging: false, testing: true));
        Assert.True(Steadfast(bulls, true, InfantryFiveWide(15), false));
        Assert.False(Steadfast(bulls, false, InfantryFiveWide(15), false));

        var sixBulls = OgreBulls(6);
        Assert.Equal(2, sixBulls.SteadfastRanks(6, charging: true, testing: false));
        Assert.False(Steadfast(InfantryFiveWide(15), false, sixBulls, true));
        Assert.True(Steadfast(InfantryFiveWide(15), false, sixBulls, false));
    }

    // THE LANCE FORMATION: on the charge its own ranks after the first count double, not the figure an enemy must beat.
    [Fact]
    public void SteadfastRanks_LanceFormation_DoublesItsOwnOnTheCharge()
    {
        var lance = Knights(9, frontage: 3);
        Assert.Equal(4, lance.SteadfastRanks(9, charging: true, testing: true));
        Assert.Equal(2, lance.SteadfastRanks(9, charging: false, testing: true));
        Assert.Equal(2, lance.SteadfastRanks(9, charging: true, testing: false));

        Assert.True(Steadfast(lance, true, InfantryFiveWide(20), false));
        Assert.False(Steadfast(lance, false, InfantryFiveWide(20), false));
        Assert.False(Steadfast(InfantryFiveWide(15), false, lance, true));
    }

    [Fact]
    public void SteadfastRanks_LanceFormation_FiveWide_DoesNotDouble()
    {
        var knights = Knights(10, frontage: 5);
        Assert.False(knights.InLanceFormation);
        Assert.Equal(1, knights.SteadfastRanks(10, charging: true, testing: true));
    }

    // ─── Lance Formation ─────────────────────────────────────────

    // In formation, at most three wide, knights count ranks with Monstrous Cavalry's width of three.
    [Theory]
    [InlineData(9, 3, true, true, 3, 2)]
    [InlineData(9, 3, false, false, 0, 0)]
    [InlineData(9, 4, true, false, 0, 0)]
    [InlineData(10, 5, true, false, 2, 1)]
    public void LanceFormation_CountsRanksThreeWide(
        int models, int frontage, bool lance, bool inFormation, int completeRanks, int bonus)
    {
        var knights = Knights(models, frontage, lance);
        Assert.Equal(inFormation, knights.InLanceFormation);
        Assert.Equal(completeRanks, knights.CompleteRanks(models));
        Assert.Equal(bonus, knights.RankBonus);
    }

    // A troop type built without the lance width falls back to its own, not to a width of 0 that counts any rear rank.
    [Fact]
    public void LanceFormation_WithoutALanceWidth_CountsWithTheTypesOwn()
    {
        var unit = MakeUnit(troopType: "Cavalry", specialRules: "Lance Formation", unitSize: "3+", baseSize: "25x50",
            mountProfile: Warhorse);
        var bare = unit with { BaseModel = unit.BaseModel with { TroopType = unit.BaseModel.TroopType with { LanceFormationRankWidth = 0 } } };
        var knights = new UnitConfiguration(bare) { ModelCount = 9, Frontage = 3 };

        Assert.True(knights.InLanceFormation);
        Assert.Equal(0, knights.CompleteRanks(9));
    }

    // On the charge in formation: Fight in Extra Ranks (1) and up to 2 supporting attacks per rider.
    [Fact]
    public void TotalAttacks_LanceFormation_OnlyChargingInFormation()
    {
        // A3 riders three wide: 3 × 3 in front, then two supporting ranks of 3 at 2 each.
        Assert.Equal(9 + 2 * 3 * 2, Knights(9, frontage: 3, a: 3).TotalAttacks(isCharging: true, combatRound: 1));
        // Not charging: one supporting rank at the Cavalry rider's 1.
        Assert.Equal(9 + 3 * 1, Knights(9, frontage: 3, a: 3).TotalAttacks(isCharging: false, combatRound: 1));
        // Charging five wide, out of formation: 5 × 3 in front and one supporting rank at 1.
        Assert.Equal(15 + 5 * 1, Knights(10, frontage: 5, a: 3).TotalAttacks(isCharging: true, combatRound: 1));
    }

    // ─── A "*" in A is not a "–" ─────────────────────────────────

    [Fact]
    public async Task TotalAttacks_AGiantsStarredA_StillMakesOne()
    {
        // The Giant prints A "*" beside WS 3, read as null like a "–": it still strikes once a model.
        var units = await TestHelpers.Repo.GetUnitsAsync(FactionKey.OrcsAndGoblins);
        var giant = new UnitConfiguration(units.Single(u => u.Name == "Giant")) { ModelCount = 1, Frontage = 1 };

        Assert.Null(giant.PrimaryProfile.A);
        Assert.Equal(3, giant.PrimaryProfile.WS);
        Assert.Equal(1, giant.TotalAttacks(isCharging: false, combatRound: 2));
    }

    [Fact]
    public async Task TotalAttacks_AWarAltarOfSigmar_MakesNone()
    {
        // WS and A "–", no crew named: the altar strikes nothing, its Warhorse fights as the second attack.
        var units = await TestHelpers.Repo.GetUnitsAsync(FactionKey.TheEmpire);
        var altar = new UnitConfiguration(units.Single(u => u.Name == "War Altar of Sigmar")) { ModelCount = 1, Frontage = 1 };

        Assert.Null(altar.PrimaryProfile.A);
        Assert.Null(altar.PrimaryProfile.WS);
        Assert.False(altar.CrewFightsAsRider);
        Assert.Equal(0, altar.TotalAttacks(isCharging: false, combatRound: 2));
    }

    [Fact]
    public void MountAttacks_Cavalry_FrontRankOnly()
    {
        var mount = new ProfileEntry { Name = "Warhorse", M = 8, WS = 3, BS = 0, S = 3, T = 3, W = 1, I = 3, A = 1, Ld = 5 };
        var unit = MakeUnit(troopType: "Cavalry", unitSize: "5+", mountProfile: mount);
        var config = new UnitConfiguration(unit) { ModelCount = 5, Frontage = 5 };
        // 5 front * 1A = 5 mount attacks, no support (only 1 rank)
        Assert.Equal(5, config.MountAttacks());
    }

    [Fact]
    public void MountAttacks_Cavalry_WithSupportRank()
    {
        var mount = new ProfileEntry { Name = "Warhorse", M = 8, WS = 3, BS = 0, S = 3, T = 3, W = 1, I = 3, A = 1, Ld = 5 };
        var unit = MakeUnit(troopType: "Cavalry", unitSize: "10+", mountProfile: mount);
        var config = new UnitConfiguration(unit) { ModelCount = 10, Frontage = 5 };
        // 5 front * 1A = 5; WAR mounts make no supporting attacks, so the second rank adds none
        Assert.Equal(5, config.MountAttacks());
    }

    [Fact]
    public void MountAttacks_MonstrousCavalry_WithSupportRank()
    {
        var mount = new ProfileEntry { Name = "Monster", M = 7, WS = 3, BS = 0, S = 4, T = 4, W = 3, I = 2, A = 2, Ld = 5 };
        var unit = MakeUnit(troopType: "Monstrous Cavalry", unitSize: "6+", mountProfile: mount);
        var config = new UnitConfiguration(unit) { ModelCount = 6, Frontage = 3 };
        // 3 front * 2A = 6; WAR mounts make no supporting attacks, so the second rank adds none
        Assert.Equal(6, config.MountAttacks());
    }

    [Fact]
    public void MountAttacks_NonSplitProfile_ReturnsZero()
    {
        var unit = MakeUnit(troopType: "Infantry");
        var config = new UnitConfiguration(unit) { ModelCount = 10, Frontage = 5 };
        Assert.Equal(0, config.MountAttacks());
    }

    [Fact]
    public void ResolveProfiles_SingleProfile_NullSecond()
    {
        var unit = MakeUnit();
        var (primary, second) = UnitConfiguration.ResolveProfiles(unit.RawEntry);
        Assert.NotNull(primary);
        Assert.Null(second);
    }

    [Fact]
    public void ResolveProfiles_TwoProfiles_PrimaryHasPoints()
    {
        var p1 = new ProfileEntry { Name = "Rider", Points = 10 };
        var p2 = new ProfileEntry { Name = "Mount" };
        var unit = new UnitEntry { Name = "Cavalry", Profiles = [p1, p2], TroopType = "Cavalry" };
        var (primary, second) = UnitConfiguration.ResolveProfiles(unit);
        Assert.Equal("Rider", primary.Name);
        Assert.Equal("Mount", second!.Name);
    }

    [Fact]
    public void ParseBaseWidthMm_Standard()
    {
        Assert.Equal(25, UnitConfiguration.ParseBaseWidthMm("25x25"));
        Assert.Equal(50, UnitConfiguration.ParseBaseWidthMm("50x50"));
    }

    [Fact]
    public void ParseBaseWidthMm_MultipleOptions_TakesFirst()
    {
        Assert.Equal(50, UnitConfiguration.ParseBaseWidthMm("50x50, 60x60 or 75x75"));
    }

    [Fact]
    public void ParseBaseWidthMm_Null_DefaultsTo25()
    {
        Assert.Equal(25, UnitConfiguration.ParseBaseWidthMm(null));
    }

    [Fact]
    public void ParseMinUnitSize_Standard()
    {
        Assert.Equal(10, UnitConfiguration.ParseMinUnitSize("10+"));
        Assert.Equal(5, UnitConfiguration.ParseMinUnitSize("5+"));
    }

    [Fact]
    public void ParseMinUnitSize_Null_DefaultsTo1()
    {
        Assert.Equal(1, UnitConfiguration.ParseMinUnitSize(null));
    }

    [Fact]
    public void TotalAttacks_WithWeaponExtraAttacks()
    {
        var unit = MakeUnit(a: 1);
        var config = new UnitConfiguration(unit) { ModelCount = 10, Frontage = 5 };
        // +1 attack from weapon (Two Hand Weapons)
        // 5 front * 2 = 10, 5 support * min(2, 1) = 5
        Assert.Equal(15, config.TotalAttacks(false, 1, weaponExtraAttacks: 1));
    }

    [Fact]
    public void TotalAttacks_WithWeaponFiER()
    {
        var unit = MakeUnit(a: 1, unitSize: "20+");
        var config = new UnitConfiguration(unit) { ModelCount = 20, Frontage = 5 };
        // Without FiER: 5 front + 5 support (1 rank) = 10
        Assert.Equal(10, config.TotalAttacks(false, 1));
        // With weapon FiER(1): 5 front + 10 support (2 ranks) = 15
        Assert.Equal(15, config.TotalAttacks(false, 1, weaponFiER: 1));
    }

    // SUPPORTING ATTACKS: a model directly behind a fighting one supports, so an incomplete rear rank does too.
    // Gorgers' A4 + Frenzy three wide: 3 × 5 in front, then up to Monstrous Infantry's 3 for each model behind.
    [Theory]
    [InlineData(3, 15)]
    [InlineData(4, 18)]
    [InlineData(5, 21)]
    public void TotalAttacks_AnIncompleteRearRankSupports(int models, int attacks)
    {
        var gorgers = new UnitConfiguration(MakeUnit(troopType: "Monstrous Infantry", a: 4, specialRules: "Frenzy",
            unitSize: "1+", baseSize: "40x40")) { ModelCount = models, Frontage = 3 };
        Assert.Equal(attacks, gorgers.TotalAttacks(isCharging: false, combatRound: 1));
    }

    // Only the second rank supports without Fight in Extra Ranks: 13 five wide make 5 + 5, with it 5 + 8.
    [Theory]
    [InlineData(8, null, 8)]
    [InlineData(13, null, 10)]
    [InlineData(13, "Fight in Extra Ranks (1)", 13)]
    public void TotalAttacks_SupportingModelsStopAtTheSupportingRanks(int models, string? rules, int attacks)
    {
        var infantry = new UnitConfiguration(MakeUnit(a: 1, specialRules: rules, unitSize: "5+")) { ModelCount = models, Frontage = 5 };
        Assert.Equal(attacks, infantry.TotalAttacks(isCharging: false, combatRound: 1));
    }

    [Theory]
    [InlineData(3, 1, 0)]
    [InlineData(8, 1, 3)]
    [InlineData(13, 0, 0)]
    [InlineData(13, 1, 5)]
    [InlineData(13, 2, 8)]
    public void SupportingModels_CountsTheModelsBehindTheFightingRank(int models, int supportRanks, int supporting)
    {
        var unit = new UnitConfiguration(MakeUnit(unitSize: "1+")) { ModelCount = models, Frontage = 5 };
        Assert.Equal(supporting, unit.SupportingModels(supportRanks));
    }

    // WAR's split profiles: "use the highest Weapon Skill, Toughness and Wounds value from either the rider or the mount".
    [Fact]
    public void BestW_IsTheHigherOfRiderAndMount()
    {
        var dragon = new ProfileEntry { Name = "Dragon", M = 6, WS = 6, S = 7, T = 6, W = 6, I = 3, A = 4 };
        var ridden = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Monster", w: 3, unitSize: "1",
            mountProfile: dragon, mount: "Dragon")) { ModelCount = 1, Frontage = 1 };
        var onFoot = new UnitConfiguration(MakeUnit(w: 3, unitSize: "1")) { ModelCount = 1, Frontage = 1 };

        Assert.Equal(6, ridden.BestW);
        Assert.Equal(3, onFoot.BestW);
    }

    // ─── Wounds and Initiative bonuses (#105) ────────────────────

    private static UnitModifier Bonus(int? wounds = null, int? initiative = null) =>
        new() { Label = "Item", Source = "Manual", WoundsBonus = wounds, InitiativeBonus = initiative };

    // A custom modifier's +1 Wound is the rider's and the mount's alike (WAR's Cavalry notes); a split profile takes the higher.
    [Theory]
    [InlineData(null, 4)]  // on foot
    [InlineData(6, 7)]     // the rider's 4 below its mount's 7
    [InlineData(2, 4)]     // the rider's 4 above its mount's 3
    public void BestW_AddsTheWoundsBonusToRiderAndMount(int? mountW, int expected)
    {
        var mount = mountW is int w ? new ProfileEntry { Name = "Dragon", M = 6, WS = 6, S = 7, T = 6, W = w, I = 3, A = 4 } : null;
        var unit = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Monster", w: 3, unitSize: "1",
            mountProfile: mount, mount: mount?.Name)) { ModelCount = 1, Frontage = 1 };
        unit.Modifiers.Add(Bonus(wounds: 1));

        Assert.Equal(expected, unit.BestW);
    }

    // A Wounds penalty never fields a slain model: W1 less 1 or 2 is still W1, so the unit can lose models.
    [Theory]
    [InlineData(-1)]
    [InlineData(-2)]
    public void BestW_IsAtLeastOne(int penalty)
    {
        var unit = new UnitConfiguration(TestHelpers.MakeUnit(w: 1)) { ModelCount = 10, Frontage = 5 };
        unit.Modifiers.Add(Bonus(wounds: penalty));

        Assert.Equal(1, unit.BestW);
    }

    // Unit Strength per Wound follows the raised Wounds: a W3 Monster's 2 per Wound is 6, and 8 at W4.
    [Fact]
    public void UnitStrengthPerModel_FollowsTheWoundsBonus()
    {
        var monster = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Monster", w: 3, unitSize: "1")) { ModelCount = 1, Frontage = 1 };
        Assert.Equal(6, monster.UnitStrengthPerModel);

        monster.Modifiers.Add(Bonus(wounds: 1));
        Assert.Equal(8, monster.UnitStrengthPerModel);
    }

    // CHARACTERISTIC TESTS take a talisman's Initiative bonus, but a weapon's bonuses "cannot be used for characteristic tests".
    [Fact]
    public void InitiativeForTests_TakesATalismansBonus_NotAMagicWeapons()
    {
        var unit = new UnitConfiguration(MakeUnit(name: "Captain", troopType: "Infantry (Character)", i: 3, unitSize: "1")) { ModelCount = 1, Frontage = 1 };
        unit.SelectedMagicItems.Add(new SelectedMagicItem { Name = "Talisman", Category = MagicItemCategories.Talisman, PointsCost = 10, Modifier = Bonus(initiative: 1) });
        unit.SelectedMagicItems.Add(new SelectedMagicItem { Name = "Blade", Category = MagicItemCategories.MagicWeapon, PointsCost = 10, Modifier = Bonus(initiative: 2) });
        unit.Modifiers.Add(Bonus(initiative: 1));

        Assert.Equal(5, unit.InitiativeForTests);
        // It strikes with every bonus, the magic weapon's included.
        Assert.Equal(7, CombatResolver.RiderInitiative(unit, CombatResolver.ResolveWeapon(unit, TestHelpers.Repo).Rules, false, false, 1));
    }

    // CHARACTERISTIC TESTS take the highest value, a faster mount's over the rider's; a custom modifier raises both (WAR's Cavalry notes).
    [Fact]
    public void InitiativeForTests_TakesTheHigherOfRiderAndMount()
    {
        var horse = new ProfileEntry { Name = "Warhorse", M = 8, WS = 3, S = 3, T = 3, W = 1, I = 5, A = 1 };
        var knight = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Cavalry", i: 3, unitSize: "5+", baseSize: "25x50",
            mountProfile: horse)) { ModelCount = 5, Frontage = 5 };
        knight.Modifiers.Add(Bonus(initiative: 1));
        Assert.Equal(6, knight.InitiativeForTests);

        knight.Modifiers.Add(Bonus(initiative: 2));
        Assert.Equal(8, knight.InitiativeForTests);
    }

    // MAGICAL ATTACKS: a selected magic weapon makes a character's attacks magical, not a rank-and-file unit's (its champion's).
    [Theory]
    [InlineData("Infantry (Character)", MagicItemCategories.MagicWeapon, true)]
    [InlineData("Infantry (Character)", MagicItemCategories.Talisman, false)]
    [InlineData("Infantry", MagicItemCategories.MagicWeapon, false)]
    public void MagicWeaponMakesAttacksMagical_OnlyForACharactersMagicWeapon(string troopType, string category, bool magical)
    {
        var unit = new UnitConfiguration(MakeUnit(troopType: troopType));
        unit.SelectedMagicItems.Add(new SelectedMagicItem { Name = "Item", Category = category, PointsCost = 10 });
        Assert.Equal(magical, unit.MagicWeaponMakesAttacksMagical);
    }

    [Fact]
    public void EffectiveStrength_BasicWeapon()
    {
        var unit = MakeUnit(s: 3);
        var config = new UnitConfiguration(unit);
        var weapon = new Weapon
        {
            Key = CloseCombatWeaponKey.HandWeapon, Name = "Hand Weapon",
            Strength = WeaponStrength.Parse("As user"), Rules = new ParsedWeaponRules(),
        };
        Assert.Equal(3, config.EffectiveStrength(weapon, false, 1));
    }

    [Fact]
    public void EffectiveStrength_PlusStrength()
    {
        var unit = MakeUnit(s: 4);
        var config = new UnitConfiguration(unit);
        var weapon = new Weapon
        {
            Key = CloseCombatWeaponKey.GreatWeapon, Name = "Great Weapon",
            Strength = WeaponStrength.Parse("+1"), Rules = new ParsedWeaponRules(),
        };
        Assert.Equal(5, config.EffectiveStrength(weapon, false, 2)); // no MB, round 2
    }

    [Fact]
    public void EffectiveStrength_UnitMightyBlow_FirstRound()
    {
        var unit = MakeUnit(s: 3, specialRules: "Mighty Blow (1)");
        var config = new UnitConfiguration(unit);
        var weapon = new Weapon
        {
            Key = CloseCombatWeaponKey.HandWeapon, Name = "Hand Weapon",
            Strength = WeaponStrength.Parse("As user"), Rules = new ParsedWeaponRules(),
        };
        Assert.Equal(4, config.EffectiveStrength(weapon, false, 1)); // round 1: +1 MB
        Assert.Equal(3, config.EffectiveStrength(weapon, false, 2)); // round 2: no MB
    }

    [Fact]
    public void EffectiveStrength_WeaponMightyBlow_IsCumulativeWithTheUnits()
    {
        var unit = MakeUnit(s: 3, specialRules: "Mighty Blow (1)");
        var config = new UnitConfiguration(unit);
        var weapon = new Weapon
        {
            Key = CloseCombatWeaponKey.Flail, Name = "Flail",
            Strength = WeaponStrength.Parse("As user"), Rules = new ParsedWeaponRules(),
        };
        // Unit MB=1 plus the flail's 2 — "cumulative with other sources of Mighty Blow"
        // (2.32 p63, 3.11 p64). This asserted 5 while the engine took the highest instead.
        Assert.Equal(6, config.EffectiveStrength(weapon, false, 1, weaponMightyBlow: 2));
    }

    [Fact]
    public void EffectiveArmourSave_NoArmour_Returns7()
    {
        var unit = MakeUnit(equipment: "Hand weapon");
        var config = new UnitConfiguration(unit);
        Assert.Equal(7, config.EffectiveArmourSave(3, 0, 0));
    }

    [Fact]
    public void EffectiveArmourSave_WithArmour()
    {
        var unit = MakeUnit(equipment: "Hand weapon, heavy armour, shield");
        var config = new UnitConfiguration(unit);
        // heavy armour +3, shield +1 → total modifier = 4, save = 7-4 = 3+
        Assert.Equal(3, config.EffectiveArmourSave(3, 0, 0));
    }

    [Fact]
    public void EffectiveArmourSave_StrengthModifier()
    {
        var unit = MakeUnit(equipment: "Hand weapon, heavy armour");
        var config = new UnitConfiguration(unit);
        // base save 4+, strength mod -1 → 5+
        Assert.Equal(5, config.EffectiveArmourSave(4, 0, -1));
    }

    [Fact]
    public void EffectiveArmourSave_WithNaturalArmour()
    {
        var unit = MakeUnit(specialRules: "Natural Armour (5+)");
        var config = new UnitConfiguration(unit);
        // Natural Armour (5+) → modifier = 7-5 = 2, save = 7-2 = 5+
        Assert.Equal(5, config.EffectiveArmourSave(3, 0, 0));
    }

    [Fact]
    public void EffectiveArmourSave_MinimumIs2Plus()
    {
        var unit = MakeUnit(equipment: "Hand weapon, heavy armour, shield", specialRules: "Natural Armour (4+)");
        var config = new UnitConfiguration(unit);
        // heavy armour +3, shield +1, natural armour 7-4=3 → total 7 → save = 7-7 = 0, clamped to 2
        Assert.Equal(2, config.EffectiveArmourSave(3, 0, 0));
    }

    // --- Equipment Upgrade Tests ---

    private static UnitOption MakeEquipmentOption(
        string action, List<OptionChoice> choices, string? replaces = null) =>
        new()
        {
            Type = "equipment",
            Action = action,
            Replaces = replaces,
            Choices = choices,
        };

    private static UnitOption MakeCommandOption(string role, double points) =>
        new()
        {
            Type = "command",
            Role = role,
            Points = points,
        };

    [Fact]
    public void ShieldUpgrade_AddsToEffectiveArmour()
    {
        var unit = MakeUnit(
            equipment: "Hand weapon, light armour",
            options:
            [
                MakeEquipmentOption("add",
                [
                    new OptionChoice { Name = ["shield"], Points = 1, PerModel = true }
                ])
            ]);

        var config = new UnitConfiguration(unit);
        Assert.DoesNotContain(ArmourKey.Shields, config.EffectiveArmour);

        config.SelectedUpgrades[0] = 0;
        Assert.Contains(ArmourKey.Shields, config.EffectiveArmour);
        Assert.Contains(ArmourKey.LightArmour, config.EffectiveArmour);
    }

    [Fact]
    public void ShieldUpgrade_ImprovesArmourSave()
    {
        var unit = MakeUnit(
            equipment: "Hand weapon, light armour",
            options:
            [
                MakeEquipmentOption("add",
                [
                    new OptionChoice { Name = ["shield"], Points = 1, PerModel = true }
                ])
            ]);

        var config = new UnitConfiguration(unit);

        // Without shield: light armour +1 → save 6+
        Assert.Equal(6, config.EffectiveArmourSave(3, 0, 0));

        // With shield: light armour +1 + shield +1 → save 5+
        config.SelectedUpgrades[0] = 0;
        Assert.Equal(5, config.EffectiveArmourSave(3, 0, 0));
    }

    [Fact]
    public void UpgradeCost_PerModel()
    {
        var unit = MakeUnit(
            options:
            [
                MakeEquipmentOption("add",
                [
                    new OptionChoice { Name = ["shield"], Points = 1, PerModel = true }
                ])
            ]);

        var config = new UnitConfiguration(unit) { ModelCount = 20 };
        Assert.Equal(0, config.UpgradeCost);

        config.SelectedUpgrades[0] = 0;
        Assert.Equal(20, config.UpgradeCost);
    }

    [Fact]
    public void UpgradeCost_FlatCost()
    {
        var unit = MakeUnit(
            options:
            [
                MakeEquipmentOption("add",
                [
                    new OptionChoice { Name = ["heavy armour"], Points = 9, PerModel = false }
                ])
            ]);

        var config = new UnitConfiguration(unit) { ModelCount = 20 };
        config.SelectedUpgrades[0] = 0;
        Assert.Equal(9, config.UpgradeCost);
    }

    [Fact]
    public void UpgradeCost_IncludedInTotalPoints()
    {
        var unit = MakeUnit(
            points: 8,
            options:
            [
                MakeEquipmentOption("add",
                [
                    new OptionChoice { Name = ["shield"], Points = 1, PerModel = true }
                ])
            ]);

        var config = new UnitConfiguration(unit) { ModelCount = 10 };
        Assert.Equal(80, config.TotalPointsCost); // 10 * 8 = 80

        config.SelectedUpgrades[0] = 0;
        Assert.Equal(90, config.TotalPointsCost); // 80 + 10 * 1 = 90
    }

    // ─── "Choose any" groups (multi-select) ──────────────────────

    private static UnitOption MakeChooseAnyOption(params OptionChoice[] choices) => new()
    {
        Type = "equipment",
        Action = "choose",
        Choices = [.. choices],
        Raw = "May choose any of the following:",
    };

    [Fact]
    public void ChooseAny_IsDetectedFromTheRawText()
    {
        Assert.True(MakeChooseAnyOption().AllowsMultipleChoices);
        Assert.True(new UnitOption { Raw = "Must choose at least one of the following:" }.AllowsMultipleChoices);
        Assert.False(new UnitOption { Raw = "May choose one of the following:" }.AllowsMultipleChoices);
        Assert.False(new UnitOption { Raw = null }.AllowsMultipleChoices);
    }

    [Fact]
    public void ChooseAny_CostsEverySelectedChoice()
    {
        // The Stegadon's book line: any of Stampede (10), Horns (20), Ancient (30).
        var unit = MakeUnit(points: 215, options:
        [
            MakeChooseAnyOption(
                new OptionChoice { Name = ["Unstoppable Stampede"], Points = 10 },
                new OptionChoice { Name = ["Sharpened Horns"], Points = 20 },
                new OptionChoice { Name = ["Ancient"], Points = 30 })
        ]);

        var config = new UnitConfiguration(unit) { ModelCount = 1 };
        config.SelectedMultiUpgrades[0] = [0, 1, 2];

        Assert.Equal(60, config.UpgradeCost);
        Assert.Equal(275, config.TotalPointsCost);
    }

    [Fact]
    public void ChooseAny_LegacySingleSelection_StillCounts()
    {
        // A save from before multi-select stored one pick in SelectedUpgrades.
        var unit = MakeUnit(points: 215, options:
        [
            MakeChooseAnyOption(
                new OptionChoice { Name = ["Unstoppable Stampede"], Points = 10 },
                new OptionChoice { Name = ["Ancient"], Points = 30 })
        ]);

        var config = new UnitConfiguration(unit) { ModelCount = 1 };
        config.SelectedUpgrades[0] = 1;

        Assert.Equal(30, config.UpgradeCost);
        Assert.Equal(new[] { 1 }, config.SelectedChoicesIn(0));
    }

    [Fact]
    public void ChooseAny_MultiEntrySupersedesTheLegacyOne()
    {
        var unit = MakeUnit(points: 215, options:
        [
            MakeChooseAnyOption(
                new OptionChoice { Name = ["Unstoppable Stampede"], Points = 10 },
                new OptionChoice { Name = ["Ancient"], Points = 30 })
        ]);

        var config = new UnitConfiguration(unit) { ModelCount = 1 };
        config.SelectedUpgrades[0] = 1;
        config.SelectedMultiUpgrades[0] = [0];

        // No double counting: the multi entry wins for its group.
        Assert.Equal(10, config.UpgradeCost);
    }

    [Fact]
    public void ChooseAny_EquipmentChoices_AllTakeEffect()
    {
        // Dwarf Warriors: "Must choose at least one of the following: shield, great weapon".
        var unit = MakeUnit(equipment: "Hand weapon", options:
        [
            new UnitOption
            {
                Type = "equipment",
                Action = "choose",
                Choices =
                [
                    new OptionChoice { Name = ["shield"], Points = 1, PerModel = true },
                    new OptionChoice { Name = ["great weapon"], Points = 2, PerModel = true },
                ],
                Raw = "Must choose at least one of the following:",
            }
        ]);

        var config = new UnitConfiguration(unit) { ModelCount = 10 };
        config.SelectedMultiUpgrades[0] = [0, 1];

        Assert.Contains(ArmourKey.Shields, config.EffectiveArmour);
        Assert.Contains(CloseCombatWeaponKey.GreatWeapon, config.EffectiveWeapons);
        Assert.Equal(30, config.UpgradeCost); // 10 × (1 + 2)
    }

    [Fact]
    public async Task ChooseAny_IsDetectedOnRealUnits()
    {
        var repo = TestHelpers.CreateRepository();

        // Dwarf Rangers: "May choose any of the following:" throwing axes, crossbows, great weapons.
        var rangers = (await repo.GetUnitsAsync(FactionKey.Dwarfs)).Single(u => u.Name == "Rangers");
        var group = rangers.Options!.Single(o => o.AllowsMultipleChoices);
        Assert.Equal(3, group.Choices!.Count);

        // The Stegadon's howdah-weapon replacement stays a one-of group.
        var stegadon = (await repo.GetUnitsAsync(FactionKey.Lizardmen)).Single(u => u.Name == "Stegadon");
        Assert.Single(stegadon.Options!, o =>
            o.IsAction(OptionAction.Replace) && !o.AllowsMultipleChoices && o.Replaces == "giant bow");
    }

    [Fact]
    public void ChooseAny_OnlyDeclaredGroupsAreMulti()
    {
        Assert.False(MakeEquipmentOption("choose",
        [
            new OptionChoice { Name = ["shield"], Points = 1 },
            new OptionChoice { Name = ["great weapon"], Points = 2 },
        ]).AllowsMultipleChoices);
    }

    [Fact]
    public void ChooseArmourUpgrade_OnlyOneSelectable()
    {
        var unit = MakeUnit(
            equipment: "Hand weapon, medium armour",
            options:
            [
                MakeEquipmentOption("choose",
                [
                    new OptionChoice { Name = ["heavy armour"], Points = 9, PerModel = false },
                    new OptionChoice { Name = ["shield"], Points = 3, PerModel = false }
                ])
            ]);

        var config = new UnitConfiguration(unit);

        // Select heavy armour
        config.SelectedUpgrades[0] = 0;
        Assert.Contains(ArmourKey.HeavyArmour, config.EffectiveArmour);
        Assert.DoesNotContain(ArmourKey.Shields, config.EffectiveArmour);

        // Switch to shield
        config.SelectedUpgrades[0] = 1;
        Assert.DoesNotContain(ArmourKey.HeavyArmour, config.EffectiveArmour);
        Assert.Contains(ArmourKey.Shields, config.EffectiveArmour);
    }

    [Fact]
    public void ReplaceAction_RemovesBaseEquipment()
    {
        var unit = MakeUnit(
            equipment: "Hand weapon, spear",
            options:
            [
                MakeEquipmentOption("replace",
                [
                    new OptionChoice { Name = ["pike"], Points = 1.5, PerModel = true }
                ], replaces: "spear")
            ]);

        var config = new UnitConfiguration(unit);
        Assert.Contains(CloseCombatWeaponKey.Spear, config.EffectiveWeapons);
        Assert.DoesNotContain(CloseCombatWeaponKey.Pike, config.EffectiveWeapons);

        config.SelectedUpgrades[0] = 0;
        Assert.DoesNotContain(CloseCombatWeaponKey.Spear, config.EffectiveWeapons);
        Assert.Contains(CloseCombatWeaponKey.Pike, config.EffectiveWeapons);
    }

    [Fact]
    public void ReplaceAction_PointsCostCorrect()
    {
        var unit = MakeUnit(
            equipment: "Hand weapon, spear",
            options:
            [
                MakeEquipmentOption("replace",
                [
                    new OptionChoice { Name = ["pike"], Points = 1.5, PerModel = true }
                ], replaces: "spear")
            ]);

        var config = new UnitConfiguration(unit) { ModelCount = 10 };
        config.SelectedUpgrades[0] = 0;
        Assert.Equal(15, config.UpgradeCost); // 1.5 * 10
    }

    [Fact]
    public void CommandGroup_DetectedFromTypedOptions()
    {
        var unit = MakeUnit(
            options:
            [
                MakeCommandOption("Leader", 5),
                MakeCommandOption("Musician", 5),
                MakeCommandOption("Standard Bearer", 10),
            ]);

        var config = new UnitConfiguration(unit);
        Assert.True(config.CanHaveChampion);
        Assert.True(config.CanHaveMusician);
        Assert.True(config.CanHaveStandardBearer);

        var (champ, mus, std) = config.CommandGroupCosts;
        Assert.Equal(5, champ);
        Assert.Equal(5, mus);
        Assert.Equal(10, std);
    }

    [Fact]
    public void CommandGroup_CostIncludedInTotal()
    {
        var unit = MakeUnit(
            points: 8,
            options:
            [
                MakeCommandOption("Leader", 5),
                MakeCommandOption("Musician", 5),
            ]);

        var config = new UnitConfiguration(unit)
        {
            ModelCount = 10,
            HasChampion = true,
            HasMusician = true,
        };

        // 10 * 8 = 80 base + 5 champion + 5 musician = 90
        Assert.Equal(90, config.TotalPointsCost);
    }

    [Fact]
    public void MultipleUpgrades_CostsStack()
    {
        var unit = MakeUnit(
            points: 6,
            equipment: "Hand weapon, light armour",
            options:
            [
                MakeEquipmentOption("add",
                [
                    new OptionChoice { Name = ["shield"], Points = 1, PerModel = true }
                ]),
                MakeEquipmentOption("choose",
                [
                    new OptionChoice { Name = ["spear"], Points = 1, PerModel = true },
                    new OptionChoice { Name = ["great weapon"], Points = 2, PerModel = true }
                ]),
                MakeCommandOption("Musician", 5),
            ]);

        var config = new UnitConfiguration(unit)
        {
            ModelCount = 20,
            HasMusician = true,
        };

        // Select shield + great weapon
        config.SelectedUpgrades[0] = 0; // shield: +1/model
        config.SelectedUpgrades[1] = 1; // great weapon: +2/model

        // Base: 20 * 6 = 120
        // Shield: 20 * 1 = 20
        // Great weapon: 20 * 2 = 40
        // Musician: 5
        // Total: 185
        Assert.Equal(185, config.TotalPointsCost);
    }

    [Fact]
    public void NullPointsChoice_TreatedAsZero()
    {
        var unit = MakeUnit(
            options:
            [
                MakeEquipmentOption("replace",
                [
                    new OptionChoice { Name = ["bow"], Points = null, PerModel = false }
                ], replaces: "hand weapon")
            ]);

        var config = new UnitConfiguration(unit) { ModelCount = 10 };
        config.SelectedUpgrades[0] = 0;
        Assert.Equal(0, config.UpgradeCost);
    }

    // ─── Command upgrades (sub-options of a command model) ───────

    /// <summary>The Handgunners' Leader: may replace his handgun with pistols, a repeater or a long rifle.</summary>
    private static UnitOption HandgunnerLeader() => new()
    {
        Type = "command",
        Role = "Leader",
        Points = 5,
        SubOptions =
        [
            MakeEquipmentOption("replace",
            [
                new OptionChoice { Name = ["brace of pistols"], Points = 0 },
                new OptionChoice { Name = ["repeater handgun"], Points = 5 },
                new OptionChoice { Name = ["hochland long rifle"], Points = 10 },
            ], replaces: "handgun"),
        ],
    };

    /// <summary>An Ogre Standard Bearer: a Look-out Gnoblar priced only in its text, and a magic standard.</summary>
    private static UnitOption GnoblarStandardBearer() => new()
    {
        Type = "command",
        Role = "Standard Bearer",
        Points = 10,
        SubOptions =
        [
            new UnitOption
            {
                Type = "upgrade",
                Upgrade = "Look-out Gnoblar 5 points",
                Points = null,
                Raw = "May take a Look-out Gnoblar 5 points",
            },
            new UnitOption { Type = "magic_standard", PointsLimit = 25 },
        ],
    };

    [Fact]
    public void CommandUpgrade_LeadersLongRifle_CostsOnceAndIsTaken()
    {
        var unit = MakeUnit(points: 8, options: [HandgunnerLeader()]);
        var config = new UnitConfiguration(unit) { ModelCount = 10, HasChampion = true };

        config.SelectCommandUpgrade(0, 0, 2);

        Assert.Equal(10, config.CommandUpgradeCost);
        Assert.Equal(95, config.TotalPointsCost); // 10 * 8 + 5 leader + 10 long rifle
        Assert.Equal(
            new TakenCommandUpgrade(CommandRole.Champion, "Hochland long rifle", "handgun", 10),
            Assert.Single(config.TakenCommandUpgrades));
    }

    [Fact]
    public void CommandUpgrade_WithoutTheLeader_CountsForNothing()
    {
        var unit = MakeUnit(points: 8, options: [HandgunnerLeader()]);
        var config = new UnitConfiguration(unit) { ModelCount = 10, HasChampion = false };

        config.SelectCommandUpgrade(0, 0, 2);

        Assert.Equal(0, config.CommandUpgradeCost);
        Assert.Empty(config.TakenCommandUpgrades);
    }

    [Fact]
    public void CommandUpgrade_PricedOnlyInItsText_CostsThatAndDropsIt()
    {
        var unit = MakeUnit(options: [GnoblarStandardBearer()]);
        var config = new UnitConfiguration(unit) { ModelCount = 10, HasStandardBearer = true };

        config.SelectCommandUpgrade(0, 0, 0);

        var taken = Assert.Single(config.TakenCommandUpgrades);
        Assert.Equal(5, taken.Points);
        Assert.Equal("Look-out Gnoblar", taken.Name);
        Assert.Null(taken.Replaces);
    }

    [Fact]
    public void CommandUpgrades_AreOfferedPerRoleAndKeptOnePerSubOption()
    {
        var unit = MakeUnit(options: [HandgunnerLeader(), GnoblarStandardBearer()]);
        var config = new UnitConfiguration(unit) { HasChampion = true, HasStandardBearer = true };

        var offered = Assert.Single(config.CommandUpgradesOffered(CommandRole.Champion));
        Assert.Equal((0, 0), (offered.OptionIndex, offered.SubOptionIndex));
        Assert.Equal("equipment", offered.SubOption.Type);
        // The banner selector owns the magic standard, so only the Gnoblar is offered.
        Assert.Equal("upgrade", Assert.Single(config.CommandUpgradesOffered(CommandRole.StandardBearer)).SubOption.Type);

        config.SelectCommandUpgrade(0, 0, 1);
        config.SelectCommandUpgrade(0, 0, 2);
        Assert.Equal(2, config.SelectedCommandChoice(0, 0));
        Assert.Single(config.SelectedCommandUpgrades);

        config.SelectCommandUpgrade(0, 0, null);
        Assert.Null(config.SelectedCommandChoice(0, 0));

        config.SelectCommandUpgrade(0, 0, 2);
        config.SelectCommandUpgrade(1, 0, 0);
        config.ClearCommandUpgrades(CommandRole.Champion);
        Assert.Null(config.SelectedCommandChoice(0, 0));
        Assert.Equal(0, config.SelectedCommandChoice(1, 0));
    }

    [Fact]
    public void CommandUpgrade_ChoiceOutOfRange_CountsForNothing()
    {
        var unit = MakeUnit(options: [HandgunnerLeader()]);
        var config = new UnitConfiguration(unit) { ModelCount = 10, HasChampion = true };

        config.SelectCommandUpgrade(0, 0, 7);

        Assert.Empty(config.TakenCommandUpgrades);
        Assert.Equal(0, config.CommandUpgradeCost);
    }

    // ─── Listed weapon and "Fight with" ──────────────────────────

    /// <summary>A Half Giant's group as WAR writes it: three weapons and a shield.</summary>
    private static UnitOption MixedWeaponGroup() => MakeEquipmentOption("choose",
    [
        new OptionChoice { Name = ["Additional hand weapons"], Points = 3, PerModel = true },
        new OptionChoice { Name = ["Shields"], Points = 3, PerModel = true },
        new OptionChoice { Name = ["Polearms"], Points = 6, PerModel = true },
        new OptionChoice { Name = ["Great weapons"], Points = 6, PerModel = true },
    ]);

    private static UnitOption PureWeaponGroup() => MakeEquipmentOption("choose",
    [
        new OptionChoice { Name = ["Additional hand weapons"], Points = 1, PerModel = true },
        new OptionChoice { Name = ["Great weapons"], Points = 2, PerModel = true },
    ]);

    [Fact]
    public void ListedWeapon_IsTheHandWeaponWithNoPicks()
    {
        var config = new UnitConfiguration(MakeUnit(options: [PureWeaponGroup()]));

        Assert.Equal(CloseCombatWeaponKey.HandWeapon, config.ListedWeapon);
    }

    [Fact]
    public void ListedWeapon_IsTheWeaponPaidFor()
    {
        var config = new UnitConfiguration(MakeUnit(options: [PureWeaponGroup()]));
        config.SelectedUpgrades[0] = 1;

        Assert.Equal(CloseCombatWeaponKey.GreatWeapon, config.ListedWeapon);
    }

    [Fact]
    public void FightWith_HandWeapon_KeepsAShieldPickInAMixedGroup()
    {
        var config = new UnitConfiguration(MakeUnit(options: [MixedWeaponGroup()]));
        config.SelectedUpgrades[0] = 1;

        config.FightWith(CloseCombatWeaponKey.HandWeapon);

        Assert.Equal(CloseCombatWeaponKey.HandWeapon, config.SelectedWeapon);
        Assert.Equal(1, config.SelectedUpgrades[0]);
        Assert.Contains(ArmourKey.Shields, config.EffectiveArmour);
    }

    [Fact]
    public void FightWith_HandWeapon_ClearsAGreatWeaponPickInAPureGroup()
    {
        var config = new UnitConfiguration(MakeUnit(options: [PureWeaponGroup()]));
        config.SelectedUpgrades[0] = 1;

        config.FightWith(CloseCombatWeaponKey.HandWeapon);

        Assert.False(config.SelectedUpgrades.ContainsKey(0));
        Assert.DoesNotContain(CloseCombatWeaponKey.GreatWeapon, config.EffectiveWeapons);
    }

    [Fact]
    public void FightWith_Polearm_PicksThePolearmsChoice()
    {
        var config = new UnitConfiguration(MakeUnit(options: [MixedWeaponGroup()]));
        config.SelectedUpgrades[0] = 1;

        config.FightWith(CloseCombatWeaponKey.Polearm);

        Assert.Equal(CloseCombatWeaponKey.Polearm, config.SelectedWeapon);
        Assert.Equal(2, config.SelectedUpgrades[0]);
    }

    [Fact]
    public void FightWith_LeavesChooseAnyPicksToTheirCheckboxes()
    {
        var config = new UnitConfiguration(MakeUnit(options: [PureWeaponGroup() with
        {
            Raw = "May choose any of the following:",
        }]));
        config.SelectedMultiUpgrades[0] = [1];

        config.FightWith(CloseCombatWeaponKey.TwoAdditionalHandWeapons);

        Assert.Equal([1], config.SelectedMultiUpgrades[0]);
        Assert.False(config.SelectedUpgrades.ContainsKey(0));
    }
}
