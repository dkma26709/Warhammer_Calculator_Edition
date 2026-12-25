using System.Text.Json;
using System.Text.Json.Serialization;
using Warhammer.Calculator;
using Warhammer.Calculator.Models;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;
using Warhammer.Services;

namespace Warhammer.Tests;

/// <summary>
/// WAR's rules that bear on every matchup, modifiers or none: the charge's Initiative, outnumbering, losing Frenzy
/// and the armies a Hatred names. And that a modifier saved before them loads as it was.
/// </summary>
public class EveryMatchupRulesTests
{
    // Every die shows the same face.
    private sealed class OneFace(int face) : Random
    {
        public override int Next(int minValue, int maxValue) => face;
    }

    private static UnitConfiguration Unit(string? rules = null, int s = 3, int t = 3, int i = 3, int a = 0, int models = 10,
        string name = "Test Unit", bool standard = false) =>
        new(TestHelpers.MakeUnit(name: name, s: s, t: t, i: i, a: a, ld: 10, specialRules: rules))
            { ModelCount = models, Frontage = Math.Min(models, 5), HasStandardBearer = standard };

    private static UnitConfiguration Riders(int riderI = 3, int horseI = 3) =>
        new(TestHelpers.MakeUnit(troopType: "Cavalry", i: riderI, unitSize: "5+", baseSize: "25x50",
            mountProfile: new ProfileEntry { Name = "Warhorse", M = 8, WS = 3, S = 3, T = 3, W = 1, I = horseI, A = 1 }))
            { ModelCount = 5, Frontage = 5 };

    private static readonly CombatResolver Resolver = new(TestHelpers.Repo);

    private static RoundResult Round(UnitConfiguration attacker, UnitConfiguration defender, int face)
    {
        var context = new CombatContext { CombatRound = 1 };
        return Resolver.ResolveRound(attacker, defender, context, Resolver.PrepareAttackGroups(attacker, defender, context), new OneFace(face));
    }

    // ─── Striking order ──────────────────────────────────────────

    // STRIKING ORDER: "Models that charged the same turn add +1 to their Initiative", rider and mount, on whichever side charged.
    [Theory]
    [InlineData(ChargeState.Neither, 3, 4, 3, 4)]
    [InlineData(ChargeState.AttackerCharged, 4, 5, 3, 4)]
    [InlineData(ChargeState.DefenderCharged, 3, 4, 4, 5)]
    [InlineData(ChargeState.BothCharged, 4, 5, 4, 5)]
    public void ChargingModels_StrikeAtOneMoreInitiative_ThatTurnOnly(ChargeState charge, int rider, int mount, int enemyRider, int enemyMount)
    {
        var (attacker, defender) = (Riders(3, 4), Riders(3, 4));
        var context = new CombatContext { Charge = charge, CombatRound = 1 };

        (int, int, int, int) Initiatives(List<CombatResolver.AttackGroup> groups)
        {
            int Of(bool attackerSide, bool mounts) => groups.Single(g => g.IsAttackerSide == attackerSide && g.IsMountAttack == mounts).Initiative;
            return (Of(true, false), Of(true, true), Of(false, false), Of(false, true));
        }

        Assert.Equal((rider, mount, enemyRider, enemyMount), Initiatives(Resolver.PrepareAttackGroups(attacker, defender, context)));
        Assert.Equal((3, 4, 3, 4), Initiatives(Resolver.PrepareRoundGroups(attacker, defender, context, maxRounds: 2).For(round: 2)));
    }

    // STRIKING ORDER: a Swordmaster's too, before a weapon's modifier for others, and never past 10 (MODEL PROFILES).
    [Theory]
    [InlineData("Swordmaster", 5, 6)]
    [InlineData(null, 5, 4)]  // I5 + 1, less a great weapon's 2
    [InlineData("Swordmaster", 10, 10)]
    public void TheChargesInitiative_ComesBeforeTheWeapons(string? rules, int printed, int initiative)
    {
        var unit = new UnitConfiguration(TestHelpers.MakeUnit(i: printed, equipment: "Great weapon", specialRules: rules))
            { ModelCount = 10, Frontage = 5, SelectedWeaponKey = "greatWeapon" };
        var weapon = CombatResolver.ResolveWeapon(unit, TestHelpers.Repo).Rules;

        Assert.Equal(initiative, CombatResolver.RiderInitiative(unit, weapon, isCharging: true, isBeingCharged: false, combatRound: 1));
    }

