using Warhammer.Calculator;
using Warhammer.Calculator.Models;
using Warhammer.Models.Domain;
using Warhammer.Models.Json;
using Warhammer.Services;

namespace Warhammer.Tests;

public class AttackResolverTests
{
    private const int Iterations = 2_000;

    private static AttackResult RunSingle(
        IGameDataRepository repo, AttackResolver resolver,
        UnitConfiguration attacker, UnitConfiguration defender,
        CombatContext context, Random rng,
        bool isMountAttack = false, bool isAttackerSide = true)
    {
        var weapon = repo.GetWeapon(attacker.SelectedWeapon) ?? repo.GetHandWeapon();
        int defBaseArmour = resolver.ComputeBaseArmour(defender);
        return resolver.ResolveAttacks(attacker, defender, weapon, context, isMountAttack, isAttackerSide,
            weapon.Rules, 7, rng, defBaseArmour);
    }

    // ─── Hit Rate ───────────────────────────────────────────────────

    [Fact]
    public void HitRate_WS4vWS4_Around50Percent()
    {
        // WS4 vs WS4 needs 4+ to hit = 50%
        // 5 attacks per iteration (front rank). Expected hit rate ≈ 0.50
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);

        var agg = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, a: 1)) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, t: 3)) { ModelCount = 10, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        // 10 attacks per iteration (5 front + 5 support with 1A each)
        double hitRate = agg.HitRate(10);
        TestHelpers.AssertRate(hitRate, 0.45, 0.55, "WS4 vs WS4 hit rate");
    }

    [Fact]
    public void HitRate_WS2vWS6_Need5Plus()
    {
        // WS2 vs WS6: defender > 2× attacker WS → need 5+ = 33.3%
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);

        var agg = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 2, s: 3, a: 1)) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 6, t: 3)) { ModelCount = 10, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        double hitRate = agg.HitRate(10);
        TestHelpers.AssertRate(hitRate, 0.28, 0.39, "WS2 vs WS6 hit rate (need 5+)");
    }

    // ─── Wound Rate ─────────────────────────────────────────────────

    [Fact]
    public void WoundRate_S3vT3_Around50Percent()
    {
        // S3 vs T3 needs 4+ to wound = 50%
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);

        var agg = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 3, a: 1)) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 1, t: 3)) { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        // WS10 vs WS1 = 3+ to hit ≈ 66.7%. Then S3 vs T3 = 4+ ≈ 50%.
        // Expected wounds/hit ≈ 0.50
        double woundsPerHit = agg.TotalHits > 0 ? (double)agg.TotalWounds / agg.TotalHits : 0;
        TestHelpers.AssertRate(woundsPerHit, 0.44, 0.56, "S3 vs T3 wound rate per hit");
    }

    // ─── Killing Blow ───────────────────────────────────────────────

    [Fact]
    public void KillingBlow_VsInfantry_TriggersOnNatural6ToWound()
    {
        // KB triggers on natural 6 to wound vs Infantry. With enough iterations,
        // KB should be ~16.7% of successful wounds (the 6s that wounded).
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);

        var agg = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 4, a: 2, specialRules: "Killing Blow"))
                { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 3, w: 1))
                { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        Assert.True(agg.TotalKBWounds > 0, "KB should trigger over many iterations");
        // KB wounds should be a meaningful fraction of total wounds
        double kbFraction = (double)agg.TotalKBWounds / agg.TotalWounds;
        TestHelpers.AssertRate(kbFraction, 0.05, 0.40, "KB fraction of wounds");
    }

    [Fact]
    public void KillingBlow_VsMonster_NeverTriggers()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);

        var agg = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 4, a: 3, specialRules: "Killing Blow"))
                { ModelCount = 5, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Monster", ws: 3, t: 5, w: 4))
                { ModelCount = 1, Frontage = 1 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        Assert.Equal(0, agg.TotalKBWounds);
    }

    // ─── Ward Save ──────────────────────────────────────────────────

    [Fact]
    public void WardSave4Plus_BlocksAboutHalfOfWounds()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);

        var withWard = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 4, a: 2)) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 3, specialRules: "Ward save (4+)"))
                { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        var noWard = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 4, a: 2)) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 3))
                { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        // Ward (4+) blocks 50% → wounds with ward should be ~50% of wounds without
        double ratio = (double)withWard.TotalUnsaved / noWard.TotalUnsaved;
        TestHelpers.AssertRate(ratio, 0.35, 0.65, "Ward save (4+) wound reduction ratio");
    }

    // ─── Flaming vs Regeneration ────────────────────────────────────

    [Fact]
    public void FlamingAttacks_NegatesRegeneration()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);

        var flaming = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 4, a: 2, specialRules: "Flaming Attacks"))
                { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 3, specialRules: "Regeneration"))
                { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        var normal = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 4, a: 2))
                { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 3, specialRules: "Regeneration"))
                { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        // Flaming negates Regen (4+), so flaming should deal ~2x the wounds
        TestHelpers.AssertGreaterByRatio(flaming.TotalUnsaved, normal.TotalUnsaved, 1.3,
            "Flaming vs Regen should deal significantly more wounds");
    }

    // ─── Hatred ─────────────────────────────────────────────────────

    [Fact]
    public void Hatred_RerollMisses_IncreasesHitsByAbout33Percent()
    {
        // Hatred rerolls missed hits. WS3 vs WS4 = need 5+ (33% base).
        // With reroll: 1 - (2/3)^2 ≈ 55.6%. So hatred should boost hits by ~67%.
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);

        var withHatred = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, s: 3, a: 1, specialRules: "Hatred"))
                { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, t: 3))
                { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        var noHatred = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, s: 3, a: 1))
                { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, t: 3))
                { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        // Hatred should boost hits by at least 30%
        TestHelpers.AssertGreaterByRatio(withHatred.TotalHits, noHatred.TotalHits, 1.30,
            "Hatred reroll should increase hits significantly");
    }

    // ─── Armour Saves ───────────────────────────────────────────────

    [Fact]
    public void HeavyArmourAndShield_ReducesWoundsByAboutHalf()
    {
        // Heavy armour (4+) + shield (+1) = 3+ save vs S3 (no modifier).
        // 3+ save blocks 4/6 ≈ 66.7%. So armoured wounds ≈ 33% of naked.
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);

        var armoured = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, a: 2)) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 3, equipment: "Hand weapon, heavy armour, shield"))
                { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        var naked = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, a: 2)) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 3))
                { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        // Heavy armour + shield at S3 should block most wounds
        double ratio = (double)armoured.TotalUnsaved / naked.TotalUnsaved;
        TestHelpers.AssertRate(ratio, 0.15, 0.55, "Heavy armour + shield wound reduction");
    }

    // ─── Impact Hits ────────────────────────────────────────────────

    [Fact]
    public void ImpactHits_OnCharge_DealsExpectedWounds()
    {
        // Impact Hits (1) × 5 front rank models = 5 auto-hits.
        // S3 vs T3 = 4+ to wound = 50%. So ~2.5 wounds per iteration (before saves).
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);

        int totalWounds = 0;
        for (int seed = 0; seed < Iterations; seed++)
        {
            var rng = new Random(seed);
            var charger = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Cavalry", s: 3, specialRules: "Impact Hits (1)"))
                { ModelCount = 5, Frontage = 5 };
            var target = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 3))
                { ModelCount = 10, Frontage = 5 };
            var context = new CombatContext { Charge = ChargeState.AttackerCharged, CombatRound = 1 };
            int targetBaseArmour = resolver.ComputeBaseArmour(target);
            totalWounds += resolver.ResolveImpactHits(charger, target, context, rng, targetBaseArmour);
        }

        double avg = (double)totalWounds / Iterations;
        // 5 hits × 50% wound × 100% unsaved (no armour) ≈ 2.5
        TestHelpers.AssertRate(avg, 1.5, 3.5, "Impact hits avg wounds");
    }

    [Fact]
    public void OgreCharge_ImpactHitStrength_TakesAtMost2FromRanks()
    {
        // Ogre Charge adds the current Rank Bonus, at most +2 for a charger: four ranks of S4 Bulls strike at S6.
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { Charge = ChargeState.AttackerCharged, CombatRound = 1 };
        var target = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 6)) { ModelCount = 20, Frontage = 5 };
        int targetBaseArmour = resolver.ComputeBaseArmour(target);

        UnitConfiguration Bulls(int models, int s) =>
            new(TestHelpers.MakeUnit(troopType: "Monstrous Infantry", s: s, w: 3, specialRules: "Ogre Charge",
                unitSize: "3+", baseSize: "40x40")) { ModelCount = models, Frontage = 3 };
        int Wounds(UnitConfiguration bulls, int seed) =>
            resolver.ResolveImpactHits(bulls, target, context, new Random(seed), targetBaseArmour);

        // One rank of three is the reference: the same front rank and hits, no bonus from ranks.
        var fourRanks = Bulls(12, s: 4);
        var atS5 = Bulls(3, s: 5);
        var atS6 = Bulls(3, s: 6);
        var atS7 = Bulls(3, s: 7);
        Assert.Equal(3, fourRanks.RankBonus);
        Assert.Equal(0, atS6.RankBonus);

        bool s5Differs = false, s7Differs = false;
        for (int seed = 0; seed < 200; seed++)
        {
            Assert.Equal(Wounds(atS6, seed), Wounds(fourRanks, seed));
            s5Differs |= Wounds(atS5, seed) != Wounds(atS6, seed);
            s7Differs |= Wounds(atS7, seed) != Wounds(atS6, seed);
        }
        // The controls: against T6, S5 wounds on 5+ and S7 on 3+, so +1 or +3 would not match S6's 4+.
        Assert.True(s5Differs);
        Assert.True(s7Differs);
    }

    [Fact]
    public void LanceFormation_ImpactHitStrength_TakesNothingFromRanks()
    {
        // WAR's Lance Formation says nothing about impact hits: nine knights in formation (+2) strike at their own S4.
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { Charge = ChargeState.AttackerCharged, CombatRound = 1 };
        var target = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 6)) { ModelCount = 20, Frontage = 5 };
        int targetBaseArmour = resolver.ComputeBaseArmour(target);

        // No mount profile, so the hits are struck with the unit's own rules, Lance Formation among them.
        UnitConfiguration Knights(int models, int s) =>
            new(TestHelpers.MakeUnit(troopType: "Cavalry", s: s, specialRules: "Lance Formation, Impact Hits (1)",
                unitSize: "3+", baseSize: "25x50")) { ModelCount = models, Frontage = 3 };
        int Wounds(UnitConfiguration knights, int seed) =>
            resolver.ResolveImpactHits(knights, target, context, new Random(seed), targetBaseArmour);

        // One rank of three is the reference: the same front rank and hits, no bonus from ranks.
        var threeRanks = Knights(9, s: 4);
        var atS4 = Knights(3, s: 4);
        var atS6 = Knights(3, s: 6);
        Assert.True(threeRanks.InLanceFormation);
        Assert.Equal(2, threeRanks.RankBonus);
        Assert.Equal(0, atS4.RankBonus);

        bool s6Differs = false;
        for (int seed = 0; seed < 200; seed++)
        {
            Assert.Equal(Wounds(atS4, seed), Wounds(threeRanks, seed));
            s6Differs |= Wounds(atS6, seed) != Wounds(atS4, seed);
        }
        // The control: against T6, S6 wounds on 4+ and S4 on 6+, so a +2 from ranks would have shown.
        Assert.True(s6Differs);
    }

    // ─── Predatory Fighter ──────────────────────────────────────────

    [Fact]
    public void PredatoryFighter_GeneratesExtraHits_OnNatural6()
    {
        // PF generates an extra attack on each natural 6 to hit.
        // Base hit rate WS4v3 = 3+ (66.7%). Of those, 1/6 are natural 6s → extra attacks.
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);

        var withPF = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 4, a: 2, specialRules: "Predatory Fighter"))
                { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 3))
                { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        var noPF = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 4, a: 2))
                { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 3))
                { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        // PF should increase hits by ~16.7% (one extra attack per natural 6)
        TestHelpers.AssertGreaterByRatio(withPF.TotalHits, noPF.TotalHits, 1.08,
            "Predatory Fighter should noticeably increase hits");
    }

    // ─── Murderous Prowess ──────────────────────────────────────────

    [Fact]
    public void MurderousProwess_RerollOnesToWound_IncreasesWounds()
    {
        // MP rerolls 1s to wound. S3 vs T4 = need 5+ (33.3%).
        // 1s are 16.7% of rolls; rerolling them: +16.7% × 33.3% ≈ +5.6% wounds.
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);

        var withMP = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, a: 2, specialRules: "Murderous Prowess"))
                { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 4))
                { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        var noMP = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, a: 2))
                { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 4))
                { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        TestHelpers.AssertGreaterByRatio(withMP.TotalWounds, noMP.TotalWounds, 1.03,
            "Murderous Prowess should increase wounds");
    }

    // ─── Tier 3 Roll Modifiers ──────────────────────────────────────

    [Fact]
    public void ToHitModifier_Minus1_IncreasesHitRate()
    {
        // WS4 vs WS4 = need 4+ (50%). With ToHitModifier -1, need 3+ (66.7%).
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);

        var baseline = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, a: 1)) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, t: 3)) { ModelCount = 10, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        var modified = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, a: 1)) { ModelCount = 10, Frontage = 5 };
            att.Modifiers.Add(new UnitModifier { ToHitModifier = -1 });
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, t: 3)) { ModelCount = 10, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        TestHelpers.AssertGreaterByRatio(modified.TotalHits, baseline.TotalHits, 1.25,
            "ToHitModifier -1 should boost hit rate from ~50% to ~67%");
    }

    [Fact]
    public void ToHitModifier_Plus1_DecreasesHitRate()
    {
        // WS4 vs WS4 = need 4+ (50%). With ToHitModifier +1, need 5+ (33.3%).
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);

        var baseline = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, a: 1)) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, t: 3)) { ModelCount = 10, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        var modified = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, a: 1)) { ModelCount = 10, Frontage = 5 };
            att.Modifiers.Add(new UnitModifier { ToHitModifier = 1 });
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, t: 3)) { ModelCount = 10, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        TestHelpers.AssertGreaterByRatio(baseline.TotalHits, modified.TotalHits, 1.35,
            "ToHitModifier +1 should reduce hit rate from ~50% to ~33%");
    }

    [Fact]
    public void FixedToHit_2Plus_HitsAlmost_Always()
    {
        // Fixed 2+ = 83.3% hit rate regardless of WS matchup.
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);

        var agg = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 1, s: 3, a: 1)) { ModelCount = 10, Frontage = 5 };
            att.Modifiers.Add(new UnitModifier { FixedToHit = 2 });
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, t: 3)) { ModelCount = 10, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        // WS1 vs WS10 would normally need 5+ (33.3%). Fixed 2+ = 83.3%.
        double hitRate = agg.HitRate(10);
        TestHelpers.AssertRate(hitRate, 0.78, 0.88, "FixedToHit 2+ hit rate");
    }

    [Fact]
    public void ToWoundModifier_Minus1_IncreasesWoundRate()
    {
        // S3 vs T3 = need 4+ (50%). With ToWoundModifier -1, need 3+ (66.7%).
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);

        var baseline = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 3, a: 1)) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 1, t: 3)) { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        var modified = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 3, a: 1)) { ModelCount = 10, Frontage = 5 };
            att.Modifiers.Add(new UnitModifier { ToWoundModifier = -1 });
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 1, t: 3)) { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        TestHelpers.AssertGreaterByRatio(modified.TotalWounds, baseline.TotalWounds, 1.25,
            "ToWoundModifier -1 should boost wound rate from ~50% to ~67%");
    }

    [Fact]
    public void FixedToWound_2Plus_WoundsAlmostAlways()
    {
        // Fixed 2+ = 83.3% wound rate regardless of S vs T.
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);

        var agg = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 1, a: 1)) { ModelCount = 10, Frontage = 5 };
            att.Modifiers.Add(new UnitModifier { FixedToWound = 2 });
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 1, t: 10)) { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        // S1 vs T10 would normally need 6+ (16.7%). Fixed 2+ = 83.3%.
        double woundsPerHit = agg.TotalHits > 0 ? (double)agg.TotalWounds / agg.TotalHits : 0;
        TestHelpers.AssertRate(woundsPerHit, 0.78, 0.88, "FixedToWound 2+ wound rate per hit");
    }

    [Fact]
    public void RerollFailedToHit_IncreasesHitRate()
    {
        // WS4 vs WS4 = need 4+ (50%). With reroll: 1 - (0.5)^2 = 75%.
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);

        var baseline = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, a: 1)) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, t: 3)) { ModelCount = 10, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        var rerolling = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, a: 1)) { ModelCount = 10, Frontage = 5 };
            att.Modifiers.Add(new UnitModifier { RerollFailedToHit = true });
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, t: 3)) { ModelCount = 10, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        // Rerolling misses at 50% base → 75% effective. ~50% increase in hits.
        TestHelpers.AssertGreaterByRatio(rerolling.TotalHits, baseline.TotalHits, 1.35,
            "RerollFailedToHit should boost hits significantly");
    }

    [Fact]
    public void RerollFailedToWound_IncreasesWoundRate()
    {
        // S3 vs T3 = need 4+ (50%). With reroll: 1 - (0.5)^2 = 75%.
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);

        var baseline = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 3, a: 1)) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 1, t: 3)) { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        var rerolling = TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 3, a: 1)) { ModelCount = 10, Frontage = 5 };
            att.Modifiers.Add(new UnitModifier { RerollFailedToWound = true });
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 1, t: 3)) { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, new CombatContext { CombatRound = 1 }, rng);
        });

        TestHelpers.AssertGreaterByRatio(rerolling.TotalWounds, baseline.TotalWounds, 1.35,
            "RerollFailedToWound should boost wounds significantly");
    }

    // ─── Mount attacks and the rider's rules (#85) ─────────────────

    // WAR's Cavalry notes: a unit's rules are its riders', save a whole-model list without Hatred or
    // Always Strikes First. So a mount re-rolls with neither, unless the book scopes it to the mount.
    [Theory]
    [InlineData("Hatred")]
    [InlineData("Always Strikes First")]
    public void AMountAttack_DoesNotRerollWithItsRidersRules(string riderRule)
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { CombatRound = 1 };
        var infantry = new UnitConfiguration(TestHelpers.MakeUnit(ws: 6, t: 3, i: 1)) { ModelCount = 20, Frontage = 5 };

        long MountHits(string? rules) => TestHelpers.RunAttackTrials(Iterations, rng =>
            RunSingle(repo, resolver, Cavalry(rules), infantry, context, rng, isMountAttack: true)).TotalHits;

        Assert.Equal(MountHits(null), MountHits(riderRule));
        // The control: scoped to the Warhorse (I5 against I1), the rule does re-roll its misses.
        TestHelpers.AssertGreaterByRatio(MountHits($"{riderRule} (Warhorse only)"), MountHits(null), 1.2,
            "a rule scoped to the mount re-rolls the mount's misses");
    }

    // A WS1 S1 rider on a WS3 S4 I5 warhorse, five wide.
    private static UnitConfiguration Cavalry(string? rules) =>
        new(TestHelpers.MakeUnit(troopType: "Cavalry", ws: 1, s: 1, a: 1, specialRules: rules, unitSize: "5+",
            baseSize: "25x50", mountProfile: new ProfileEntry { Name = "Warhorse", M = 8, WS = 3, S = 4, T = 3, W = 1, I = 5, A = 1 }))
            { ModelCount = 5, Frontage = 5 };

    // ─── Attacker Initiative for the re-rolls (#26) ────────────────

    [Fact]
    public void ASwordmasterWithAlwaysStrikesFirst_RerollsAtItsProfileInitiative()
    {
        // A great weapon's Initiative (-2) would put I5 at 3, under the defender's 4; a Swordmaster
        // keeps its 5, so Always Strikes First re-rolls its misses. WS4 against WS4 hits on 4+, 75% re-rolled.
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { CombatRound = 1 };
        var defender = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, t: 3, i: 4)) { ModelCount = 20, Frontage = 5 };

        UnitConfiguration Swordmasters(string rules) =>
            new(TestHelpers.MakeUnit(ws: 4, s: 3, i: 5, a: 1, equipment: "Great weapon", specialRules: rules))
                { ModelCount = 10, Frontage = 5, SelectedWeaponKey = "greatWeapon" };

        // Guard the premise: the weapon lowers I5 below the defender's 4.
        var weaponRules = repo.GetWeapon(Swordmasters("Swordmaster").SelectedWeapon)!.Rules;
        Assert.True(weaponRules.ApplyToInitiative(5, false, false, 1) < 4);

        var withASF = TestHelpers.RunAttackTrials(Iterations, rng =>
            RunSingle(repo, resolver, Swordmasters("Swordmaster, Always Strikes First"), defender, context, rng));
        var without = TestHelpers.RunAttackTrials(Iterations, rng =>
            RunSingle(repo, resolver, Swordmasters("Swordmaster"), defender, context, rng));

        TestHelpers.AssertGreaterByRatio(withASF.TotalHits, without.TotalHits, 1.3,
            "a Swordmaster's Always Strikes First should re-roll misses at its profile Initiative");
    }

    // ─── Wound allocation (#95) ────────────────────────────────────

    // MULTI-WOUND MODELS AND MULTI-WOUND WEAPONS: wounds are worked out "on each model individually",
    // which "is always assumed to have hit a rank and file model with their starting number of Wounds";
    // the unit keeps its spare wounds. So a Multiple Wounds (2) wound on W3 Ogres with 2 spare wounds
    // causes 2, and only a lone model with 1 wound left takes just 1.
    [Theory]
    [InlineData(5, 2, 4, 2)]
    [InlineData(1, 1, 0, 3)]
    public void MultipleWounds_AreWorkedOutOnAModelAtItsStartingWounds(int models, int caused, int modelsLeft, int frontLeft)
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var (attacker, ogres, weapon) = MultipleWoundsAttacks(repo, attacks: 1);
        int armour = resolver.ComputeBaseArmour(ogres);

        int wounded = 0;
        for (int seed = 0; seed < 200; seed++)
        {
            var cursor = new CombatUnitState(models, 3) { WoundsOnPartialModel = 1 };
            var result = resolver.ResolveAttacks(attacker, ogres, weapon, new CombatContext { CombatRound = 1 },
                false, true, weapon.Rules, 7, new Random(seed), ref cursor, armour);
            if (result.TotalWoundsInflicted == 0) continue;

            wounded++;
            Assert.Equal(caused, result.UnsavedWounds);
            Assert.Equal(modelsLeft, cursor.CurrentModelCount);
            if (modelsLeft > 0) Assert.Equal(frontLeft, cursor.WoundsOnPartialModel);
        }
        Assert.True(wounded > 100, $"only {wounded} of 200 attacks wounded");
    }

    // No per-model cap within a group or across the groups of a step: three Multiple Wounds (2)
    // wounds on five W3 Ogres cause 6, and two groups landing one each cause 2 and 2.
    [Fact]
    public void MultipleWounds_EachWoundCausesItsFullRoll_WithinAGroup()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var (attacker, ogres, weapon) = MultipleWoundsAttacks(repo, attacks: 3);
        int armour = resolver.ComputeBaseArmour(ogres);

        int checkedRolls = 0;
        for (int seed = 0; seed < 400; seed++)
        {
            var cursor = new CombatUnitState(5, 3);
            var result = resolver.ResolveAttacks(attacker, ogres, weapon, new CombatContext { CombatRound = 1 },
                false, true, weapon.Rules, 7, new Random(seed), ref cursor, armour);
            Assert.Equal(2 * result.TotalWoundsInflicted, result.UnsavedWounds);
            if (result.TotalWoundsInflicted != 3) continue;

            checkedRolls++;
            Assert.Equal(3, cursor.CurrentModelCount);
        }
        Assert.True(checkedRolls > 50, $"only {checkedRolls} of 400 rolls wounded three times");
    }

    [Fact]
    public void MultipleWounds_EachWoundCausesItsFullRoll_AcrossTheGroupsOfAStep()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var (attacker, ogres, weapon) = MultipleWoundsAttacks(repo, attacks: 1);
        int armour = resolver.ComputeBaseArmour(ogres);
        var context = new CombatContext { CombatRound = 1 };

        int checkedPairs = 0;
        for (int seed = 0; seed < 200; seed++)
        {
            var cursor = new CombatUnitState(5, 3);
            var rng = new Random(seed);
            var first = resolver.ResolveAttacks(attacker, ogres, weapon, context, false, true, weapon.Rules, 7, rng, ref cursor, armour);
            var second = resolver.ResolveAttacks(attacker, ogres, weapon, context, false, true, weapon.Rules, 7, rng, ref cursor, armour);
            if (first.TotalWoundsInflicted == 0 || second.TotalWoundsInflicted == 0) continue;

            checkedPairs++;
            Assert.Equal(4, first.UnsavedWounds + second.UnsavedWounds);
            // 15 wounds less 4: three Ogres whole, one with 2 left.
            Assert.Equal(4, cursor.CurrentModelCount);
            Assert.Equal(2, cursor.WoundsOnPartialModel);
        }
        Assert.True(checkedPairs > 50, $"only {checkedPairs} of 200 pairs both wounded");
    }

    // KILLING BLOW slays a model: its starting Wounds, or for a lone wounded character the 1 it had left.
    [Theory]
    [InlineData(5, 3)]
    [InlineData(1, 1)]
    public void KillingBlow_ScoresAModelsWounds_NoMoreThanTheUnitHasLeft(int models, int scored)
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var attacker = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 3, a: 1, specialRules: "Killing Blow",
            unitSize: "1")) { ModelCount = 1, Frontage = 1 };
        var guards = new UnitConfiguration(TestHelpers.MakeUnit(t: 3, w: 3, unitSize: "1+")) { ModelCount = models, Frontage = 5 };
        var weapon = repo.GetWeapon(attacker.SelectedWeapon) ?? repo.GetHandWeapon();
        int armour = resolver.ComputeBaseArmour(guards);

        int killingBlows = 0;
        for (int seed = 0; seed < 600; seed++)
        {
            var cursor = new CombatUnitState(models, 3) { WoundsOnPartialModel = 1 };
            var result = resolver.ResolveAttacks(attacker, guards, weapon, new CombatContext { CombatRound = 1 },
                false, true, weapon.Rules, 7, new Random(seed), ref cursor, armour);
            if (result.KillingBlowWounds == 0) continue;

            killingBlows++;
            Assert.Equal(scored, result.UnsavedWounds);
        }
        Assert.True(killingBlows > 30, $"only {killingBlows} of 600 attacks were Killing Blows");
    }

    // WS10 S10 attacks with Multiple Wounds (2) against unarmoured T1 Ogres of 3 Wounds.
    private static (UnitConfiguration Attacker, UnitConfiguration Ogres, Weapon Weapon) MultipleWoundsAttacks(
        IGameDataRepository repo, int attacks)
    {
        var attacker = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 10, a: attacks, specialRules: "Multiple Wounds (2)",
            unitSize: "1")) { ModelCount = 1, Frontage = 1 };
        var ogres = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Monstrous Infantry", t: 1, w: 3,
            unitSize: "3+", baseSize: "40x40")) { ModelCount = 5, Frontage = 3 };
        return (attacker, ogres, repo.GetWeapon(attacker.SelectedWeapon) ?? repo.GetHandWeapon());
    }

    // ─── Tree Whack (#88, #89) ─────────────────────────────────────

    // CHARACTERISTIC TESTS: a natural 6 fails, a natural 1 passes, a characteristic of 0 or "-" always fails.
    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(2, 1, false)]
    [InlineData(3, 3, true)]
    [InlineData(4, 3, false)]
    [InlineData(5, 10, true)]
    [InlineData(6, 10, false)]
    [InlineData(1, 0, false)]
    [InlineData(1, null, false)]
    public void CharacteristicTest_FollowsWarsAutomaticPassAndFail(int roll, int? characteristic, bool passes)
    {
        Assert.Equal(passes, CharacteristicTest.Passes(roll, characteristic));
    }

    private static AggregatedAttackResult TreeWhacks(UnitConfiguration target, int trials = Iterations, string whackerRules = "Tree Whack")
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var treeman = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Monster", s: 6, a: 5, specialRules: whackerRules,
            unitSize: "1")) { ModelCount = 1, Frontage = 1, UseTreeWhack = true };
        return TestHelpers.RunAttackTrials(trials, rng =>
        {
            var result = RunSingle(repo, resolver, treeman, target, new CombatContext { CombatRound = 1 }, rng);
            // One whack nominates one model: no more wounds than it has.
            Assert.True(result.UnsavedWounds <= (target.BestW), $"a whack caused {result.UnsavedWounds} wounds");
            return result;
        });
    }

    [Fact]
    public void TreeWhack_KillsAtMostOneSingleWoundModel()
    {
        var infantry = new UnitConfiguration(TestHelpers.MakeUnit(t: 3, i: 1)) { ModelCount = 20, Frontage = 5 };
        // Against I1 the test is failed on 2-6.
        TestHelpers.AssertRate(TreeWhacks(infantry).AvgHits, 0.78, 0.89, "whacks landing against I1");
    }

    [Fact]
    public void TreeWhack_LandsAgainstHighInitiativeOnlyOnASix()
    {
        var elves = new UnitConfiguration(TestHelpers.MakeUnit(t: 3, w: 3, i: 10)) { ModelCount = 20, Frontage = 5 };
        TestHelpers.AssertRate(TreeWhacks(elves).AvgHits, 0.13, 0.21, "whacks landing against I10");
    }

    // DODGE covers attacks with no hit roll, like Tree Whack: Dodge (5+) saves a third of its wounds on W10 models, none against Always Strikes First.
    [Fact]
    public void TreeWhack_IsDodged_UnlessTheWhackerStrikesFirst()
    {
        UnitConfiguration Target(string? rules) =>
            new(TestHelpers.MakeUnit(t: 3, w: 10, i: 1, specialRules: rules)) { ModelCount = 20, Frontage = 5 };

        TestHelpers.AssertRate((double)TreeWhacks(Target("Dodge (5+)")).TotalUnsaved / TreeWhacks(Target(null)).TotalUnsaved,
            0.59, 0.75, "Tree Whack wounds through Dodge (5+)");

        const string firstStrike = "Tree Whack, Always Strikes First";
        Assert.True(TreeWhacks(Target(null), whackerRules: firstStrike).TotalUnsaved > 0);
        Assert.Equal(TreeWhacks(Target(null), whackerRules: firstStrike).TotalUnsaved,
            TreeWhacks(Target("Dodge (5+)"), whackerRules: firstStrike).TotalUnsaved);
    }

    // ELVEN GRACE: Dodge (6+) against a Tree Whack, but "not against enemies that attack before the model": the I3 Treeman
    // strikes before I1 elves, not before elves with Always Strikes First.
    [Fact]
    public void TreeWhack_IsDodgedByElvenGrace_OnlyWhereTheWhackerDoesNotStrikeFirst()
    {
        UnitConfiguration Target(string? rules) =>
            new(TestHelpers.MakeUnit(t: 3, w: 10, i: 1, specialRules: rules)) { ModelCount = 20, Frontage = 5 };

        Assert.True(TreeWhacks(Target(null)).TotalUnsaved > 0);
        Assert.Equal(TreeWhacks(Target(null)).TotalUnsaved, TreeWhacks(Target("Elven Grace")).TotalUnsaved);
        TestHelpers.AssertRate((double)TreeWhacks(Target("Elven Grace, Always Strikes First")).TotalUnsaved
                / TreeWhacks(Target("Always Strikes First")).TotalUnsaved,
            0.76, 0.91, "Tree Whack wounds through Elven Grace on elves striking first");
    }

    // CHARACTERISTIC TESTS: an Initiative bonus from an item counts towards the test; I1 +9 fails only on a 6.
    [Fact]
    public void TreeWhack_TestsAgainstTheInitiativeBonus()
    {
        var target = new UnitConfiguration(TestHelpers.MakeUnit(t: 3, i: 1)) { ModelCount = 20, Frontage = 5 };
        target.Modifiers.Add(new UnitModifier { Label = "Talisman", Source = "Manual", InitiativeBonus = 9 });
        TestHelpers.AssertRate(TreeWhacks(target).AvgHits, 0.13, 0.21, "whacks landing against I1 +9");
    }

    // ─── Ethereal and Magical Wards (#91, #92) ─────────────────────

    // ETHEREAL: Magical Ward (3+); MAGICAL ATTACKS: "a -1 penalty to Magical Wards", so 4+ against them.
    [Theory]
    [InlineData(null, 0.33)]
    [InlineData("Magical Attacks", 0.5)]
    public void Ethereal_HasAMagicalWardOf3_OneWorseAgainstMagicalAttacks(string? attackerRules, double kept)
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { CombatRound = 1 };

        long Unsaved(string? defenderRules) => TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 6, a: 2, specialRules: attackerRules)) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 1, t: 3, specialRules: defenderRules)) { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, context, rng);
        }).TotalUnsaved;

        double ratio = (double)Unsaved("Ethereal") / Unsaved(null);
        TestHelpers.AssertRate(ratio, kept - 0.07, kept + 0.07, "wounds an Ethereal model fails to save");
    }

    // A 6+ ward one worse is no ward at all: magical attacks on it roll exactly as on a model without one.
    [Fact]
    public void MagicalAttacks_LeaveA6PlusWardNoSave()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { CombatRound = 1 };
        var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 6, a: 2, specialRules: "Magical Attacks")) { ModelCount = 10, Frontage = 5 };
        var warded = new UnitConfiguration(TestHelpers.MakeUnit(t: 3, specialRules: "Ward save (6+)")) { ModelCount = 20, Frontage = 5 };
        var bare = new UnitConfiguration(TestHelpers.MakeUnit(t: 3)) { ModelCount = 20, Frontage = 5 };

        for (int seed = 0; seed < 200; seed++)
            Assert.Equal(RunSingle(repo, resolver, att, bare, context, new Random(seed)).UnsavedWounds,
                RunSingle(repo, resolver, att, warded, context, new Random(seed)).UnsavedWounds);
    }

    // MAGICAL ATTACKS leave special attacks unaffected: an Ethereal target saves Impact Hits on a 3+ either way.
    [Fact]
    public void ImpactHits_AreNotMagicalAttacks()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { Charge = ChargeState.AttackerCharged, CombatRound = 1 };

        long Wounds(string chargerRules, string? targetRules) => Enumerable.Range(0, Iterations).Sum(seed =>
        {
            var charger = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Cavalry", s: 5, specialRules: chargerRules))
                { ModelCount = 5, Frontage = 5 };
            var target = new UnitConfiguration(TestHelpers.MakeUnit(t: 3, specialRules: targetRules)) { ModelCount = 20, Frontage = 5 };
            return (long)resolver.ResolveImpactHits(charger, target, context, new Random(seed), resolver.ComputeBaseArmour(target));
        });

        long magical = Wounds("Impact Hits (1), Magical Attacks", "Ethereal");
        Assert.Equal(Wounds("Impact Hits (1)", "Ethereal"), magical);
        TestHelpers.AssertRate((double)magical / Wounds("Impact Hits (1)", null), 0.26, 0.40, "impact hits an Ethereal model fails to save");
    }

    // ─── Dodge (#93) ───────────────────────────────────────────────

    // DODGE: not against attacks with Always Strikes First, nor for a model subject to Always Strikes Last.
    [Theory]
    [InlineData("Always Strikes First", null)]
    [InlineData(null, "Always Strikes Last")]
    public void Dodge_IsBarredByAlwaysStrikesFirstAndLast(string? attackerRules, string? defenderRules)
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { CombatRound = 1 };
        var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 6, i: 3, a: 2, specialRules: attackerRules)) { ModelCount = 10, Frontage = 5 };

        long Unsaved(string? rules) => Enumerable.Range(0, Iterations).Sum(seed =>
        {
            var def = new UnitConfiguration(TestHelpers.MakeUnit(t: 3, i: 3, specialRules: rules)) { ModelCount = 20, Frontage = 5 };
            return (long)RunSingle(repo, resolver, att, def, context, new Random(seed)).UnsavedWounds;
        });

        string dodging = defenderRules == null ? "Dodge (4+)" : $"Dodge (4+), {defenderRules}";
        Assert.Equal(Unsaved(defenderRules), Unsaved(dodging));
    }

    [Fact]
    public void Dodge_SavesAgainstOrdinaryAttacksAndImpactHits()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { Charge = ChargeState.AttackerCharged, CombatRound = 1 };

        long Melee(string? rules) => TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 6, a: 2)) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(t: 3, specialRules: rules)) { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, context, rng);
        }).TotalUnsaved;
        long Impact(string? rules) => Enumerable.Range(0, Iterations).Sum(seed =>
        {
            var charger = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Cavalry", s: 5, specialRules: "Impact Hits (1)"))
                { ModelCount = 5, Frontage = 5 };
            var target = new UnitConfiguration(TestHelpers.MakeUnit(t: 3, specialRules: rules)) { ModelCount = 20, Frontage = 5 };
            return (long)resolver.ResolveImpactHits(charger, target, context, new Random(seed), resolver.ComputeBaseArmour(target));
        });

        TestHelpers.AssertRate((double)Melee("Dodge (4+)") / Melee(null), 0.42, 0.58, "melee wounds through Dodge (4+)");
        TestHelpers.AssertRate((double)Impact("Dodge (4+)") / Impact(null), 0.40, 0.60, "impact hits through Dodge (4+)");
        // Subject to Always Strikes Last, the target cannot dodge them.
        Assert.Equal(Impact("Always Strikes Last"), Impact("Dodge (4+), Always Strikes Last"));
    }

    // ─── Killing Blow saves (#94) ──────────────────────────────────

    // KILLING BLOW: "Armour saves and Regeneration saves cannot be taken ... Other invulnerable saves may be taken as normal."
    [Theory]
    [InlineData("Parry (4+)")]
    [InlineData("Dodge (4+)")]
    public void KillingBlows_CanBeParriedAndDodged(string save)
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { CombatRound = 1 };

        long KillingBlows(string? rules) => TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 4, a: 2, specialRules: "Killing Blow")) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(s: 3, t: 3, specialRules: rules)) { ModelCount = 20, Frontage = 5 };
            var weapon = repo.GetWeapon(att.SelectedWeapon) ?? repo.GetHandWeapon();
            int parry = resolver.ComputeDefenderParry(def, att, weapon, weapon.Rules, context, isAttackerSide: true);
            return resolver.ResolveAttacks(att, def, weapon, context, false, true, weapon.Rules, parry, rng,
                resolver.ComputeBaseArmour(def));
        }).TotalKBWounds;

        TestHelpers.AssertRate((double)KillingBlows(save) / KillingBlows(null), 0.38, 0.62, $"Killing Blows through {save}");
    }

    // ─── Magical Killing Blows, an Ethereal rider's mount, Elven Grace (#92–#94) ──

    // A Killing Blow takes the Magical Ward, which Magical Attacks make one worse: a 3+ ward lets 1 in 3 through, 1 in 2 when magical.
    [Theory]
    [InlineData("Killing Blow", 0.25, 0.42)]
    [InlineData("Killing Blow, Magical Attacks", 0.42, 0.58)]
    public void KillingBlows_TakeTheMagicalWard_OneWorseAgainstMagicalAttacks(string attackerRules, double low, double high)
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { CombatRound = 1 };

        long KillingBlows(string? defenderRules) => TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 4, a: 2, specialRules: attackerRules)) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(s: 3, t: 3, specialRules: defenderRules)) { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, context, rng);
        }).TotalKBWounds;

        TestHelpers.AssertRate((double)KillingBlows("Ward save (3+)") / KillingBlows(null), low, high,
            $"Killing Blows from \"{attackerRules}\" through a 3+ Magical Ward");
    }

    // ETHEREAL is whole-model in WAR's Cavalry notes, so an Ethereal rider's mount strikes with Magical Attacks:
    // a 6+ Magical Ward one worse is none, and its wounds roll exactly as on a model without one.
    [Fact]
    public void AnEtherealRidersMount_StrikesWithMagicalAttacks()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { CombatRound = 1 };
        var warded = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 3, i: 1, specialRules: "Ward save (6+)")) { ModelCount = 20, Frontage = 5 };
        var bare = new UnitConfiguration(TestHelpers.MakeUnit(ws: 3, t: 3, i: 1)) { ModelCount = 20, Frontage = 5 };

        for (int seed = 0; seed < 200; seed++)
            Assert.Equal(
                RunSingle(repo, resolver, Cavalry("Ethereal"), bare, context, new Random(seed), isMountAttack: true).UnsavedWounds,
                RunSingle(repo, resolver, Cavalry("Ethereal"), warded, context, new Random(seed), isMountAttack: true).UnsavedWounds);

        // The control: a mortal rider's mount is saved by the 6+ (a ratio of 1.2).
        long Mortal(UnitConfiguration target) => TestHelpers.RunAttackTrials(Iterations, rng =>
            RunSingle(repo, resolver, Cavalry(null), target, context, rng, isMountAttack: true)).TotalUnsaved;
        TestHelpers.AssertGreaterByRatio(Mortal(bare), Mortal(warded), 1.1, "a mortal rider's mount is saved by a 6+ ward");
    }

    // ELVEN GRACE "cannot be used against enemies that attack before the model", and Impact Hits land before any blow.
    [Fact]
    public void ElvenGrace_DoesNotSaveImpactHits()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { Charge = ChargeState.AttackerCharged, CombatRound = 1 };

        long Impact(string? rules) => Enumerable.Range(0, Iterations).Sum(seed =>
        {
            var charger = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Cavalry", s: 5, specialRules: "Impact Hits (1)"))
                { ModelCount = 5, Frontage = 5 };
            var target = new UnitConfiguration(TestHelpers.MakeUnit(t: 3, specialRules: rules)) { ModelCount = 20, Frontage = 5 };
            return (long)resolver.ResolveImpactHits(charger, target, context, new Random(seed), resolver.ComputeBaseArmour(target));
        });

        Assert.True(Impact(null) > 0);
        Assert.Equal(Impact(null), Impact("Elven Grace"));
    }

    // ─── Review of PR #98: Daemonic, Elven Grace, Flaming special attacks, Primal Fury ──

    // DAEMONIC gives Magical Attacks, which make a 3+ Magical Ward a 4+: half the wounds get through, not a third.
    // Combined wards are lowered as one: Forest Spirit's 5+ and a 6+ make a 4+, a 5+ against Magical Attacks.
    [Theory]
    [InlineData("Daemonic", "Magical Ward (3+)", 0.5)]
    [InlineData(null, "Magical Ward (3+)", 0.333)]
    [InlineData("Magical Attacks", "Forest Spirit, Magical Ward (6+)", 0.667)]
    [InlineData(null, "Forest Spirit, Magical Ward (6+)", 0.5)]
    public void TheMagicalWard_IsOneWorseAgainstMagicalAttacks(string? attackerRules, string wards, double kept)
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { CombatRound = 1 };

        long Unsaved(string? defenderRules) => TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 6, a: 2, specialRules: attackerRules)) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 1, t: 3, specialRules: defenderRules)) { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, context, rng);
        }).TotalUnsaved;

        TestHelpers.AssertRate((double)Unsaved(wards) / Unsaved(null), kept - 0.07, kept + 0.07,
            $"wounds from \"{attackerRules}\" through \"{wards}\"");
    }

    // ELVEN GRACE "cannot be used against enemies that attack before the model": strike order decides, not Initiative
    // alone, and blows struck together are not struck before. Its Dodge (6+) lets about 5 wounds in 6 through.
    [Theory]
    [InlineData(5, "Always Strikes Last", 4, null)]   // the I5 attacker strikes last
    [InlineData(5, null, 3, "Always Strikes First")]  // the I3 elves strike first
    [InlineData(4, null, 4, null)]                    // equal Initiative: simultaneous
    public void ElvenGrace_DodgesAnAttackerThatDoesNotStrikeBeforeTheElves(int attackerI, string? attackerRules, int elfI, string? elfRules)
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { CombatRound = 1 };

        long Unsaved(string? rules) => TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 6, i: attackerI, a: 2, specialRules: attackerRules)) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(t: 3, i: elfI, specialRules: rules)) { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, att, def, context, rng);
        }).TotalUnsaved;

        string graced = elfRules == null ? "Elven Grace" : $"Elven Grace, {elfRules}";
        TestHelpers.AssertRate((double)Unsaved(graced) / Unsaved(elfRules), 0.76, 0.90, "wounds through Elven Grace's Dodge (6+)");
    }

    // An I5 attacker strikes before I4 elves, so Elven Grace saves nothing: its wounds roll exactly as on elves without it.
    [Fact]
    public void ElvenGrace_DoesNotDodgeAnAttackerThatStrikesBeforeTheElves()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { CombatRound = 1 };
        var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 6, i: 5, a: 2)) { ModelCount = 10, Frontage = 5 };
        var graced = new UnitConfiguration(TestHelpers.MakeUnit(t: 3, i: 4, specialRules: "Elven Grace")) { ModelCount = 20, Frontage = 5 };
        var plain = new UnitConfiguration(TestHelpers.MakeUnit(t: 3, i: 4)) { ModelCount = 20, Frontage = 5 };

        for (int seed = 0; seed < 200; seed++)
            Assert.Equal(RunSingle(repo, resolver, att, plain, context, new Random(seed)).UnsavedWounds,
                RunSingle(repo, resolver, att, graced, context, new Random(seed)).UnsavedWounds);
    }

    // FLAMING ATTACKS leave "special attacks ... unaffected", and IMPACT HITS take none of the model's attack rules:
    // Regeneration (4+) saves a Flaming model's Impact Hits as anyone's, about half of them.
    [Fact]
    public void ImpactHits_AreNotFlamingAttacks()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { Charge = ChargeState.AttackerCharged, CombatRound = 1 };

        long Wounds(string chargerRules, string? targetRules) => Enumerable.Range(0, Iterations).Sum(seed =>
        {
            var charger = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Cavalry", s: 5, specialRules: chargerRules))
                { ModelCount = 5, Frontage = 5 };
            var target = new UnitConfiguration(TestHelpers.MakeUnit(t: 3, specialRules: targetRules)) { ModelCount = 20, Frontage = 5 };
            return (long)resolver.ResolveImpactHits(charger, target, context, new Random(seed), resolver.ComputeBaseArmour(target));
        });

        long flaming = Wounds("Impact Hits (1), Flaming Attacks", "Regeneration (4+)");
        Assert.Equal(Wounds("Impact Hits (1)", "Regeneration (4+)"), flaming);
        TestHelpers.AssertRate((double)flaming / Wounds("Impact Hits (1)", null), 0.42, 0.58, "impact hits a regenerating model fails to save");
    }

    // Serves the scripted dice in order, then the fallback for every later roll.
    private sealed class ScriptedDice(int fallback, params int[] rolls) : Random
    {
        private int _next;
        public override int Next(int minValue, int maxValue) => _next < rolls.Length ? rolls[_next++] : fallback;
    }

    // Gors (WS4, A1, Ld 7), five wide, with the given rules.
    private static UnitConfiguration Gors(string rules, int models = 20) =>
        new(TestHelpers.MakeUnit(name: "Gor", ws: 4, a: 1, ld: 7, specialRules: rules)) { ModelCount = models, Frontage = 5 };

    // The unit's attacks in the given round against thirty unarmoured WS4 models; Primal Fury's 2D6 are the first two dice.
    private static AttackResult Strike(UnitConfiguration attacker, int round, Random dice)
    {
        var target = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, t: 3)) { ModelCount = 30, Frontage = 5 };
        return RunSingle(TestHelpers.Repo, new AttackResolver(TestHelpers.Repo), attacker, target,
            new CombatContext { CombatRound = round }, dice);
    }

    // PRIMAL FURY tests "at the beginning of each round", and HATRED gained after the first round re-rolls as in the first.
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void PrimalFury_PassedInALaterRound_RerollsMisses(int round)
    {
        // 2 + 3 passes on Ld 7: the one attack misses on a 1 and its re-roll hits on a 6.
        Assert.Equal(1, Strike(Gors("Primal Fury", models: 1), round, new ScriptedDice(1, 2, 3, 1, 6)).TotalHits);
        // 4 + 4 fails, and the miss stands.
        Assert.Equal(0, Strike(Gors("Primal Fury", models: 1), round, new ScriptedDice(1, 4, 4, 1, 6)).TotalHits);
    }

    // Every attack hits on the fallback 6, so the hits count the attacks. FRENZY's +1 Attack (a further +1 from a
    // second source) counts like any other: in full in the front rank, at most Infantry's 1 in the supporting rank.
    [Theory]
    [InlineData("Primal Fury", 2, 2, 5 * 2 + 5 * 1)]          // a passed double other than 1-1 gives Frenzy
    [InlineData("Primal Fury", 1, 1, 5 * 2 + 5 * 1)]
    [InlineData("Primal Fury", 3, 4, 5 * 1 + 5 * 1)]          // passed without a double: Hatred only
    [InlineData("Primal Fury", 4, 4, 5 * 1 + 5 * 1)]          // a failed double gives nothing
    [InlineData("Frenzy, Primal Fury", 3, 3, 5 * 3 + 5 * 1)]  // Frenzy from two sources
    [InlineData("Frenzy, Primal Fury", 3, 4, 5 * 2 + 5 * 1)]
    public void PrimalFury_FrenzyAddsAnAttack_SupportingModelsOnlyToTheirCap(string rules, int d1, int d2, int attacks)
    {
        Assert.Equal(attacks, Strike(Gors(rules), 2, new ScriptedDice(6, d1, d2)).TotalHits);
    }

    // LEADERSHIP TESTS: a unit with a Leadership of "-" automatically fails, double 1s included.
    [Fact]
    public void PrimalFury_NeverPassesOnALeadershipOfDash()
    {
        var gor = TestHelpers.MakeUnit(name: "Gor", ws: 4, a: 1, specialRules: "Primal Fury");
        var dashed = new UnitConfiguration(gor with { BaseModel = gor.BaseModel with { Stats = gor.BaseModel.Stats with { Ld = null } } })
            { ModelCount = 20, Frontage = 5 };

        Assert.Equal(5 * 1 + 5 * 1, Strike(dashed, 1, new ScriptedDice(6, 1, 1)).TotalHits);
    }

    // SPLIT PROFILE: "The mount's Leadership is never used", so the riders test on their own.
    [Fact]
    public void PrimalFury_NeverTestsOnTheMountsLeadership()
    {
        var riders = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Cavalry", ws: 4, a: 1, ld: 3, specialRules: "Primal Fury",
            unitSize: "5+", baseSize: "25x50", mountProfile: new ProfileEntry { Name = "Steed", M = 8, WS = 3, S = 3, T = 3, W = 1, I = 3, A = 1, Ld = 8 }))
            { ModelCount = 5, Frontage = 5 };

        // 3 + 3 fails the riders' Ld 3, though within the steeds' Ld 8: no Frenzy (a pass on this double would give it), one Attack each.
        Assert.Equal(5 * 1, Strike(riders, 1, new ScriptedDice(6, 3, 3)).TotalHits);
    }

    // ─── Invulnerable saves of different kinds combine (#101) ──────

    // INVULNERABLE SAVES combine: Parry (6+) and Dodge (6+) make a 5+, Regeneration (5+) and a ward (6+) a 4+; Flaming Attacks leave the ward's 6+ alone.
    [Theory]
    [InlineData(null, "Parry (6+), Dodge (6+)", 0.667)]
    [InlineData(null, "Regeneration (5+), Ward save (6+)", 0.5)]
    [InlineData("Flaming Attacks", "Regeneration (5+), Ward save (6+)", 0.833)]
    [InlineData(null, "Elven Grace, Dodge (6+)", 0.667)]   // ELVEN GRACE's Dodge (6+) stacks with the model's own: 5+
    public void Melee_CombinesTheUsableInvulnerableSaves(string? attackerRules, string saves, double kept)
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { CombatRound = 1 };

        long Unsaved(string? defenderRules) => TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var att = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 4, a: 2, specialRules: attackerRules)) { ModelCount = 10, Frontage = 5 };
            var def = new UnitConfiguration(TestHelpers.MakeUnit(s: 3, t: 3, specialRules: defenderRules)) { ModelCount = 20, Frontage = 5 };
            var weapon = repo.GetWeapon(att.SelectedWeapon) ?? repo.GetHandWeapon();
            int parry = resolver.ComputeDefenderParry(def, att, weapon, weapon.Rules, context, isAttackerSide: true);
            return resolver.ResolveAttacks(att, def, weapon, context, false, true, weapon.Rules, parry, rng,
                resolver.ComputeBaseArmour(def));
        }).TotalUnsaved;

        TestHelpers.AssertRate((double)Unsaved(saves) / Unsaved(null), kept - 0.07, kept + 0.07,
            $"wounds from \"{attackerRules}\" through \"{saves}\"");
    }

    // Impact Hits take Dodge and Regeneration combined: a 6+ and a 6+ make a 5+, two in three getting through.
    [Fact]
    public void ImpactHits_CombineDodgeAndRegeneration()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { Charge = ChargeState.AttackerCharged, CombatRound = 1 };

        long Impact(string? rules) => Enumerable.Range(0, Iterations).Sum(seed =>
        {
            var charger = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Cavalry", s: 5, specialRules: "Impact Hits (1)"))
                { ModelCount = 5, Frontage = 5 };
            var target = new UnitConfiguration(TestHelpers.MakeUnit(t: 3, specialRules: rules)) { ModelCount = 20, Frontage = 5 };
            return (long)resolver.ResolveImpactHits(charger, target, context, new Random(seed), resolver.ComputeBaseArmour(target));
        });

        TestHelpers.AssertRate((double)Impact("Dodge (6+), Regeneration (6+)") / Impact(null), 0.60, 0.74,
            "impact hits through Dodge (6+) and Regeneration (6+)");
    }

    // ─── A magic weapon makes its bearer's attacks Magical (#100) ──

    // A WS10 S6 bearer of a magic weapon, with four attacks, against an Ethereal model's Magical Ward (3+) or none.
    private static UnitConfiguration MagicWeaponBearer(string troopType, bool mounted)
    {
        bool character = troopType.Contains("Character");
        var horse = new ProfileEntry { Name = "Warhorse", M = 8, WS = 10, S = 6, T = 3, W = 1, I = 3, A = 4 };
        var bearer = new UnitConfiguration(TestHelpers.MakeUnit(troopType: troopType, ws: 10, s: 6, a: 4,
            unitSize: character ? "1" : "10+", baseSize: mounted ? "25x50" : "25x25", mountProfile: mounted ? horse : null))
            { ModelCount = character ? 1 : 10, Frontage = character ? 1 : 5 };
        bearer.SelectedMagicItems.Add(new SelectedMagicItem { Name = "Sword of Might", Category = MagicItemCategories.MagicWeapon, PointsCost = 20 });
        return bearer;
    }

    // MAGICAL ATTACKS: "All attacks made by spells and magic items are Magical Attacks": the character's ward is a 4+, its mount's and a unit's a 3+.
    [Theory]
    [InlineData("Infantry (Character)", false, false, 0.5)]
    [InlineData("Cavalry (Character)", true, false, 0.5)]    // the rider's attacks
    [InlineData("Cavalry (Character)", true, true, 0.333)]   // the mount's attacks: magic items apply to the rider
    [InlineData("Infantry", false, false, 0.333)]            // a unit's magic weapon is its champion's
    public void AMagicWeapon_MakesACharactersOwnAttacksMagical(string troopType, bool mounted, bool mountAttacks, double kept)
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { CombatRound = 1 };

        long Unsaved(string? defenderRules) => TestHelpers.RunAttackTrials(Iterations, rng =>
        {
            var def = new UnitConfiguration(TestHelpers.MakeUnit(ws: 1, t: 3, specialRules: defenderRules)) { ModelCount = 20, Frontage = 5 };
            return RunSingle(repo, resolver, MagicWeaponBearer(troopType, mounted), def, context, rng, isMountAttack: mountAttacks);
        }).TotalUnsaved;

        TestHelpers.AssertRate((double)Unsaved("Ethereal") / Unsaved(null), kept - 0.07, kept + 0.07,
            $"wounds an Ethereal model fails to save from a {troopType}'s magic weapon (mount: {mountAttacks})");
    }

    // VAMPIRIC's to-wound penalty spares magical attacks: a character's magic weapon wounds a Vampiric model as any other.
    [Fact]
    public void AMagicWeapon_IgnoresTheVampiricPenalty()
    {
        var repo = TestHelpers.CreateRepository();
        var resolver = new AttackResolver(repo);
        var context = new CombatContext { CombatRound = 1 };
        var vampiric = new UnitConfiguration(TestHelpers.MakeUnit(t: 6, specialRules: "Vampiric")) { ModelCount = 20, Frontage = 5 };
        var mortal = new UnitConfiguration(TestHelpers.MakeUnit(t: 6)) { ModelCount = 20, Frontage = 5 };
        var bearer = MagicWeaponBearer("Infantry (Character)", mounted: false);

        for (int seed = 0; seed < 200; seed++)
            Assert.Equal(RunSingle(repo, resolver, bearer, mortal, context, new Random(seed)).TotalWoundsInflicted,
                RunSingle(repo, resolver, bearer, vampiric, context, new Random(seed)).TotalWoundsInflicted);

        // The control: without the weapon, S6 against T6 wounds on a 4+, a 5+ against the Vampiric model.
        bearer.SelectedMagicItems.Clear();
        long Wounds(UnitConfiguration target) => TestHelpers.RunAttackTrials(Iterations, rng =>
            RunSingle(repo, resolver, bearer, target, context, rng)).TotalWounds;
        TestHelpers.AssertGreaterByRatio(Wounds(mortal), Wounds(vampiric), 1.3, "a mundane attack suffers the Vampiric penalty");
    }
}
