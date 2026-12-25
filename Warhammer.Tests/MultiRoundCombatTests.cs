using Warhammer.Calculator;
using Warhammer.Calculator.Models;
using Warhammer.Models.Domain;
using Warhammer.Models.Json;

namespace Warhammer.Tests;

public class MultiRoundCombatTests
{
    [Fact]
    public void MultiRound_WeakVsStrong_StrongSideWins()
    {
        var repo = TestHelpers.CreateRepository();
        var engine = new CombatEngine(repo);

        // Strong attacker (S5, A2, high WS) vs weak defender (S3, A1, low WS)
        var attacker = new UnitConfiguration(TestHelpers.MakeUnit(ws: 5, s: 5, i: 4, a: 2, unitSize: "10+"))
            { ModelCount = 10, Frontage = 5 };
        var defender = new UnitConfiguration(TestHelpers.MakeUnit(ws: 2, s: 3, t: 3, i: 3, a: 1, unitSize: "10+"))
            { ModelCount = 10, Frontage = 5 };

        var context = new CombatContext { Charge = ChargeState.Neither, CombatRound = 1 };
        var result = engine.SimulateMultiRound(attacker, defender, context, maxRounds: 6, iterations: 2_000);

        // The strong side should win most of the time (wiped out, broke & caught, or broke & escaped)
        double defWipedPct = result.OutcomePcts.GetValueOrDefault(CombatOutcome.DefenderWipedOut);
        double defCaughtPct = result.OutcomePcts.GetValueOrDefault(CombatOutcome.DefenderBrokeCaught);
        double defEscapedPct = result.OutcomePcts.GetValueOrDefault(CombatOutcome.DefenderBrokeEscaped);
        double totalWin = defWipedPct + defCaughtPct + defEscapedPct;
        Assert.True(totalWin > 80,
            $"Strong attacker should win >80% (wiped={defWipedPct}%, caught={defCaughtPct}%, escaped={defEscapedPct}%)");
    }

    [Fact]
    public void MultiRound_MaxRoundsCap_Respected()
    {
        var repo = TestHelpers.CreateRepository();
        var engine = new CombatEngine(repo);

        // Two Unbreakable units that can barely wound each other — never break
        var attacker = new UnitConfiguration(TestHelpers.MakeUnit(
            ws: 3, s: 2, t: 5, i: 3, a: 1, specialRules: "Unbreakable", unitSize: "20+"))
            { ModelCount = 20, Frontage = 5 };
        var defender = new UnitConfiguration(TestHelpers.MakeUnit(
            ws: 3, s: 2, t: 5, i: 3, a: 1, specialRules: "Unbreakable", unitSize: "20+"))
            { ModelCount = 20, Frontage = 5 };

        var context = new CombatContext { Charge = ChargeState.Neither, CombatRound = 1 };
        var result = engine.SimulateMultiRound(attacker, defender, context, maxRounds: 3, iterations: 1_000);

        // Unbreakable + S2 vs T5 → almost all iterations should hit the 3-round cap
        double maxRoundsPct = result.OutcomePcts.GetValueOrDefault(CombatOutcome.MaxRoundsReached);
        Assert.True(maxRoundsPct > 90,
            $"Unbreakable tough units should hit max rounds >90% of the time, got {maxRoundsPct}%");
        Assert.Equal(3, result.MaxRounds);
    }

    [Fact]
    public void MultiRound_CasualtiesCarryBetweenRounds()
    {
        var repo = TestHelpers.CreateRepository();
        var engine = new CombatEngine(repo);

        // Stubborn units so they don't break — 10 vs 10, moderate damage
        var attacker = new UnitConfiguration(TestHelpers.MakeUnit(
            ws: 4, s: 4, i: 3, a: 1, specialRules: "Stubborn", ld: 9, unitSize: "10+"))
            { ModelCount = 10, Frontage = 5 };
        var defender = new UnitConfiguration(TestHelpers.MakeUnit(
            ws: 4, s: 4, t: 3, i: 3, a: 1, specialRules: "Stubborn", ld: 9, unitSize: "10+"))
            { ModelCount = 10, Frontage = 5 };

        var context = new CombatContext { Charge = ChargeState.Neither, CombatRound = 1 };
        var result = engine.SimulateMultiRound(attacker, defender, context, maxRounds: 4, iterations: 2_000);

        // Should have at least 2 rounds of data
        Assert.True(result.RoundSummaries.Count >= 2,
            "Should have at least 2 rounds of data");

        var round1 = result.RoundSummaries[0];
        var round2 = result.RoundSummaries[1];

        Assert.True(round1.AvgAttackerModelsRemaining > round2.AvgAttackerModelsRemaining,
            $"Attacker models should decline: R1={round1.AvgAttackerModelsRemaining}, R2={round2.AvgAttackerModelsRemaining}");
    }

