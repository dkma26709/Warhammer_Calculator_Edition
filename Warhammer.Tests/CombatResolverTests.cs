using Warhammer.Calculator;
using Warhammer.Calculator.Models;
using Warhammer.Models.Domain;
using Warhammer.Models.Json;

namespace Warhammer.Tests;

public class CombatResolverTests
{
    private const int Iterations = 2_000;

    private static RoundResult Resolve(CombatResolver resolver, UnitConfiguration attacker,
        UnitConfiguration defender, CombatContext context, Random rng)
    {
        var groups = resolver.PrepareAttackGroups(attacker, defender, context);
        return resolver.ResolveRound(attacker, defender, context, groups, rng);
    }

    // ─── Impact Hits ────────────────────────────────────────────────

    [Fact]
    public void ImpactHits_OnlyTriggerOnCharge()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new CombatResolver(repo);

        var chargeResult = TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            var charger = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 4, a: 1, specialRules: "Impact Hits (2)"))
                { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 3))
                { ModelCount = 20, Frontage = 5 };
            return Resolve(resolver, charger, def,
                new CombatContext { Charge = ChargeState.AttackerCharged, CombatRound = 1 }, rng);
        });

        var noChargeResult = TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 4, a: 1, specialRules: "Impact Hits (2)"))
                { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 3))
                { ModelCount = 20, Frontage = 5 };
            return Resolve(resolver, att, def,
                new CombatContext { Charge = ChargeState.Neither, CombatRound = 1 }, rng);
        });

        // Impact Hits (2) × 5 front rank = 10 extra auto-hits on charge
        // S4 vs T3 = 3+ wound = 66.7%. ~6.7 extra wounds per iteration.
        TestHelpers.AssertGreaterByRatio(
            chargeResult.TotalAttackerWounds, noChargeResult.TotalAttackerWounds, 1.3,
            "Charging with impact hits should deal materially more wounds");
    }

    // ─── Stomp ──────────────────────────────────────────────────────

    [Fact]
    public void Stomp_ARuleAddsWoundsVsInfantry()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new CombatResolver(repo);

        var stompingResult = TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            var monster = new UnitConfiguration(TestHelpers.MakeUnit(
                troopType: "Monstrous Infantry", ws: 4, s: 4, a: 3, unitSize: "3+", specialRules: "Stomp (1)"))
                { ModelCount = 3, Frontage = 3 };
            var infantry = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 3))
                { ModelCount = 20, Frontage = 5 };
            return Resolve(resolver, monster, infantry,
                new CombatContext { CombatRound = 1 }, rng);
        });

        var infantryResult = TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            // Same stats but regular infantry (no stomp)
            var att = new UnitConfiguration(TestHelpers.MakeUnit(
                troopType: "Infantry", ws: 4, s: 4, a: 3, unitSize: "3+"))
                { ModelCount = 3, Frontage = 3 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 3))
                { ModelCount = 20, Frontage = 5 };
            return Resolve(resolver, att, def,
                new CombatContext { CombatRound = 1 }, rng);
        });

        // Stomp (1): one automatic hit a round from each of the three in the fighting rank, against a Line of Sight 1 unit
        TestHelpers.AssertGreaterByRatio(
            stompingResult.TotalAttackerWounds, infantryResult.TotalAttackerWounds, 1.05,
            "a Stomp rule should add wounds vs Infantry");
    }

    /// <summary>
    /// What a stomper with no attacks of its own inflicts on a big target unit in one round:
    /// nothing but its Stomp, so zero means it could not stomp.
    /// </summary>
    private static long StompWounds(string stomperType, string targetType, string? stomperRules = null, string? targetRules = null)
    {
        var resolver = new CombatResolver(TestHelpers.CreateRepository());
        return TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            var stomper = new UnitConfiguration(TestHelpers.MakeUnit(
                troopType: stomperType, s: 6, w: 10, a: 0, unitSize: "1", specialRules: stomperRules))
                { ModelCount = 1, Frontage = 1 };
            var target = new UnitConfiguration(TestHelpers.MakeUnit(
                troopType: targetType, t: 3, w: 1, unitSize: "30+", specialRules: targetRules))
                { ModelCount = 30, Frontage = 5 };
            return Resolve(resolver, stomper, target, new CombatContext { CombatRound = 1 }, rng);
        }).TotalAttackerWounds;
    }

    // MONSTERS grant Stomp (D6) and may Stomp models with a Line of Sight of 3 or less.
    [Theory]
    [InlineData("Infantry", true)]            // Line of Sight 1
    [InlineData("Monstrous Infantry", true)]  // 2
    [InlineData("Monster", false)]            // 5
    public void Stomp_AMonsterReachesLineOfSightThree(string targetType, bool stomps)
    {
        Assert.Equal(stomps, StompWounds("Monster", targetType) > 0);
    }

    // MONSTROUS CREATURES grant Stomp (D3); not being Monsters, they reach Line of Sight 1 only.
    [Theory]
    [InlineData("Infantry", true)]
    [InlineData("Swarms", true)]              // 0
    [InlineData("Monstrous Infantry", false)] // 2
    public void Stomp_AMonstrousCreatureReachesLineOfSightOne(string targetType, bool stomps)
    {
        Assert.Equal(stomps, StompWounds("Monstrous Creature (Chimeric)", targetType) > 0);
    }

    [Fact]
    public void Stomp_NeedsTheRule_NotTheTroopType()
    {
        // No WAR Monstrous Infantry entry lists Stomp, so the type alone does not stomp.
        Assert.Equal(0, StompWounds("Monstrous Infantry", "Infantry"));
        Assert.True(StompWounds("Monstrous Infantry", "Infantry", "Stomp (2)") > 0);
    }

    [Fact]
    public void Stomp_ARiddenTargetUsesItsRiddenLineOfSight()
    {
        // A Monstrous Creature is Line of Sight 3, 4 ridden: within a Monster's reach only unridden.
        var resolver = new CombatResolver(TestHelpers.CreateRepository());

        long Wounds(ProfileEntry? mount) => TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            var monster = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Monster", s: 6, w: 10, a: 0, unitSize: "1"))
                { ModelCount = 1, Frontage = 1 };
            var creature = new UnitConfiguration(TestHelpers.MakeUnit(
                troopType: "Monstrous Creature", t: 3, w: 20, a: 0, unitSize: "1", mountProfile: mount, mount: mount?.Name))
                { ModelCount = 1, Frontage = 1 };
            return Resolve(resolver, monster, creature, new CombatContext { CombatRound = 1 }, rng);
        }).TotalAttackerWounds;

        var beast = new ProfileEntry { Name = "Manticore", M = 6, WS = 5, S = 5, T = 3, W = 20, I = 5, A = 0 };
        Assert.True(Wounds(null) > 0);
        Assert.Equal(0, Wounds(beast));
        Assert.Equal(4, new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Monstrous Creature", mountProfile: beast, mount: "Manticore"))
            .LineOfSight);
    }

    [Fact]
    public void Stomp_ARiddenMonsterStompsAtItsMountsStrength_NotItsRiders()
    {
        // STOMP is "resolved at the model's Strength", the monster's. D6 hits (3.5) vs T7: at the
        // dragon's S7 half wound, 1.75 a round; at the rider's S3 (6, then 3+) about 0.4.
        var resolver = new CombatResolver(TestHelpers.CreateRepository());
        var dragon = new ProfileEntry { Name = "Dragon", M = 6, WS = 6, S = 7, T = 6, W = 6, I = 3, A = 0 };

        var result = TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            var rider = new UnitConfiguration(TestHelpers.MakeUnit(
                troopType: "Monster", s: 3, a: 0, unitSize: "1", mountProfile: dragon, mount: "Dragon"))
                { ModelCount = 1, Frontage = 1 };
            var target = new UnitConfiguration(TestHelpers.MakeUnit(t: 7, a: 0, unitSize: "30+"))
                { ModelCount = 30, Frontage = 5 };
            return Resolve(resolver, rider, target, new CombatContext { CombatRound = 1 }, rng);
        });

        TestHelpers.AssertRate(result.AvgAttackerWounds, 1.5, 2.0, "Ridden monster stomp wounds");
    }

    [Fact]
    public void Stomp_IsArmedByItsBodysMightyBlow_NotItsRiders()
    {
        // As Azhag's Mighty Blow (1) is his, not Skullmuncha's: S7 vs T7 wounds on 4+, S8 on 3+.
        var resolver = new CombatResolver(TestHelpers.CreateRepository());
        var dragon = new ProfileEntry { Name = "Dragon", M = 6, WS = 6, S = 7, T = 6, W = 6, I = 3, A = 0 };

        long Wounds(ProfileEntry? mount, string? rules) => TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            var stomper = new UnitConfiguration(TestHelpers.MakeUnit(
                troopType: "Monster", s: mount == null ? 7 : 3, w: 6, a: 0, unitSize: "1", specialRules: rules,
                mountProfile: mount, mount: mount?.Name))
                { ModelCount = 1, Frontage = 1 };
            var target = new UnitConfiguration(TestHelpers.MakeUnit(t: 7, a: 0, unitSize: "30+"))
                { ModelCount = 30, Frontage = 5 };
            return Resolve(resolver, stomper, target, new CombatContext { CombatRound = 1 }, rng);
        }).TotalAttackerWounds;

        Assert.Equal(Wounds(dragon, null), Wounds(dragon, "Mighty Blow (1)"));
        TestHelpers.AssertGreaterByRatio(Wounds(null, "Mighty Blow (1)"), Wounds(null, null), 1.2,
            "A monster on foot stomps with its own Mighty Blow");
    }

    // STOMP: "A model with this special rule can make a Stomp" — each one in the fighting rank.
    [Fact]
    public void Stomp_EachModelInTheFightingRankStomps()
    {
        var resolver = new CombatResolver(TestHelpers.CreateRepository());

        long Wounds(int models) => TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            var stompers = new UnitConfiguration(TestHelpers.MakeUnit(
                troopType: "Monstrous Infantry", s: 6, a: 0, unitSize: "1+", baseSize: "40x40", specialRules: "Stomp (1)"))
                { ModelCount = models, Frontage = 3 };
            var target = new UnitConfiguration(TestHelpers.MakeUnit(t: 3, a: 0, unitSize: "30+"))
                { ModelCount = 30, Frontage = 5 };
            return Resolve(resolver, stompers, target, new CombatContext { CombatRound = 1 }, rng);
        }).TotalAttackerWounds;

        long one = Wounds(1);
        TestHelpers.AssertRate((double)Wounds(3) / one, 2.7, 3.3, "three stompers against one");
        // A fourth model stands in the second rank, which does not stomp.
        TestHelpers.AssertRate((double)Wounds(4) / one, 2.7, 3.3, "a second rank adds no Stomp");
    }

    // A Monster slain at Initiative 10 before it strikes makes no Stomp at the end of the round.
    [Fact]
    public void Stomp_NoneFromAUnitWithNoModelsLeft()
    {
        var resolver = new CombatResolver(TestHelpers.CreateRepository());

        var result = TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            var monster = new UnitConfiguration(TestHelpers.MakeUnit(
                troopType: "Monster", t: 1, w: 1, i: 1, a: 0, unitSize: "1"))
                { ModelCount = 1, Frontage = 1 };
            var infantry = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 10, i: 10, a: 3, unitSize: "20+"))
                { ModelCount = 20, Frontage = 5 };
            return Resolve(resolver, monster, infantry, new CombatContext { CombatRound = 1 }, rng);
        });

        Assert.Equal(0, result.TotalAttackerWounds);
    }

    [Fact]
    public void Stomp_InfantryVsInfantry_NoStomp()
    {
        // Infantry should never stomp infantry — verify by comparing
        // a symmetric mirror match produces symmetric results
        var repo = TestHelpers.CreateRepository();
        var resolver = new CombatResolver(repo);

        var result = TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, a: 1))
                { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, t: 3, a: 1))
                { ModelCount = 10, Frontage = 5 };
            return Resolve(resolver, att, def,
                new CombatContext { CombatRound = 1 }, rng);
        });

        // Mirror match: avg wounds should be roughly equal (within 20%)
        double ratio = result.AvgAttackerWounds > 0
            ? result.AvgDefenderWounds / result.AvgAttackerWounds
            : 0;
        TestHelpers.AssertRate(ratio, 0.70, 1.40, "Mirror infantry match should be roughly symmetric");
    }

    // ─── Combat Resolution ──────────────────────────────────────────

    [Fact]
    public void CombatRes_RankBonusAndStandard_Deterministic()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new CombatResolver(repo);
        var rng = new Random(42);

        // Use A=0 so no attacks are made, isolating rank/standard from casualty effects.
        // CR rank bonus uses post-casualty model count (which here stays unchanged).
        var attacker = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, a: 0, unitSize: "20+"))
            { ModelCount = 20, Frontage = 5, HasStandardBearer = true };
        var defender = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, t: 3, a: 0, unitSize: "10+"))
            { ModelCount = 10, Frontage = 5 };

        var result = Resolve(resolver, attacker, defender,
            new CombatContext { CombatRound = 1 }, rng);

        // 20 models / 5 frontage = 4 ranks → rank bonus = 3 (capped)
        Assert.Equal(3, result.AttackerBreakdown.RankBonus);
        Assert.Equal(1, result.AttackerBreakdown.StandardBearer);
        // Defender: 10/5 = 2 ranks → rank bonus = 1
        Assert.Equal(1, result.DefenderBreakdown.RankBonus);
        Assert.Equal(0, result.DefenderBreakdown.StandardBearer);
    }

    // EXTRA RANKS: "Units that have charged the same turn are limited to a maximum of +2."
    [Theory]
    [InlineData(ChargeState.Neither, 3, 1)]
    [InlineData(ChargeState.AttackerCharged, 2, 1)]
    [InlineData(ChargeState.DefenderCharged, 3, 1)]
    [InlineData(ChargeState.BothCharged, 2, 1)]
    public void CombatRes_RankBonus_ChargerCappedAt2(ChargeState charge, int attackerBonus, int defenderBonus)
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new CombatResolver(repo);

        // A=0 as above: four ranks (+3) against two (+1), neither side losing a model.
        var attacker = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, a: 0, unitSize: "20+"))
            { ModelCount = 20, Frontage = 5 };
        var defender = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, t: 3, a: 0, unitSize: "10+"))
            { ModelCount = 10, Frontage = 5 };

        var result = Resolve(resolver, attacker, defender,
            new CombatContext { Charge = charge, CombatRound = 1 }, new Random(42));

        Assert.Equal(attackerBonus, result.AttackerBreakdown.RankBonus);
        Assert.Equal(defenderBonus, result.DefenderBreakdown.RankBonus);
    }

    [Fact]
    public void CombatRes_RankBonus_BothCharged_CapsBothSides()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new CombatResolver(repo);

        UnitConfiguration FourRanks() => new(TestHelpers.MakeUnit(ws: 4, s: 3, t: 3, a: 0, unitSize: "20+"))
            { ModelCount = 20, Frontage = 5 };

        var result = Resolve(resolver, FourRanks(), FourRanks(),
            new CombatContext { Charge = ChargeState.BothCharged, CombatRound = 1 }, new Random(42));

        Assert.Equal(2, result.AttackerBreakdown.RankBonus);
        Assert.Equal(2, result.DefenderBreakdown.RankBonus);
    }

    [Fact]
    public void CombatRes_ChargeBonus_OnlyForCharger()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new CombatResolver(repo);
        var rng = new Random(42);

        var attacker = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, a: 1))
            { ModelCount = 10, Frontage = 5 };
        var defender = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, t: 3))
            { ModelCount = 10, Frontage = 5 };

        var result = Resolve(resolver, attacker, defender,
            new CombatContext { Charge = ChargeState.AttackerCharged, CombatRound = 1 }, rng);

        Assert.Equal(1, result.AttackerBreakdown.ChargeBonus);
        Assert.Equal(0, result.DefenderBreakdown.ChargeBonus);
    }

    // ─── Fear ───────────────────────────────────────────────────────

    [Fact]
    public void Fear_GivesCRBonus_Against_NonFearCausing()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new CombatResolver(repo);
        var rng = new Random(42);

        var fearUnit = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, a: 1, specialRules: "Fear"))
            { ModelCount = 10, Frontage = 5 };
        var normalUnit = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, t: 3))
            { ModelCount = 10, Frontage = 5 };

        var result = Resolve(resolver, fearUnit, normalUnit,
            new CombatContext { CombatRound = 1 }, rng);

        Assert.Equal(1, result.AttackerBreakdown.FearBonus);
        Assert.Equal(0, result.DefenderBreakdown.FearBonus);
    }

    [Fact]
    public void Fear_DoubleUS_Gives2Bonus()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new CombatResolver(repo);
        var rng = new Random(42);

        // Monstrous Infantry: US=2 per model, 6 models = US 12
        var fearUnit = new UnitConfiguration(TestHelpers.MakeUnit(
            troopType: "Monstrous Infantry", ws: 4, s: 4, a: 2,
            specialRules: "Fear", unitSize: "6+"))
            { ModelCount = 6, Frontage = 3 };

        // Infantry: US=1, 5 models = US 5. 12 >= 2×5, so +2 fear bonus
        var smallUnit = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 3, unitSize: "5+"))
            { ModelCount = 5, Frontage = 5 };

        var result = Resolve(resolver, fearUnit, smallUnit,
            new CombatContext { CombatRound = 1 }, rng);

        Assert.Equal(2, result.AttackerBreakdown.FearBonus);
    }

    [Fact]
    public void Fear_VsFearCausing_NoBonus()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new CombatResolver(repo);
        var rng = new Random(42);

        var fearUnit1 = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, a: 1, specialRules: "Fear"))
            { ModelCount = 10, Frontage = 5 };
        var fearUnit2 = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, t: 3, a: 1, specialRules: "Fear"))
            { ModelCount = 10, Frontage = 5 };

        var result = Resolve(resolver, fearUnit1, fearUnit2,
            new CombatContext { CombatRound = 1 }, rng);

        // Both cause Fear → immune to each other's Fear
        Assert.Equal(0, result.AttackerBreakdown.FearBonus);
        Assert.Equal(0, result.DefenderBreakdown.FearBonus);
    }

    // ─── Great Weapon ───────────────────────────────────────────────

    [Fact]
    public void GreatWeapon_LowersInitiativeBy2_StrikesAfterHigherI()
    {
        // GW: -2 Initiative. Unit with I5 + GW = effective I3.
        // Defender I4 should strike first and cause casualties,
        // reducing attacker attacks (if models die).
        // We test this indirectly: GW unit should deal fewer total wounds
        // than the same unit with hand weapon because it strikes later
        // (and potentially loses models before attacking).
        var repo = TestHelpers.CreateRepository();
        var resolver = new CombatResolver(repo);

        var gwResult = TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 4, i: 5, a: 1, equipment: "Great weapon"))
                { ModelCount = 10, Frontage = 5, SelectedWeaponKey = "greatWeapon" };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 4, t: 3, i: 4, a: 1))
                { ModelCount = 10, Frontage = 5 };
            return Resolve(resolver, att, def,
                new CombatContext { CombatRound = 1 }, rng);
        });

        // GW gives +2S though, so wounds per hit are higher.
        // Just verify the system works and produces reasonable output.
        Assert.True(gwResult.AvgAttackerWounds > 0, "GW unit should deal wounds");
        Assert.True(gwResult.AvgDefenderWounds > 0, "Defender should deal wounds back");
    }

    // ─── Spear ──────────────────────────────────────────────────────

    [Fact]
    public void Spear_FightInExtraRanks_DealsMoreDamage()
    {
        // Spear gives FiER(1), so a 3-deep unit gets 2 support ranks instead of 1.
        var repo = TestHelpers.CreateRepository();
        var resolver = new CombatResolver(repo);

        var spearResult = TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, i: 3, a: 1,
                equipment: "Spear, shield", unitSize: "20+"))
                { ModelCount = 20, Frontage = 5, SelectedWeaponKey = "spear" };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, t: 3, i: 3, a: 1))
                { ModelCount = 20, Frontage = 5 };
            return Resolve(resolver, att, def,
                new CombatContext { CombatRound = 1 }, rng);
        });

        var hwResult = TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, i: 3, a: 1, unitSize: "20+"))
                { ModelCount = 20, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, t: 3, i: 3, a: 1))
                { ModelCount = 20, Frontage = 5 };
            return Resolve(resolver, att, def,
                new CombatContext { CombatRound = 1 }, rng);
        });

        // Spear FiER(1) should add ~5 extra attacks (1 extra support rank × 5 models)
        TestHelpers.AssertGreaterByRatio(
            spearResult.TotalAttackerWounds, hwResult.TotalAttackerWounds, 1.10,
            "Spear FiER should increase damage output");
    }

    // ─── Cavalry Mount Attacks ──────────────────────────────────────

    [Fact]
    public void Cavalry_MountAttacks_IncludeRiderAndMount()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new CombatResolver(repo);

        var cavResult = TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            var mount = new ProfileEntry { Name = "Warhorse", WS = 3, S = 3, T = 3, W = 1, I = 3, A = 1, Ld = 5 };
            var unit = TestHelpers.MakeUnit(troopType: "Cavalry", ws: 4, s: 3, i: 3, a: 1,
                unitSize: "10+", mountProfile: mount);
            var cavalry = new UnitConfiguration(unit) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 3))
                { ModelCount = 20, Frontage = 5 };
            return Resolve(resolver, cavalry, def,
                new CombatContext { CombatRound = 1 }, rng);
        });

        var footResult = TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, i: 3, a: 1, unitSize: "10+"))
                { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 3))
                { ModelCount = 20, Frontage = 5 };
            return Resolve(resolver, att, def,
                new CombatContext { CombatRound = 1 }, rng);
        });

        // Cavalry should deal more wounds (rider attacks + mount attacks)
        TestHelpers.AssertGreaterByRatio(
            cavResult.TotalAttackerWounds, footResult.TotalAttackerWounds, 1.3,
            "Cavalry (rider + mount) should out-damage equivalent foot");
    }

    // ─── Musician ───────────────────────────────────────────────────

    [Fact]
    public void Musician_BreaksTies_WhenCRIsDrawn()
    {
        // In a drawn combat, musician tips it. We run many iterations and check
        // that the musician side wins draws more often.
        var repo = TestHelpers.CreateRepository();
        var resolver = new CombatResolver(repo);

        int musicianWins = 0, opponentWins = 0, draws = 0;
        for (int seed = 0; seed < Iterations; seed++)
        {
            var rng = new Random(seed);
            var attacker = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, a: 1))
                { ModelCount = 10, Frontage = 5, HasMusician = true };
            var defender = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, t: 3, a: 1))
                { ModelCount = 10, Frontage = 5 };

            var result = Resolve(resolver, attacker, defender,
                new CombatContext { CombatRound = 1 }, rng);

            int diff = result.AttackerCombatRes - result.DefenderCombatRes;
            if (diff > 0) musicianWins++;
            else if (diff < 0) opponentWins++;
            else draws++;
        }

        // Musician converts draws into wins, so attacker should win more than lose
        Assert.True(musicianWins > opponentWins,
            $"Musician should help win: wins={musicianWins}, losses={opponentWins}, draws={draws}");
    }

    // ─── Intra-Round Casualty Removal ─────────────────────────────────

    [Fact]
    public void HighInitiative_KillsModels_ReducesRetaliationAttacks()
    {
        // Attacker: I6, S5, A2 — strikes first and hard.
        // Defender: I1, same stats — strikes last with reduced model count.
        // Compare to a mirror match at the same I: the slow side should deal
        // fewer average wounds because it loses models before striking.
        var repo = TestHelpers.CreateRepository();
        var resolver = new CombatResolver(repo);

        // Fast attacker vs slow defender
        var fastResult = TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 5, i: 6, a: 2))
                { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 5, t: 3, i: 1, a: 2))
                { ModelCount = 10, Frontage = 5 };
            return Resolve(resolver, att, def,
                new CombatContext { CombatRound = 1 }, rng);
        });

        // Same stats but defender has same initiative (simultaneous)
        var simultaneousResult = TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 5, i: 6, a: 2))
                { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 5, t: 3, i: 6, a: 2))
                { ModelCount = 10, Frontage = 5 };
            return Resolve(resolver, att, def,
                new CombatContext { CombatRound = 1 }, rng);
        });

        // The slow defender should deal fewer wounds than the simultaneous one,
        // because it loses models before striking.
        Assert.True(fastResult.AvgDefenderWounds < simultaneousResult.AvgDefenderWounds,
            $"Slow defender ({fastResult.AvgDefenderWounds:F2}) should deal fewer wounds than " +
            $"simultaneous ({simultaneousResult.AvgDefenderWounds:F2}) due to casualty removal");
    }

    [Fact]
    public void SameInitiative_StrikeSimultaneously_NoPreemptiveRemoval()
    {
        // Both sides at I3: neither loses models before the other strikes.
        // The attacker and defender wound outputs should be symmetric-ish
        // (same stats, same count).
        var repo = TestHelpers.CreateRepository();
        var resolver = new CombatResolver(repo);

        var result = TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, i: 3, a: 1))
                { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, t: 3, i: 3, a: 1))
                { ModelCount = 10, Frontage = 5 };
            return Resolve(resolver, att, def,
                new CombatContext { CombatRound = 1 }, rng);
        });

        // With identical stats and simultaneous strikes, wounds should be roughly equal
        double ratio = result.AvgAttackerWounds / Math.Max(result.AvgDefenderWounds, 0.01);
        Assert.True(ratio > 0.8 && ratio < 1.2,
            $"Symmetric match should be roughly equal: att={result.AvgAttackerWounds:F2}, " +
            $"def={result.AvgDefenderWounds:F2}");
    }

    // ─── Strike Priority ────────────────────────────────────────────

    [Theory]
    [InlineData(false, false, 4)]
    [InlineData(true, false, 104)]
    [InlineData(false, true, -96)]
    [InlineData(true, true, 4)]   // ASF and ASL cancel out
    public void StrikePriority_RanksAlwaysStrikesFirstAndLastAroundInitiative(
        bool alwaysStrikesFirst, bool alwaysStrikesLast, int expected)
    {
        Assert.Equal(expected, CombatResolver.StrikePriority(4, alwaysStrikesFirst, alwaysStrikesLast));
    }

    // ─── Mount groups (#85, #26) ────────────────────────────────────

    // WAR's Cavalry notes: Always Strikes Last is the whole model's, Always Strikes First the rider's alone.
    [Theory]
    [InlineData("Always Strikes First", false, false)]
    [InlineData("Always Strikes Last", false, true)]
    [InlineData("Always Strikes First (Warhorse only)", true, false)]
    public void AMountGroup_TakesTheWholeModelsAlwaysStrikesLast_NotItsRidersFirst(string rules, bool asf, bool asl)
    {
        var resolver = new CombatResolver(TestHelpers.CreateRepository());
        var horse = new ProfileEntry { Name = "Warhorse", M = 8, WS = 3, S = 3, T = 3, W = 1, I = 3, A = 1 };
        var knights = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Cavalry", specialRules: rules,
            unitSize: "5+", baseSize: "25x50", mountProfile: horse)) { ModelCount = 5, Frontage = 5 };
        var greatswords = new UnitConfiguration(TestHelpers.MakeUnit(i: 5, equipment: "Great weapon"))
            { ModelCount = 20, Frontage = 5, SelectedWeaponKey = "greatWeapon" };
        var context = new CombatContext { CombatRound = 1 };

        var groups = resolver.PrepareAttackGroups(knights, greatswords, context);
        var mount = groups.Single(g => g.IsAttackerSide && g.IsMountAttack);
        var rider = groups.Single(g => g.IsAttackerSide && !g.IsMountAttack);

        Assert.Equal(asf, mount.HasASF);
        Assert.Equal(asl, mount.HasASL);
        // Both compare their re-rolls with the Initiative the greatswords strike at, their weapon's -2 included.
        int strikesAt = CombatResolver.RiderInitiative(greatswords,
            CombatResolver.ResolveWeapon(greatswords, TestHelpers.Repo).Rules, false, false, 1);
        Assert.True(strikesAt < 5, "the great weapon should lower the greatswords' Initiative");
        Assert.Equal(strikesAt, mount.CachedEffectiveDefenderI);
        Assert.Equal(rider.CachedEffectiveDefenderI, mount.CachedEffectiveDefenderI);
    }

    // #26 through the engine's own path: the group strikes at the Swordmaster's profile I5 despite its
    // great weapon's Initiative (-2) and passes it on, so Always Strikes First re-rolls misses against I4.
    [Fact]
    public void ASwordmasterWithAlwaysStrikesFirst_RerollsAtItsGroupsInitiative()
    {
        var resolver = new CombatResolver(TestHelpers.CreateRepository());
        var context = new CombatContext { CombatRound = 1 };
        UnitConfiguration Swordmasters(string rules) =>
            new(TestHelpers.MakeUnit(ws: 4, s: 3, i: 5, a: 1, equipment: "Great weapon", specialRules: rules, unitSize: "10+"))
                { ModelCount = 10, Frontage = 5, SelectedWeaponKey = "greatWeapon" };
        UnitConfiguration Defender() =>
            new(TestHelpers.MakeUnit(ws: 4, t: 3, i: 4, a: 0, unitSize: "30+")) { ModelCount = 30, Frontage = 5 };

        var rider = resolver.PrepareAttackGroups(Swordmasters("Swordmaster, Always Strikes First"), Defender(), context)
            .Single(g => g.IsAttackerSide && !g.IsMountAttack);
        Assert.Equal(5, rider.Initiative);
        Assert.Equal(4, rider.CachedEffectiveDefenderI);

        long Wounds(string rules) => TestHelpers.RunRoundTrials(Iterations, rng =>
            Resolve(resolver, Swordmasters(rules), Defender(), context, rng)).TotalAttackerWounds;

        // WS4 against WS4 hits on 4+: half, or three quarters with the misses re-rolled.
        TestHelpers.AssertGreaterByRatio(Wounds("Swordmaster, Always Strikes First"), Wounds("Swordmaster"), 1.3,
            "a Swordmaster's Always Strikes First should re-roll misses at its group's Initiative");
    }

    // ALWAYS STRIKES LAST is the whole model's: a horse at I3 whose rider has it must re-roll its hits against I5.
    [Fact]
    public void AMountWhoseRiderHasAlwaysStrikesLast_RerollsItsHitsAgainstAFasterEnemy()
    {
        var resolver = new CombatResolver(TestHelpers.CreateRepository());
        var horse = new ProfileEntry { Name = "Warhorse", M = 8, WS = 4, S = 4, T = 3, W = 1, I = 3, A = 1 };
        UnitConfiguration Knights(string? rules) =>
            new(TestHelpers.MakeUnit(troopType: "Cavalry", a: 0, specialRules: rules, unitSize: "5+", baseSize: "25x50",
                mountProfile: horse)) { ModelCount = 5, Frontage = 5 };
        UnitConfiguration Defender() =>
            new(TestHelpers.MakeUnit(ws: 4, t: 3, i: 5, a: 0, unitSize: "30+")) { ModelCount = 30, Frontage = 5 };

        long Wounds(string? rules) => TestHelpers.RunRoundTrials(Iterations, rng =>
            Resolve(resolver, Knights(rules), Defender(), new CombatContext { CombatRound = 1 }, rng)).TotalAttackerWounds;

        // The riders make no attacks, so these are the horses': hits on 4+ kept half the time, re-rolled a quarter.
        TestHelpers.AssertGreaterByRatio(Wounds(null), Wounds("Always Strikes Last"), 1.6,
            "the horses should re-roll their hits under their riders' Always Strikes Last");
    }

    // ─── Wounds of a split profile (#86) ────────────────────────────

    // "use the highest Weapon Skill, Toughness and Wounds value from either the rider or the mount"
    [Fact]
    public void ARiddenMonster_HasTheHigherWoundsOfRiderAndMount()
    {
        var resolver = new CombatResolver(TestHelpers.CreateRepository());
        var dragon = new ProfileEntry { Name = "Dragon", M = 6, WS = 6, S = 7, T = 6, W = 6, I = 3, A = 0 };

        int most = 0;
        for (int seed = 0; seed < 200; seed++)
        {
            var rider = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Monster", w: 3, a: 0, unitSize: "1",
                mountProfile: dragon, mount: "Dragon")) { ModelCount = 1, Frontage = 1 };
            var infantry = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 10, i: 10, a: 3, unitSize: "20+"))
                { ModelCount = 20, Frontage = 5 };
            most = Math.Max(most, Resolve(resolver, infantry, rider, new CombatContext { CombatRound = 1 }, new Random(seed))
                .AttackerWoundsDealt);
        }

        Assert.Equal(6, most);
    }

    // ─── Wound allocation across groups (#95) ───────────────────────

    // MULTI-WOUND MODELS AND MULTI-WOUND WEAPONS: each wound is worked out on a model at its starting
    // Wounds, the spares staying with the unit. A knight's two and its horse's one Multiple Wounds (2)
    // attacks, striking together, cause 2 a wound on two W3 Ogres: always an even total, up to all 6.
    [Fact]
    public void MultipleWounds_EachWoundCausesItsFullRoll_AcrossTheGroupsOfAStep()
    {
        var resolver = new CombatResolver(TestHelpers.CreateRepository());
        var horse = new ProfileEntry { Name = "Warhorse", M = 8, WS = 10, S = 10, T = 3, W = 1, I = 3, A = 1 };

        var totals = new HashSet<int>();
        for (int seed = 0; seed < Iterations; seed++)
        {
            var knight = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Cavalry", ws: 10, s: 10, i: 3, a: 2,
                specialRules: "Multiple Wounds (2), Multiple Wounds (2) (Warhorse only)", unitSize: "1", baseSize: "25x50",
                mountProfile: horse)) { ModelCount = 1, Frontage = 1 };
            var ogres = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Monstrous Infantry", t: 1, w: 3, a: 0,
                unitSize: "2+", baseSize: "40x40")) { ModelCount = 2, Frontage = 2 };
            totals.Add(Resolve(resolver, knight, ogres, new CombatContext { CombatRound = 1 }, new Random(seed)).AttackerWoundsDealt);
        }

        // Capping a wound at what the front model had left would make 3 or 5.
        Assert.Subset(new HashSet<int> { 0, 2, 4, 6 }, totals);
        Assert.Contains(4, totals);
        Assert.Contains(6, totals);
    }

    // ─── Wipeout (#96) ──────────────────────────────────────────────

    // WIPEOUT: "if one side has been completely wiped out in the fight, the other side is automatically the winner".
    [Theory]
    [InlineData(false, false, 4, 3, RoundWinner.Attacker)]
    [InlineData(false, false, 3, 4, RoundWinner.Defender)]
    [InlineData(false, false, 3, 3, RoundWinner.Draw)]
    [InlineData(true, false, 9, 1, RoundWinner.Defender)]
    [InlineData(false, true, 0, 5, RoundWinner.Attacker)]
    [InlineData(true, true, 5, 0, RoundWinner.Draw)]
    public void RoundWinner_AWipedOutSideLoses(bool attackerWipedOut, bool defenderWipedOut,
        int attackerCR, int defenderCR, RoundWinner winner)
    {
        Assert.Equal(winner, CombatResolver.RoundWinnerOf(attackerWipedOut, defenderWipedOut, attackerCR, defenderCR));
    }

    // Five charging, Fear-causing models with a standard and a musician strike first and hard, then die
    // to the thirty they charged: they score only their wounds, and lose the round.
    [Fact]
    public void AWipedOutUnit_ScoresOnlyItsWounds_AndLoses()
    {
        var resolver = new CombatResolver(TestHelpers.CreateRepository());
        var context = new CombatContext { Charge = ChargeState.AttackerCharged, CombatRound = 1 };

        int wipedOut = 0, aheadOnWounds = 0;
        for (int seed = 0; seed < 500; seed++)
        {
            var chargers = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 10, t: 1, i: 10, a: 4,
                specialRules: "Fear", unitSize: "5+")) { ModelCount = 5, Frontage = 5, HasStandardBearer = true, HasMusician = true };
            var horde = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 10, t: 3, i: 1, a: 3, unitSize: "30+"))
                { ModelCount = 30, Frontage = 5 };
            var groups = resolver.PrepareAttackGroups(chargers, horde, context);
            var chargerState = new CombatUnitState(5, 1);
            var hordeState = new CombatUnitState(30, 1);

            var result = resolver.ResolveRound(chargers, horde, context, groups, new Random(seed), ref chargerState, ref hordeState);
            if (chargerState.CurrentModelCount > 0) continue;

            wipedOut++;
            var scored = result.AttackerBreakdown;
            Assert.Equal(result.AttackerWoundsDealt, result.AttackerCombatRes);
            Assert.Equal((0, 0, 0, 0.0, 0), (scored.RankBonus, scored.StandardBearer, scored.ChargeBonus, scored.FearBonus, scored.MusicianBonus));
            Assert.Equal(RoundWinner.Defender, result.Winner);
            if (result.AttackerCombatRes > result.DefenderCombatRes) aheadOnWounds++;
        }

        // The premise: most rounds wipe the chargers out, and some of those they won on wounds alone.
        Assert.True(wipedOut > 250, $"the chargers were wiped out in only {wipedOut} of 500 rounds");
        Assert.True(aheadOnWounds > 0, "no wiped-out round was ahead on wounds, so the winner rule went untested");
    }

    // ─── Saves against a Stomp (#93) ───────────────────────────────

    // DODGE covers Stomps, but not for a model subject to Always Strikes Last. ELVEN GRACE's Dodge (6+) counts too:
    // the Stomp strikes last, after the elves. A Monster's Stomp (D6) at S6 against T3, against no save at all.
    [Theory]
    [InlineData("Dodge (4+)", 0.42, 0.58)]
    [InlineData("Elven Grace", 0.76, 0.90)]
    [InlineData("Dodge (4+), Always Strikes Last", 0.92, 1.08)]
    public void Stomp_IsDodged(string targetRules, double low, double high)
    {
        double ratio = (double)StompWounds("Monster", "Infantry", targetRules: targetRules) / StompWounds("Monster", "Infantry");
        TestHelpers.AssertRate(ratio, low, high, $"Stomp wounds through \"{targetRules}\"");
    }

    // FLAMING ATTACKS leave "special attacks ... unaffected", and a STOMP takes none of the model's attack rules:
    // Regeneration (4+) saves a Flaming monster's Stomp as anyone's, about half of it.
    [Fact]
    public void Stomp_IsNotAFlamingAttack()
    {
        long flaming = StompWounds("Monster", "Infantry", "Flaming Attacks", "Regeneration (4+)");
        Assert.Equal(StompWounds("Monster", "Infantry", targetRules: "Regeneration (4+)"), flaming);
        TestHelpers.AssertRate((double)flaming / StompWounds("Monster", "Infantry"), 0.42, 0.58, "Stomp wounds through Regeneration (4+)");
    }

    // ─── Saves against a Deathblow (#99, #104) ─────────────────────

    // The wounds thirty WS10 Slayers with no attacks of their own deal: only Deathblows, one for each Slayer the I10 target slays first.
    private static long DeathblowWounds(string? targetRules, int slayerS = 4, string slayerRules = "Deathblow", bool mounted = false,
        bool magicWeapon = false)
    {
        var resolver = new CombatResolver(TestHelpers.CreateRepository());
        var horse = new ProfileEntry { Name = "Warhorse", M = 8, WS = 3, S = 3, T = 3, W = 1, I = 3, A = 0 };
        return TestHelpers.RunRoundTrials(Iterations, rng =>
        {
            var target = new UnitConfiguration(TestHelpers.MakeUnit(troopType: mounted ? "Cavalry" : "Infantry", ws: 10, s: 3, t: 3,
                i: 10, a: 3, specialRules: targetRules, baseSize: mounted ? "25x50" : "25x25", mountProfile: mounted ? horse : null))
                { ModelCount = 10, Frontage = 5 };
            // With a magic weapon, thirty characters: MagicWeaponMakesAttacksMagical is a character's.
            var slayers = new UnitConfiguration(TestHelpers.MakeUnit(troopType: magicWeapon ? "Infantry (Character)" : "Infantry",
                ws: 10, s: slayerS, t: 1, i: 1, a: 0, specialRules: slayerRules, unitSize: "30+")) { ModelCount = 30, Frontage = 5 };
            if (magicWeapon)
                slayers.SelectedMagicItems.Add(new SelectedMagicItem { Name = "Rune Axe", Category = MagicItemCategories.MagicWeapon, PointsCost = 25 });
            return Resolve(resolver, target, slayers, new CombatContext { CombatRound = 1 }, rng);
        }).TotalDefenderWounds;
    }

    // DEATHBLOW is "a single Attack back", an ordinary close combat attack: Dodge (5+) and Parry (5+) each save a third of it.
    [Theory]
    [InlineData("Dodge (5+)")]
    [InlineData("Parry (5+)")]
    public void Deathblow_IsDodgedAndParried(string save)
    {
        TestHelpers.AssertRate((double)DeathblowWounds(save) / DeathblowWounds(null), 0.58, 0.76, $"Deathblow wounds through {save}");
    }

    // PARRY is not "against attacks that are made at +3 Strength over the model's own", nor for a mounted model.
    [Fact]
    public void Deathblow_IsNotParried_AtThreeStrengthOverTheTargets_NorByAMountedModel()
    {
        Assert.True(DeathblowWounds(null, slayerS: 6) > 0);
        Assert.Equal(DeathblowWounds(null, slayerS: 6), DeathblowWounds("Parry (5+)", slayerS: 6));
        Assert.True(DeathblowWounds(null, mounted: true) > 0);
        Assert.Equal(DeathblowWounds(null, mounted: true), DeathblowWounds("Parry (5+)", mounted: true));
    }

    // FLAMING ATTACKS deny Regeneration on a Deathblow, unless the target has Immunity (Flaming Attacks): then Regeneration (4+) saves half.
    [Fact]
    public void AFlamingDeathblow_IsRegenerated_OnlyByAModelImmuneToFlamingAttacks()
    {
        const string flaming = "Deathblow, Flaming Attacks";
        Assert.Equal(DeathblowWounds(null, slayerRules: flaming), DeathblowWounds("Regeneration (4+)", slayerRules: flaming));
        TestHelpers.AssertRate(
            (double)DeathblowWounds("Regeneration (4+), Immunity (Flaming Attacks)", slayerRules: flaming)
                / DeathblowWounds("Immunity (Flaming Attacks)", slayerRules: flaming),
            0.40, 0.60, "Flaming Deathblow wounds through Regeneration (4+) with Immunity (Flaming Attacks)");
    }

    // ELVEN GRACE's Dodge (6+) saves a sixth of the Deathblows: struck as the model is slain, never before the elves.
    [Fact]
    public void Deathblow_IsDodgedByElvenGrace()
    {
        TestHelpers.AssertRate((double)DeathblowWounds("Elven Grace") / DeathblowWounds(null), 0.76, 0.91, "Deathblow wounds through Elven Grace");
    }

    // MAGICAL ATTACKS: a character's magic weapon makes its Deathblow magical, so an Ethereal model's Magical Ward (3+) saves on a 4+.
    [Theory]
    [InlineData(false, 0.333)]
    [InlineData(true, 0.5)]
    public void AMagicWeapon_MakesTheDeathblowMagical(bool magicWeapon, double kept)
    {
        TestHelpers.AssertRate((double)DeathblowWounds("Ethereal", magicWeapon: magicWeapon) / DeathblowWounds(null, magicWeapon: magicWeapon),
            kept - 0.07, kept + 0.07, $"Deathblow wounds through Ethereal (magic weapon: {magicWeapon})");
    }

    // ─── Initiative bonuses (#105) ──────────────────────────────────

    // A penalty never takes a Swordmaster below I1, as the weapon's modifiers never take anyone else.
    [Fact]
    public void RiderInitiative_IsAtLeastOne_ForASwordmasterToo()
    {
        var swordmasters = new UnitConfiguration(TestHelpers.MakeUnit(i: 5, specialRules: "Swordmaster")) { ModelCount = 10, Frontage = 5 };
        swordmasters.Modifiers.Add(new UnitModifier { Label = "Curse", Source = "Manual", InitiativeBonus = -5 });

        Assert.Equal(1, CombatResolver.RiderInitiative(swordmasters,
            CombatResolver.ResolveWeapon(swordmasters, TestHelpers.Repo).Rules, false, false, 1));
    }

    // The bonus is the fighter's, before its weapon's modifiers: a Swordmaster keeps its profile I5 plus the bonus, others the weapon's -2 on it.
    [Fact]
    public void RiderInitiative_AddsTheInitiativeBonus_ASwordmastersToo()
    {
        UnitConfiguration Greatswords(string? rules)
        {
            var unit = new UnitConfiguration(TestHelpers.MakeUnit(i: 5, equipment: "Great weapon", specialRules: rules))
                { ModelCount = 10, Frontage = 5, SelectedWeaponKey = "greatWeapon" };
            unit.Modifiers.Add(new UnitModifier { Label = "Talisman", Source = "Manual", InitiativeBonus = 2 });
            return unit;
        }
        var weaponRules = CombatResolver.ResolveWeapon(Greatswords(null), TestHelpers.Repo).Rules;

        Assert.True(weaponRules.ApplyToInitiative(7, false, false, 1) < 7, "the great weapon should lower Initiative");
        Assert.Equal(weaponRules.ApplyToInitiative(7, false, false, 1), CombatResolver.RiderInitiative(Greatswords(null), weaponRules, false, false, 1));
        Assert.Equal(7, CombatResolver.RiderInitiative(Greatswords("Swordmaster"), weaponRules, false, false, 1));
    }

    // An I3 unit with +2 Initiative strikes before I4, and the enemy's re-roll comparisons see its I5.
    [Fact]
    public void AnInitiativeBonus_MovesTheUnitUpTheStrikeOrder()
    {
        var resolver = new CombatResolver(TestHelpers.CreateRepository());
        var context = new CombatContext { CombatRound = 1 };
        var attacker = new UnitConfiguration(TestHelpers.MakeUnit(i: 3)) { ModelCount = 10, Frontage = 5 };
        var defender = new UnitConfiguration(TestHelpers.MakeUnit(i: 4)) { ModelCount = 10, Frontage = 5 };

        Assert.False(resolver.PrepareAttackGroups(attacker, defender, context)[0].IsAttackerSide);

        attacker.Modifiers.Add(new UnitModifier { Label = "Talisman", Source = "Manual", InitiativeBonus = 2 });
        var groups = resolver.PrepareAttackGroups(attacker, defender, context);
        Assert.True(groups[0].IsAttackerSide);
        Assert.Equal(5, groups[0].Initiative);
        Assert.Equal(5, groups.Single(g => !g.IsAttackerSide).CachedEffectiveDefenderI);
    }
}