    // STRIKING ORDER: the raised Initiative is what Always Strikes First compares, not what a characteristic test uses.
    [Fact]
    public void TheChargesInitiative_CountsForRerolls_NotForTests()
    {
        var calculator = new EffectiveStatsCalculator(TestHelpers.Repo);
        var (swift, foe) = (Unit("Always Strikes First", a: 1), Unit(a: 1));

        Assert.Equal(RerollKind.None, calculator.Compute(swift, foe, ChargeState.Neither, isAttackerSide: true).ToHitReroll);
        Assert.Equal(RerollKind.Failures, calculator.Compute(swift, foe, ChargeState.AttackerCharged, isAttackerSide: true).ToHitReroll);
        Assert.Equal(3, swift.InitiativeForTests);
    }

    // ─── Outnumber ───────────────────────────────────────────────

    // OUTNUMBER: "+1 combat result for having more Unit Strength than your enemy".
    [Theory]
    [InlineData(11, 10, 1, 0)]
    [InlineData(10, 10, 0, 0)]
    [InlineData(10, 11, 0, 1)]
    public void TheLargerUnit_ScoresOneForOutnumbering(int attackers, int defenders, int attackerBonus, int defenderBonus)
    {
        var result = Round(Unit(models: attackers), Unit(models: defenders), face: 1);

        Assert.Equal((attackerBonus, defenderBonus), (result.AttackerBreakdown.OutnumberBonus, result.DefenderBreakdown.OutnumberBonus));
        Assert.Equal(attackerBonus, result.AttackerCombatRes - result.AttackerBreakdown.RankBonus);
        Assert.Equal(defenderBonus, result.DefenderCombatRes - result.DefenderBreakdown.RankBonus);
    }

    // OUTNUMBER counts the models left after the casualties: ten of twelve fall, and the ten who slew them outnumber the two.
    [Fact]
    public void Outnumbering_IsCountedAfterCasualties()
    {
        var result = Round(Unit(a: 1, s: 4), Unit(models: 12), face: 6);

        Assert.Equal(10, result.AttackerWoundsDealt);
        Assert.Equal((1, 0), (result.AttackerBreakdown.OutnumberBonus, result.DefenderBreakdown.OutnumberBonus));
    }

    // Both simulations average it, and a unit wiped out scores its wounds alone.
    [Fact]
    public void Outnumbering_IsInBothSimulationsBreakdowns()
    {
        var engine = new CombatEngine(TestHelpers.Repo);
        var context = new CombatContext { CombatRound = 1 };

        var single = engine.Simulate(Unit(models: 20), Unit(), context, 50);
        var rounds = engine.SimulateMultiRound(Unit(models: 20), Unit("Unbreakable"), context, maxRounds: 2, iterations: 50).RoundSummaries;

        Assert.Equal((1, 0), (single.AvgAttackerBreakdown.OutnumberBonus, single.AvgDefenderBreakdown.OutnumberBonus));
        Assert.All(rounds, r => Assert.Equal((1, 0), (r.AvgAttackerBreakdown.OutnumberBonus, r.AvgDefenderBreakdown.OutnumberBonus)));

        var wipeout = Round(Unit(a: 1, s: 4, i: 1), Unit(models: 1, a: 1, i: 5), face: 6);
        Assert.Equal(1, wipeout.DefenderCombatRes);
    }

    // ─── Losing Frenzy ───────────────────────────────────────────

    // One frenzied model of A0, so its Frenzy is its only attack, against an A0 T10 host that beats it by ranks each round.
    private static (double First, double Second) FrenziedWounds(string name, bool beaten, UnitConfiguration? unit = null)
    {
        unit ??= Unit("Frenzy, Unbreakable", s: 10, models: 1, name: name);
        var host = beaten ? Unit(t: 3, models: 25, standard: true) : Unit("Unbreakable", t: 10, models: 1);
        var rounds = new CombatEngine(TestHelpers.Repo)
            .SimulateMultiRound(unit, host, new CombatContext { CombatRound = 1 }, maxRounds: 2, iterations: 500, seed: 1).RoundSummaries;
        return (rounds[0].AvgAttackerWounds, rounds[1].AvgAttackerWounds);
    }

    // FRENZY: "Models retain their Frenzy for the entire game unless beaten in combat, at which point the Frenzy ... is lost."
    [Fact]
    public void AUnitBeatenInCombat_LosesItsFrenzy()
    {
        var unit = Unit("Frenzy, Unbreakable", s: 10, models: 1);
        unit.Modifiers.Add(new UnitModifier { RuleOverrides = new ParsedSpecialRules { Frenzy = true } });

        var (first, second) = FrenziedWounds("", beaten: true, unit);
        Assert.True(first > 0, "a frenzied model attacks in the first round");
        // Both sources of it are lost, and so is every attack this model had.
        Assert.Equal(0, second);

        // Each simulation starts with it again, and leaves the unit as it was.
        Assert.False(unit.FrenzyLost);
        Assert.Equal((first, second), FrenziedWounds("", beaten: true, unit));
        Assert.Equal(2, unit.TotalAttacks(isCharging: false, combatRound: 1));
    }