    [Fact]
    public void MultiRound_Round2HasNoChargeBonus()
    {
        var repo = TestHelpers.CreateRepository();
        var engine = new CombatEngine(repo);

        // Stubborn so they don't break after round 1
        var attacker = new UnitConfiguration(TestHelpers.MakeUnit(
            ws: 4, s: 3, i: 3, a: 1, specialRules: "Stubborn", ld: 9, unitSize: "10+"))
            { ModelCount = 10, Frontage = 5 };
        var defender = new UnitConfiguration(TestHelpers.MakeUnit(
            ws: 4, s: 3, t: 3, i: 3, a: 1, specialRules: "Stubborn", ld: 9, unitSize: "10+"))
            { ModelCount = 10, Frontage = 5 };

        var context = new CombatContext
        {
            Charge = ChargeState.AttackerCharged,
            CombatRound = 1,
        };

        var result = engine.SimulateMultiRound(attacker, defender, context, maxRounds: 3, iterations: 2_000);

        // Round 1 should show charge bonus
        var r1 = result.RoundSummaries[0];
        Assert.True(r1.AvgAttackerBreakdown.ChargeBonus > 0.9,
            $"Round 1 should have charge bonus, got {r1.AvgAttackerBreakdown.ChargeBonus}");

        // Round 2 should have no charge bonus
        if (result.RoundSummaries.Count >= 2)
        {
            var r2 = result.RoundSummaries[1];
            Assert.Equal(0, r2.AvgAttackerBreakdown.ChargeBonus);
        }
    }

    [Fact]
    public void MultiRound_PerRoundStats_HaveFullBreakdown()
    {
        var repo = TestHelpers.CreateRepository();
        var engine = new CombatEngine(repo);

        var attacker = new UnitConfiguration(TestHelpers.MakeUnit(
            ws: 4, s: 3, i: 3, a: 1, specialRules: "Unbreakable", unitSize: "20+"))
            { ModelCount = 20, Frontage = 5, HasStandardBearer = true };
        var defender = new UnitConfiguration(TestHelpers.MakeUnit(
            ws: 4, s: 3, t: 3, i: 3, a: 1, specialRules: "Unbreakable", unitSize: "20+"))
            { ModelCount = 20, Frontage = 5 };

        var context = new CombatContext { CombatRound = 1 };
        var result = engine.SimulateMultiRound(attacker, defender, context, maxRounds: 3, iterations: 2_000);

        // Every round should have full CR breakdown data
        foreach (var round in result.RoundSummaries)
        {
            Assert.True(round.AvgAttackerWounds > 0, $"Round {round.Round}: attacker should deal wounds");
            Assert.True(round.AvgAttackerBreakdown.Wounds > 0, $"Round {round.Round}: wounds breakdown should be populated");
            Assert.True(round.AvgAttackerBreakdown.RankBonus > 0, $"Round {round.Round}: rank bonus should be populated");
            Assert.True(round.AvgAttackerBreakdown.StandardBearer > 0, $"Round {round.Round}: standard should be populated");
            Assert.True(round.IterationsReached > 0, $"Round {round.Round}: should have iterations");
        }
    }

