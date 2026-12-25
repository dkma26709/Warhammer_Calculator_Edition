using Warhammer.Calculator;
using Warhammer.Calculator.Models;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Services;

namespace Warhammer.Tests;

/// <summary>
/// The numbers the Matchup page states for each side. The Greatswords/Hammerers figures are the
/// ones the old EffectiveStatsPanel displayed before the computation moved out of the component.
/// </summary>
public class EffectiveStatsCalculatorTests
{
    private static readonly EffectiveStatsCalculator Calculator = new(TestHelpers.Repo);

    // Configured as the Matchup page does when a unit is picked: defaults untouched.
    private static async Task<UnitConfiguration> Picked(FactionKey faction, string name)
    {
        var units = await TestHelpers.Repo.GetUnitsAsync(faction);
        return new UnitConfiguration(units.First(u => u.Name == name));
    }

    private static async Task<(UnitConfiguration Greatswords, UnitConfiguration Hammerers)> Matchup()
    {
        var greatswords = await Picked(FactionKey.TheEmpire, "Greatswords");
        var hammerers = await Picked(FactionKey.Dwarfs, "Hammerers");

        // Guard the premise: the figures below were read off a 10-model, 5-wide unit.
        Assert.Equal((10, 5), (greatswords.ModelCount, greatswords.Frontage));
        Assert.Equal((10, 5), (hammerers.ModelCount, hammerers.Frontage));
        return (greatswords, hammerers);
    }

    [Fact]
    public async Task Greatswords_OnTheAttackerSide_MatchWhatThePanelShowed()
    {
        var (greatswords, hammerers) = await Matchup();

        var stats = Calculator.Compute(greatswords, hammerers, ChargeState.Neither, isAttackerSide: true);

        Assert.Equal(5, stats.BaseContact);
        Assert.Equal(10, stats.TotalAttacks);
        Assert.Equal(5, stats.EffectiveStrength);
        Assert.Equal(2, stats.EffectiveInitiative);
        Assert.Equal(4, stats.ToHitNeeded);
        Assert.Equal("3+", stats.ToWoundNeeded.ToString());
        Assert.True(stats.ArmourSave > 6, $"expected no armour save, got {stats.ArmourSave}+");
        Assert.Equal(7, stats.WardSave);
        Assert.Null(stats.ImpactHits);
        Assert.False(stats.IsCharging);
        Assert.Equal(2, stats.StrikePriority);
    }

    [Fact]
    public async Task Hammerers_OnTheDefenderSide_MatchWhatThePanelShowed()
    {
        var (greatswords, hammerers) = await Matchup();

        var stats = Calculator.Compute(hammerers, greatswords, ChargeState.Neither, isAttackerSide: false);

        Assert.Equal(5, stats.BaseContact);
        Assert.Equal(15, stats.TotalAttacks);
        Assert.Equal(6, stats.EffectiveStrength);
        Assert.Equal(1, stats.EffectiveInitiative);
        Assert.Equal(3, stats.ToHitNeeded);
        Assert.Equal("2+", stats.ToWoundNeeded.ToString());
        Assert.Equal(6, stats.ArmourSave);
        Assert.Equal(7, stats.WardSave);
        Assert.Null(stats.ImpactHits);
        Assert.False(stats.IsCharging);
        Assert.Equal(1, stats.StrikePriority);
    }

    // The engine's rider (non-mount) attack group for one side of a matchup.
    private static CombatResolver.AttackGroup RiderGroup(
        UnitConfiguration attacker, UnitConfiguration defender, ChargeState charge, bool attackerSide)
    {
        var context = new CombatContext { Charge = charge, CombatRound = 1 };
        return new CombatResolver(TestHelpers.Repo).PrepareAttackGroups(attacker, defender, context)
            .Single(g => g.IsAttackerSide == attackerSide && !g.IsMountAttack);
    }