    // FRENZY is lost to being beaten alone: a round won or drawn keeps it.
    [Fact]
    public void AUnitNotBeaten_KeepsItsFrenzy()
    {
        var (first, second) = FrenziedWounds("Berserker", beaten: false);

        Assert.True(first > 0 && second > 0, $"a frenzied model attacks in both rounds: {first}, {second}");
    }

    // "Can never lose his Frenzy": Skarbrand's own rule and Durthu Oakheart's.
    [Theory]
    [InlineData(FactionKey.DaemonsOfChaos, "Skarbrand")]
    [InlineData(FactionKey.WoodElves, "Durthu Oakheart")]
    public async Task ACharacterWhoCanNeverLoseHisFrenzy_KeepsIt(FactionKey faction, string name)
    {
        // Guard the premise: the name is the army book's, and he has the rule.
        var character = new UnitConfiguration((await TestHelpers.Repo.GetUnitsAsync(faction)).Single(u => u.Name == name)) { FrenzyLost = true };
        Assert.True(character.EffectiveSpecialRules.Frenzy);

        var (first, second) = FrenziedWounds(name, beaten: true);
        Assert.True(first > 0 && second > 0, $"{name} attacks in both rounds: {first}, {second}");
    }

    // "Can never lose their Frenzy", in three items' texts; the Warriors of Chaos' Berserker Sword is another sword, without Frenzy.
    [Theory]
    [InlineData(null, "Berserker Sword", true)]
    [InlineData(FactionKey.WarriorsOfChaos, "Berserker Sword", false)]
    [InlineData(FactionKey.OrcsAndGoblins, "Basha's Bloodaxe", true)]
    [InlineData(FactionKey.WarriorsOfChaos, "Faithless Charm", true)]
    public async Task AnItemWhoseFrenzyCanNeverBeLost_KeepsIt(FactionKey? faction, string name, bool kept)
    {
        var items = faction is { } key ? (await TestHelpers.Repo.GetFactionExtrasAsync(key)).MagicItems : await TestHelpers.Repo.GetCommonMagicItemsAsync();
        var entry = items.Single(i => i.Name == name);
        // Guard the premise: the item's text says so, or says nothing of Frenzy.
        Assert.Equal(kept, entry.Description.Contains("lose their Frenzy"));

        var hero = Unit("Unbreakable", s: 10, models: 1);
        hero.SelectedMagicItems.Add(new SelectedMagicItem
        {
            Name = entry.Name, Category = entry.Category, PointsCost = double.Parse(entry.Points),
            Modifier = new UnitModifier { RuleOverrides = new ParsedSpecialRules { Frenzy = true } },
        });

        var (first, second) = FrenziedWounds("", beaten: true, hero);
        Assert.True(first > 0, "a frenzied model attacks in the first round");
        Assert.Equal(kept, second > 0);
    }

    // A rider passed without its weapon's parsed rules strikes at its own Initiative, not at a mount's.
    [Fact]
    public void ARiderWithoutCachedWeaponRules_StrikesAsItsWeaponSays()
    {
        var hero = Unit(a: 1, models: 1);
        Assert.Equal(1, new AttackResolver(TestHelpers.Repo).ResolveAttacks(hero, Unit(), TestHelpers.Repo.GetHandWeapon(), new CombatContext(),
            isMountAttack: false, isAttackerSide: true, null, 7, new OneFace(5), 0).TotalHits);
    }

    // FRENZY "together with all associated rules": the Immunity (Psychology) goes with it, so a Fear-causing foe scores from then on.
    // S1 cannot wound T10, so the frenzied unit is beaten by ranks every time.
    [Fact]
    public void LosingFrenzy_LosesItsImmunityToFear()
    {
        var rounds = new CombatEngine(TestHelpers.Repo).SimulateMultiRound(Unit("Fear", t: 10, models: 25, standard: true), Unit("Frenzy, Stubborn", s: 1),
            new CombatContext { CombatRound = 1 }, maxRounds: 2, iterations: 500, seed: 1).RoundSummaries;

        Assert.True(rounds[1].IterationsReached > 0);
        Assert.Equal(0, rounds[0].AvgAttackerBreakdown.FearBonus);
        Assert.Equal(2, rounds[1].AvgAttackerBreakdown.FearBonus);
    }