    [Fact]
    public void MultiRound_Round1_MatchesSingleRound()
    {
        var repo = TestHelpers.CreateRepository();
        var engine = new CombatEngine(repo);

        var attacker = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, i: 3, a: 1, unitSize: "10+"))
            { ModelCount = 10, Frontage = 5 };
        var defender = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, t: 3, i: 3, a: 1, unitSize: "10+"))
            { ModelCount = 10, Frontage = 5 };

        var context = new CombatContext { CombatRound = 1 };

        var singleResult = engine.Simulate(attacker, defender, context, iterations: 5_000);
        var multiResult = engine.SimulateMultiRound(attacker, defender, context, maxRounds: 6, iterations: 5_000);

        // Round 1 stats should be in the same ballpark (different RNG seeds, but same distribution)
        double singleAvg = singleResult.AvgAttackerWounds;
        double multiAvg = multiResult.RoundSummaries[0].AvgAttackerWounds;

        Assert.True(Math.Abs(singleAvg - multiAvg) < 0.5,
            $"Round 1 stats should be similar: single={singleAvg}, multi={multiAvg}");
    }

    // An iteration stops after the round that decides it, and each round's figures average over the
    // iterations that fought it: here the defender breaks in round one, so no round adds up to more than all.
    [Fact]
    public void MultiRound_StopsOnceTheOutcomeIsDecided()
    {
        var engine = new CombatEngine(TestHelpers.CreateRepository());
        var attacker = new UnitConfiguration(TestHelpers.MakeUnit(ws: 5, s: 5, i: 5, a: 2, unitSize: "20+"))
            { ModelCount = 20, Frontage = 5 };
        var defender = new UnitConfiguration(TestHelpers.MakeUnit(ws: 2, s: 3, t: 3, i: 2, a: 1, ld: 5, unitSize: "20+"))
            { ModelCount = 20, Frontage = 5 };

        var result = engine.SimulateMultiRound(attacker, defender, new CombatContext { CombatRound = 1 },
            maxRounds: 6, iterations: 4_000, seed: 1);
        var rounds = result.RoundSummaries;

        Assert.Equal(4_000, rounds[0].IterationsReached);
        Assert.Equal(100, rounds[0].PctStillFighting);
        double fledOverall = 0;
        for (int r = 0; r < rounds.Count; r++)
        {
            Assert.InRange(rounds[r].DefenderFledPct, 0, 100);
            Assert.Equal(Math.Round(rounds[r].IterationsReached / 4_000.0 * 100, 1), rounds[r].PctStillFighting);
            if (r > 0) Assert.True(rounds[r].IterationsReached <= rounds[r - 1].IterationsReached);
            fledOverall += rounds[r].DefenderFledPct * rounds[r].PctStillFighting / 100;
        }
        Assert.True(fledOverall <= 100.5, $"the defender fled in {fledOverall:F1}% of fights over all rounds");

        // Every fight is over long before round six, which reports nothing.
        var last = rounds[^1];
        Assert.Equal(0, last.IterationsReached);
        Assert.Equal(0, last.PctStillFighting);
        Assert.Equal(0, last.AvgAttackerWounds);
        Assert.Equal(0, last.AvgDefenderModelsStart);
        Assert.Equal(0, last.DefenderFledPct);
        Assert.Empty(last.Distribution);
        Assert.True(result.AvgRoundsPlayed < 6);
    }

    // UNSTABLE: the wounds for losing a round stay lost, so the next round starts with that many fewer models.
    // A0 on both sides: four ranks (+3) and outnumbering (+1) beat one rank by 4 every round, and Ethereal is Unstable.
    [Theory]
    [InlineData("Unstable")]
    [InlineData("Ethereal")]
    public void UnstableWounds_CarryIntoTheNextRound(string rules)
    {
        var engine = new CombatEngine(TestHelpers.CreateRepository());
        var attacker = new UnitConfiguration(TestHelpers.MakeUnit(a: 0, unitSize: "20+"))
            { ModelCount = 20, Frontage = 5 };
        var unstable = new UnitConfiguration(TestHelpers.MakeUnit(a: 0, specialRules: rules, unitSize: "10+"))
            { ModelCount = 10, Frontage = 10 };

        var result = engine.SimulateMultiRound(attacker, unstable, new CombatContext { CombatRound = 1 },
            maxRounds: 6, iterations: 200, seed: 1);
        var rounds = result.RoundSummaries;

        Assert.Equal(4, rounds[0].AvgAttackerCombatRes);
        Assert.Equal(0, rounds[0].AvgDefenderCombatRes);
        // A round's models left count its Unstable wounds, and are what the next round starts with.
        Assert.Equal(6, rounds[0].AvgDefenderModelsRemaining);
        Assert.Equal(6, rounds[1].AvgDefenderModelsStart);
        Assert.Equal(2, rounds[1].AvgDefenderModelsRemaining);
        Assert.Equal(2, rounds[2].AvgDefenderModelsStart);
        Assert.Equal(0, rounds[2].AvgDefenderModelsRemaining);
        for (int r = 0; r + 1 < rounds.Count && rounds[r + 1].IterationsReached == rounds[r].IterationsReached; r++)
        {
            Assert.Equal(rounds[r].AvgAttackerModelsRemaining, rounds[r + 1].AvgAttackerModelsStart);
            Assert.Equal(rounds[r].AvgDefenderModelsRemaining, rounds[r + 1].AvgDefenderModelsStart);
        }
        // The third loss takes the last two: wiped out by Unstable wounds, the fight ends there.
        Assert.Equal(100, result.OutcomePcts.GetValueOrDefault(CombatOutcome.DefenderWipedOut));
        Assert.Equal(3, result.AvgRoundsPlayed);
        Assert.Equal(0, rounds[3].IterationsReached);
    }

    // WIPEOUT: a unit slain to the last model loses the round, whatever it scored before it fell.
    [Fact]
    public void Simulate_AWipedOutSideNeverWinsTheRound()
    {
        var engine = new CombatEngine(TestHelpers.CreateRepository());
        // Five that strike first and hard, then die to the thirty they charged.
        var chargers = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 10, t: 1, i: 10, a: 4,
            specialRules: "Fear", unitSize: "5+")) { ModelCount = 5, Frontage = 5, HasStandardBearer = true, HasMusician = true };
        var horde = new UnitConfiguration(TestHelpers.MakeUnit(ws: 10, s: 10, t: 3, i: 1, a: 3, unitSize: "30+"))
            { ModelCount = 30, Frontage = 5 };
        var context = new CombatContext { Charge = ChargeState.AttackerCharged, CombatRound = 1 };

        var single = engine.Simulate(chargers, horde, context, iterations: 4_000, seed: 3);
        var multi = engine.SimulateMultiRound(chargers, horde, context, maxRounds: 1, iterations: 4_000, seed: 3);

        // The CR difference stays the raw score, ahead for the chargers in many rounds they did not survive.
        double aheadOnScore = single.Distribution.Where(d => d.CombatResDifference > 0).Sum(d => d.Percentage);
        double wipedOut = multi.OutcomePcts.GetValueOrDefault(CombatOutcome.AttackerWipedOut);
        Assert.True(wipedOut > 60, $"the chargers were wiped out in only {wipedOut}% of fights");
        Assert.True(single.AttackerWinPct <= 100 - wipedOut + 2,
            $"the chargers won {single.AttackerWinPct}% of rounds but were wiped out in {wipedOut}%");
        Assert.True(aheadOnScore > single.AttackerWinPct + 5,
            $"ahead on score in {aheadOnScore}% against {single.AttackerWinPct}% won: the premise does not hold");
        Assert.Equal(single.AttackerWinPct, multi.RoundSummaries[0].AttackerWinPct, 3.0);
    }

    // OGRE CHARGE: charging Ogres count one more rank, so the Infantry they beat lose their Steadfast.
    [Fact]
    public void Steadfast_ChargingOgres_DenyTheDefeatedInfantryTheirSteadfast()
    {
        var repo = TestHelpers.CreateRepository();
        var engine = new CombatEngine(repo);

        // A0 on both sides and S1 impact hits that cannot wound T10, so the result is 4 to 2 with or without Ogre Charge.
        // Eight Ogres of Unit Strength 2 against sixteen: neither side outnumbers.
        UnitConfiguration Bulls(string? rules) =>
            new(TestHelpers.MakeUnit(troopType: "Monstrous Infantry", s: 1, a: 0, specialRules: rules,
                unitSize: "3+", baseSize: "40x40")) { ModelCount = 8, Frontage = 3, HasStandardBearer = true };
        UnitConfiguration Infantry() =>
            new(TestHelpers.MakeUnit(t: 10, a: 0, ld: 7, unitSize: "15+")) { ModelCount = 16, Frontage = 5 };
        var charge = new CombatContext { Charge = ChargeState.AttackerCharged, CombatRound = 1 };

        var withOgreCharge = engine.SimulateMultiRound(Bulls("Ogre Charge"), Infantry(), charge,
            maxRounds: 1, iterations: 2_000, seed: 1).RoundSummaries[0];
        var without = engine.SimulateMultiRound(Bulls(null), Infantry(), charge,
            maxRounds: 1, iterations: 2_000, seed: 1).RoundSummaries[0];

        Assert.Equal(0, withOgreCharge.AvgAttackerWounds);
        Assert.Equal(4, withOgreCharge.AvgAttackerCombatRes);
        Assert.Equal(2, withOgreCharge.AvgDefenderCombatRes);
        Assert.Equal(4, without.AvgAttackerCombatRes);
        Assert.Equal(100, withOgreCharge.DefenderTestedPct);
        Assert.Equal(100, without.DefenderTestedPct);
        // 2 ranks after the first against the Ogres' 1 + 1: Ld 7 - 2, fleeing on 26 in 36.
        TestHelpers.AssertRate(withOgreCharge.DefenderFledPct, 65, 80, "Not Steadfast against charging Ogres");
        // Against 1 without Ogre Charge: Steadfast on Ld 7, fleeing on 15 in 36.
        TestHelpers.AssertRate(without.DefenderFledPct, 35, 49, "Steadfast without Ogre Charge");
    }

    // THE LANCE FORMATION: charging knights that lose count their own ranks after the first double.
    [Fact]
    public void Steadfast_ChargingLance_DoublesItsRanksWhenItLoses()
    {
        var repo = TestHelpers.CreateRepository();
        var engine = new CombatEngine(repo);

        // A0 riders on A0 horses against A0 Infantry: only ranks, outnumbering and charge decide.
        var horse = new ProfileEntry { Name = "Warhorse", M = 8, WS = 3, S = 3, T = 3, W = 1, I = 3, A = 0 };
        UnitConfiguration Knights() =>
            new(TestHelpers.MakeUnit(troopType: "Cavalry", a: 0, ld: 7, specialRules: "Lance Formation",
                unitSize: "3+", baseSize: "25x50", mountProfile: horse)) { ModelCount = 9, Frontage = 3 };
        UnitConfiguration Infantry() =>
            new(TestHelpers.MakeUnit(a: 0, unitSize: "20+")) { ModelCount = 20, Frontage = 5 };

        var charging = engine.SimulateMultiRound(Knights(), Infantry(),
            new CombatContext { Charge = ChargeState.AttackerCharged, CombatRound = 1 },
            maxRounds: 1, iterations: 2_000, seed: 1).RoundSummaries[0];
        var notCharging = engine.SimulateMultiRound(Knights(), Infantry(),
            new CombatContext { Charge = ChargeState.Neither, CombatRound = 1 },
            maxRounds: 1, iterations: 2_000, seed: 1).RoundSummaries[0];

        // Charging: ranks +2 (three ranks three wide, capped at +2) and charge +1 = 3, against ranks +3 and outnumbering +1 (Unit Strength 20 to 18) = 4.
        Assert.Equal(3, charging.AvgAttackerCombatRes);
        Assert.Equal(4, charging.AvgDefenderCombatRes);
        Assert.Equal(100, charging.AttackerTestedPct);
        // 2 after the first, doubled to 4, beat the Infantry's 3: Steadfast on Ld 7, fleeing on 15 in 36.
        TestHelpers.AssertRate(charging.AttackerFledPct, 35, 49, "Steadfast charging in Lance Formation");

        // Not charging: 2 against 4, and 2 after the first do not beat 3: Ld 7 - 2, fleeing on 26 in 36.
        Assert.Equal(2, notCharging.AvgAttackerCombatRes);
        Assert.Equal(100, notCharging.AttackerTestedPct);
        TestHelpers.AssertRate(notCharging.AttackerFledPct, 65, 80, "Not Steadfast without the charge");
    }
}