    [Theory]
    [InlineData(FactionKey.HighElves, ChargeState.Neither)]
    [InlineData(FactionKey.HighElves, ChargeState.AttackerCharged)]
    [InlineData(FactionKey.HighElves, ChargeState.DefenderCharged)]
    [InlineData(FactionKey.HighElves, ChargeState.BothCharged)]
    [InlineData(FactionKey.DarkElves, ChargeState.Neither)]
    [InlineData(FactionKey.DarkElves, ChargeState.AttackerCharged)]
    [InlineData(FactionKey.DarkElves, ChargeState.DefenderCharged)]
    [InlineData(FactionKey.DarkElves, ChargeState.BothCharged)]
    [InlineData(FactionKey.TheEmpire, ChargeState.Neither)]
    [InlineData(FactionKey.TheEmpire, ChargeState.AttackerCharged)]
    [InlineData(FactionKey.TheEmpire, ChargeState.DefenderCharged)]
    [InlineData(FactionKey.TheEmpire, ChargeState.BothCharged)]
    public async Task InitiativeAndStrikePriority_AgreeWithTheEnginesRiderGroups(FactionKey faction, ChargeState charge)
    {
        var (_, hammerers) = await Matchup();
        var units = await TestHelpers.Repo.GetUnitsAsync(faction);
        var mismatches = new List<string>();

        void Check(UnitConfiguration attacker, UnitConfiguration defender, bool attackerSide)
        {
            var (unit, opponent) = attackerSide ? (attacker, defender) : (defender, attacker);
            var stats = Calculator.Compute(unit, opponent, charge, attackerSide);
            var group = RiderGroup(attacker, defender, charge, attackerSide);
            if ((stats.EffectiveInitiative, stats.StrikePriority) != (group.Initiative, group.Priority))
                mismatches.Add($"{attacker.ResolvedUnit.Name} vs {defender.ResolvedUnit.Name}, "
                    + $"{(attackerSide ? "attacker" : "defender")} side: calculator I{stats.EffectiveInitiative} "
                    + $"P{stats.StrikePriority}, engine I{group.Initiative} P{group.Priority}");

            // The Initiative this group's ASF/ASL reroll compares against is the opponent's own.
            int opponentI = RiderGroup(attacker, defender, charge, !attackerSide).Initiative;
            if (group.CachedEffectiveDefenderI != opponentI)
                mismatches.Add($"{attacker.ResolvedUnit.Name} vs {defender.ResolvedUnit.Name}, "
                    + $"{(attackerSide ? "attacker" : "defender")} side: cached defender I{group.CachedEffectiveDefenderI}, "
                    + $"opponent's rider group I{opponentI}");
        }

        // Every unit of the faction attacks the fixed opponent, then defends against it.
        foreach (var unit in units)
        {
            var picked = new UnitConfiguration(unit);
            foreach (var attackerSide in new[] { true, false })
            {
                Check(picked, hammerers, attackerSide);
                Check(hammerers, picked, attackerSide);
            }
        }

        Assert.NotEmpty(units);
        Assert.Empty(mismatches);
    }

    [Fact]
    public async Task ASwordmaster_StrikesAtItsProfileInitiativeWhateverItsWeapon()
    {
        var swordmasters = await Picked(FactionKey.HighElves, "Swordmasters of Hoeth");
        var (greatswords, _) = await Matchup();
        int baseI = swordmasters.PrimaryProfile.I!.Value;

        // Guard the premise: a Swordmaster whose selected weapon would lower its Initiative.
        var weaponRules = CombatResolver.ResolveWeapon(swordmasters, TestHelpers.Repo).Rules;
        Assert.True(swordmasters.EffectiveSpecialRules.Swordmaster);
        Assert.True(weaponRules.ApplyToInitiative(baseI, false, false, 1) < baseI,
            $"{swordmasters.SelectedWeapon} should lower Initiative for this test to mean anything");

        var stats = Calculator.Compute(swordmasters, greatswords, ChargeState.Neither, isAttackerSide: true);

        Assert.Equal(baseI, stats.EffectiveInitiative);
        Assert.Equal(RiderGroup(swordmasters, greatswords, ChargeState.Neither, attackerSide: true).Initiative,
            stats.EffectiveInitiative);
    }