    // PRIMAL FURY gives Frenzy for the round anew, whatever was lost before.
    [Theory]
    [InlineData(false, 3)]
    [InlineData(true, 2)]
    public void PrimalFurysFrenzy_IsNotLost(bool beaten, int attacks)
    {
        var gor = Unit("Frenzy, Primal Fury", a: 1, models: 1);
        gor.FrenzyLost = beaten;
        var resolver = new AttackResolver(TestHelpers.Repo);
        var weapon = TestHelpers.Repo.GetHandWeapon();

        // A double 5 passes on Ld 10, and every attack hits on a 5.
        Assert.Equal(attacks, resolver.ResolveAttacks(gor, Unit(models: 30), weapon, new CombatContext { CombatRound = 2 },
            isMountAttack: false, isAttackerSide: true, weapon.Rules, 7, new OneFace(5), 0).TotalHits);
    }

    // ─── Hatred's armies ─────────────────────────────────────────

    // HATRED names armies, and ALLIANCE & ALIGNMENT lists those of the Forces of Order and of Destruction; the rest are non-aligned.
    [Theory]
    [InlineData("Chaos Dwarfs", "chaos-dwarfs")]
    [InlineData("Dogs of War", "dogs-of-war")]
    [InlineData("Cathay", "grand-cathay")]
    [InlineData("Grand Cathay", "grand-cathay")]
    [InlineData("Orcs & Goblins", "orcs-and-goblins")]
    [InlineData("Dwarfs", "dwarfs")]
    [InlineData("Forces of Destruction", "beastmen,chaos-dwarfs,daemons-of-chaos,dark-elves,orcs-and-goblins,skaven,vampire-counts,warriors-of-chaos")]
    [InlineData("Forces of Order", "bretonnia,dwarfs,grand-cathay,high-elves,lizardmen,the-empire,wood-elves")]
    public void AHatredsTarget_MatchesTheArmiesItNames(string target, string armies)
    {
        var matched = TestHelpers.Repo.AllFactions.Select(f => f.ToJsonKey()).Where(key => FactionRaces.HatredApplies(target, key)).Order();

        Assert.Equal(armies.Split(','), matched);
    }

    // ─── Saved lists ─────────────────────────────────────────────

    private static readonly JsonSerializerOptions Saved = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    // A modifier as a list saved it before WAR's sign was shown: -1 still hits on one better, and its rules are read as before.
    [Fact]
    public void ASavedModifier_LoadsWithTheSameEffect_AndSavesNothingNew()
    {
        const string json = """
            {"label":"Custom","source":"Manual","strengthBonus":1,"toHitModifier":-1,"toWoundModifier":1,
             "ruleOverrides":{"frenzy":true,"hatred":true,"killingBlow":true,"multipleWoundsRoll":"D3","allRuleNames":[]}}
            """;
        var modifier = JsonSerializer.Deserialize<UnitModifier>(json, Saved)!;
        var unit = Unit("Frenzy, Hatred (Dwarfs), Killing Blow", a: 1);
        unit.Modifiers.Add(modifier);
        var stats = new EffectiveStatsCalculator(TestHelpers.Repo).Compute(unit, Unit(), ChargeState.Neither, isAttackerSide: true);

        // S4 against T3 is a 3+ to wound, one worse; WS4 against WS4 a 4+ to hit, one better.
        Assert.Equal((4, 3, "4+"), (stats.EffectiveStrength, stats.ToHitNeeded, stats.ToWoundNeeded.ToString()));
        Assert.Equal("D3", unit.EffectiveSpecialRules.MultipleWoundsRoll);

        // What is derived is not saved: neither the shown sign nor the second sources, merged here to have them set.
        using var saved = JsonDocument.Parse(JsonSerializer.Serialize(
            modifier with { RuleOverrides = unit.EffectiveSpecialRules }, Saved));
        Assert.True(unit.EffectiveSpecialRules is { SecondFrenzy: true, SecondKillingBlow: true, OtherHatredTargets.Count: 1 });
        Assert.Equal(-1, saved.RootElement.GetProperty("toHitModifier").GetInt32());
        var members = saved.RootElement.EnumerateObject().Concat(saved.RootElement.GetProperty("ruleOverrides").EnumerateObject()).Select(p => p.Name);
        Assert.DoesNotContain(members, name => name is "toHitBonus" or "toWoundBonus" or "otherHatredTargets" or "frenzyAttacks" or "hasFearImmunity"
            || name.StartsWith("second", StringComparison.Ordinal));
    }
}