/// <summary>
/// Wall-clock assertions run alone: xUnit runs test classes in parallel, so on a shared CI
/// runner the other simulation tests steal the cores this stopwatch is timing. A
/// parallel-disabled collection runs after the parallel phase, with the process to itself.
/// </summary>
[CollectionDefinition(nameof(PerformanceGated), DisableParallelization = true)]
public class PerformanceGated;

[Collection(nameof(PerformanceGated))]
public class MultiRoundPerformanceTests
{
    [Fact]
    public void MultiRound_PerformanceAcceptable()
    {
        var repo = TestHelpers.CreateRepository();
        var engine = new CombatEngine(repo);

        var attacker = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, i: 3, a: 1, unitSize: "20+"))
            { ModelCount = 20, Frontage = 5 };
        var defender = new UnitConfiguration(TestHelpers.MakeUnit(ws: 4, s: 3, t: 3, i: 3, a: 1, unitSize: "20+"))
            { ModelCount = 20, Frontage = 5 };

        var context = new CombatContext { CombatRound = 1 };
        var result = engine.SimulateMultiRound(attacker, defender, context, maxRounds: 6, iterations: 10_000);

        // ~680ms on a dev machine; the budget allows a hosted runner running it solo to be
        // 4x slower while still catching a real order-of-magnitude regression.
        Assert.True(result.ElapsedMs < 3_000,
            $"10K iterations × 6 rounds took {result.ElapsedMs}ms, expected < 3000ms");
    }
}