    // Nine Bulls three wide: 3 × A3 in front and 3 × 3 supporting make 18. Additional hand weapons
    // give each Bull A4, so the front rank makes 12; the supporting rank stays at Monstrous
    // Infantry's cap of 3 each, so 21.
    [Fact]
    public async Task BullsWithAdditionalHandWeapons_GainOneAttackPerFrontRankModel()
    {
        var bulls = await Picked(FactionKey.OgreKingdoms, "Bulls");
        bulls.ModelCount = 9;
        bulls.Frontage = 3;
        var (greatswords, _) = await Matchup();

        Assert.Equal(18, Calculator.Compute(bulls, greatswords, ChargeState.Neither, isAttackerSide: true).TotalAttacks);

        bulls.FightWith(CloseCombatWeaponKey.TwoAdditionalHandWeapons);

        Assert.Equal(21, Calculator.Compute(bulls, greatswords, ChargeState.Neither, isAttackerSide: true).TotalAttacks);
    }

    // INVULNERABLE SAVES combine: Forest Spirit's 5+ and a 6+ make a 4+, which MAGICAL ATTACKS make a 5+.
    [Theory]
    [InlineData(null, 4)]
    [InlineData("Magical Attacks", 5)]
    public void CombinedWards_AreTheWardStated_OneWorseAgainstMagicalAttacks(string? opponentRules, int ward)
    {
        var dryads = new UnitConfiguration(TestHelpers.MakeUnit(specialRules: "Forest Spirit, Magical Ward (6+)"))
            { ModelCount = 10, Frontage = 5 };
        var opponent = new UnitConfiguration(TestHelpers.MakeUnit(specialRules: opponentRules))
            { ModelCount = 10, Frontage = 5 };

        Assert.Equal(ward, Calculator.Compute(dryads, opponent, ChargeState.Neither, isAttackerSide: true).WardSave);
    }

    // INVULNERABLE SAVES of different kinds combine, each usable as the engine has it: a 5+ and a 5+ make a 4+; Parry is
    // off at the opponent's Strength +3, Regeneration against Flaming Attacks, and Dodge against Always Strikes First.
    [Theory]
    [InlineData("Regeneration (5+), Magical Ward (6+)", 3, null, 4)]
    [InlineData("Parry (5+), Regeneration (5+)", 3, null, 4)]
    [InlineData("Parry (5+), Regeneration (5+)", 6, null, 5)]
    [InlineData("Parry (5+), Regeneration (5+)", 3, "Flaming Attacks", 5)]
    [InlineData("Parry (5+), Dodge (5+)", 3, null, 4)]
    [InlineData("Parry (5+), Dodge (5+)", 3, "Always Strikes First", 5)]
    [InlineData("Elven Grace, Dodge (6+)", 3, null, 5)]  // ELVEN GRACE: "the Dodge (6+) special rule", stacking with the model's own
    [InlineData("Elven Grace, Dodge (6+)", 3, "Always Strikes First", 7)]
    public void TheInvulnerableSave_IsTheUsableSavesCombined(string saves, int opponentS, string? opponentRules, int ward)
    {
        var unit = new UnitConfiguration(TestHelpers.MakeUnit(s: 3, specialRules: saves)) { ModelCount = 10, Frontage = 5 };
        var opponent = new UnitConfiguration(TestHelpers.MakeUnit(s: opponentS, specialRules: opponentRules))
            { ModelCount = 10, Frontage = 5 };

        Assert.Equal(ward, Calculator.Compute(unit, opponent, ChargeState.Neither, isAttackerSide: true).WardSave);
    }

    // MAGICAL ATTACKS: an Ethereal unit's Magical Ward (3+) is a 4+ against a character's magic weapon, a 3+ against a unit's.
    [Theory]
    [InlineData("Infantry (Character)", 4)]
    [InlineData("Infantry", 3)]
    public void TheWard_IsOneWorseAgainstACharactersMagicWeapon(string troopType, int ward)
    {
        var ghosts = new UnitConfiguration(TestHelpers.MakeUnit(specialRules: "Ethereal")) { ModelCount = 10, Frontage = 5 };
        var bearer = new UnitConfiguration(TestHelpers.MakeUnit(troopType: troopType)) { ModelCount = 10, Frontage = 5 };
        bearer.SelectedMagicItems.Add(new SelectedMagicItem { Name = "Blade", Category = MagicItemCategories.MagicWeapon, PointsCost = 20 });

        Assert.Equal(ward, Calculator.Compute(ghosts, bearer, ChargeState.Neither, isAttackerSide: true).WardSave);
    }

    // PARRY is off at the opponent's Strength +3, by the Strength the engine strikes at: a spear's Mighty Blow (1) against a
    // charge lifts S4 to S5 against S2 Monstrous Infantry, but "does not apply towards" Infantry, so S2 Infantry keep their Parry.
    [Theory]
    [InlineData("Infantry", 5)]
    [InlineData("Monstrous Infantry", 7)]
    public void TheParry_IsJudgedAtTheStrengthTheEngineStrikesAt(string troopType, int ward)
    {
        var chargers = new UnitConfiguration(TestHelpers.MakeUnit(troopType: troopType, s: 2, specialRules: "Parry (5+)"))
            { ModelCount = 10, Frontage = 5 };
        var spears = new UnitConfiguration(TestHelpers.MakeUnit(s: 4, equipment: "Spear"))
            { ModelCount = 10, Frontage = 5, SelectedWeaponKey = "spear" };

        Assert.Equal(ward, Calculator.Compute(chargers, spears, ChargeState.AttackerCharged, isAttackerSide: true).WardSave);
    }

    [Fact]
    public async Task OnlyTheChargingSide_ReportsCharging()
    {
        var (greatswords, hammerers) = await Matchup();

        var attacker = Calculator.Compute(greatswords, hammerers, ChargeState.AttackerCharged, isAttackerSide: true);
        var defender = Calculator.Compute(hammerers, greatswords, ChargeState.AttackerCharged, isAttackerSide: false);

        Assert.True(attacker.IsCharging);
        Assert.False(defender.IsCharging);
    }

    [Fact]
    public async Task FightSummary_GreatswordsVsHammerers_StatesEachSidesFight()
    {
        var (greatswords, hammerers) = await Matchup();

        // The factions as the page passes them: the Hammerers' Ancestral Grudge is not against the Empire.
        var attacker = Calculator.Compute(greatswords, hammerers, ChargeState.Neither, isAttackerSide: true, FactionKey.Dwarfs.ToJsonKey());
        var defender = Calculator.Compute(hammerers, greatswords, ChargeState.Neither, isAttackerSide: false, FactionKey.TheEmpire.ToJsonKey());

        Assert.Equal("5 in base contact · 10 attacks at S5 · hits on 4+ · wounds on 3+ · I2, strikes first",
            attacker.FightSummary(defender));
        Assert.Equal("5 in base contact · 15 attacks at S6 · hits on 3+ · wounds on 2+ · 6+ armour · I1, strikes last",
            defender.FightSummary(attacker));
    }

    // A unit on foot with no saves, for phrasing that needs no real data.
    private static EffectiveStats OnFoot(int strikePriority = 3) => new()
    {
        BaseContact = 5,
        TotalAttacks = 5,
        EffectiveStrength = 3,
        EffectiveInitiative = 3,
        ToHitNeeded = 4,
        ToWoundNeeded = RollRequirement.Plain(4),
        ArmourSave = 7,
        WardSave = 7,
        StrikePriority = strikePriority
    };

    [Fact]
    public void FightSummary_WhenTheChartSaysNA_SaysCannotWound()
    {
        var stats = OnFoot() with { ToWoundNeeded = RollRequirement.Impossible, HasPoison = true };

        var summary = stats.FightSummary(null);

        Assert.Equal("5 in base contact · 5 attacks at S3 · hits on 4+ · cannot wound · I3", summary);
        Assert.DoesNotContain("n/a", summary);
    }

    [Theory]
    [InlineData(4, 3, "strikes first")]
    [InlineData(3, 4, "strikes last")]
    [InlineData(3, 3, "strikes simultaneously")]
    public void FightSummary_StatesStrikeOrderByPriority(int mine, int theirs, string expected)
    {
        Assert.EndsWith($" · I3, {expected}", OnFoot(mine).FightSummary(OnFoot(theirs)));
    }

    [Fact]
    public void FightSummary_WithAMountOnEitherSideOrNoOpponent_StatesNoStrikeOrder()
    {
        var mounted = OnFoot() with { HasMount = true, MountAttacks = 2 };

        Assert.Equal("5 in base contact · 5 attacks at S3 (+2 mount) · hits on 4+ · wounds on 4+ · I3",
            mounted.FightSummary(OnFoot()));
        Assert.EndsWith(" · I3", OnFoot().FightSummary(mounted));
        Assert.EndsWith(" · I3", OnFoot().FightSummary(null));
    }

    [Fact]
    public void FightSummary_CountsOfOne_AreSingular()
    {
        var stats = OnFoot() with { TotalAttacks = 1, ImpactHits = "1" };

        Assert.Equal("5 in base contact · 1 attack at S3 · hits on 4+ · wounds on 4+ · 1 impact hit · I3",
            stats.FightSummary(null));
    }

    // ─── Impact hits ─────────────────────────────────────────────

    [Fact]
    public async Task AChargingColdOneChariot_StatesItsTroopTypesD6ImpactHits()
    {
        var chariot = await Picked(FactionKey.DarkElves, "Cold One Chariot");
        var (greatswords, _) = await Matchup();
        // Guard the premise: the D6 is the Chariot troop type's, not a rule of the entry's own.
        Assert.DoesNotContain("impact", chariot.UnitEntry.SpecialRules ?? "", StringComparison.OrdinalIgnoreCase);

        var charging = Calculator.Compute(chariot, greatswords, ChargeState.AttackerCharged, isAttackerSide: true);
        var holding = Calculator.Compute(chariot, greatswords, ChargeState.Neither, isAttackerSide: true);

        Assert.Equal("D6", charging.ImpactHits);
        Assert.Contains(" · D6 impact hits · ", charging.FightSummary(null));
        Assert.Null(holding.ImpactHits);
        Assert.DoesNotContain("impact", holding.FightSummary(null));
    }

    [Fact]
    public async Task AChargingIronDaemon_StatesItsOwnImpactHits()
    {
        var ironDaemon = await Picked(FactionKey.ChaosDwarfs, "Iron Daemon");
        var (greatswords, _) = await Matchup();

        var stats = Calculator.Compute(ironDaemon, greatswords, ChargeState.AttackerCharged, isAttackerSide: true);

        Assert.Equal("D6+1", stats.ImpactHits);
    }

    [Fact]
    public async Task AFixedImpactHitsRule_StatesHitsPerFrontRankModel()
    {
        var (greatswords, _) = await Matchup();
        var cavalry = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Cavalry", specialRules: "Impact Hits (2)"))
            { ModelCount = 10, Frontage = 5 };

        var stats = Calculator.Compute(cavalry, greatswords, ChargeState.AttackerCharged, isAttackerSide: true);

        Assert.Equal("10", stats.ImpactHits);
        Assert.Contains(" · 10 impact hits · ", stats.FightSummary(null));
    }

    [Theory]
    [InlineData(2, null, 1, false, "2")]
    [InlineData(1, "D6", 5, false, "5")]
    [InlineData(null, "D6", 1, false, "D6")]
    [InlineData(null, "D3", 3, false, "3D3")]          // three models' D3, rolled separately
    [InlineData(null, "D6+1", 2, false, "2D6+2")]
    [InlineData(null, "2D6", 3, false, "6D6")]
    [InlineData(null, "D6+1", 1, false, "D6+1")]
    [InlineData(null, "see below", 2, false, "2×(see below)")]
    [InlineData(null, null, 3, true, "3")]
    [InlineData(null, "D3", 2, true, "2D3")]
    [InlineData(null, null, 3, false, null)]
    [InlineData(null, "D6", 0, false, null)]
    public void ImpactHitFormula_StatesItsCount(int? perModel, string? dice, int frontRank, bool ogreCharge, string? expected)
    {
        Assert.Equal(expected, new ImpactHitFormula(perModel, dice, frontRank, ogreCharge).Text);
    }
}
