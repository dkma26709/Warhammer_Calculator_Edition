using System.Diagnostics;
using Warhammer.Calculator.Models;
using Warhammer.Models.Domain;
using Warhammer.Services;

namespace Warhammer.Calculator;

public class CombatEngine
{
    private readonly IGameDataRepository _repo;

    public CombatEngine(IGameDataRepository repo)
    {
        _repo = repo;
    }

    public CombatSimulationResult Simulate(
        UnitConfiguration attacker,
        UnitConfiguration defender,
        CombatContext context,
        int iterations = 10_000,
        int? seed = null)
    {
        var sw = Stopwatch.StartNew();
        var resolver = new CombatResolver(_repo);
        var rng = seed is int s ? new Random(s) : new Random();

        // Pre-build attack groups once (weapon parsing, parry calc, sorting)
        var groups = resolver.PrepareAttackGroups(attacker, defender, context);

        int attackerWins = 0;
        int defenderWins = 0;
        int draws = 0;

        long totalAttackerWounds = 0;
        long totalDefenderWounds = 0;
        long totalAttackerCR = 0;
        long totalDefenderCR = 0;

        double sumAttWounds = 0, sumAttRank = 0, sumAttStd = 0, sumAttCharge = 0, sumAttFear = 0, sumAttOutnumber = 0, sumAttMusician = 0;
        double sumDefWounds = 0, sumDefRank = 0, sumDefStd = 0, sumDefCharge = 0, sumDefFear = 0, sumDefOutnumber = 0, sumDefMusician = 0;

        var distribution = new Dictionary<int, int>();
        var attackerWoundDist = new Dictionary<int, int>();
        var defenderWoundDist = new Dictionary<int, int>();

        for (int i = 0; i < iterations; i++)
        {
            var result = resolver.ResolveRound(attacker, defender, context, groups, rng);

            totalAttackerWounds += result.AttackerWoundsDealt;
            totalDefenderWounds += result.DefenderWoundsDealt;
            totalAttackerCR += result.AttackerCombatRes;
            totalDefenderCR += result.DefenderCombatRes;

            sumAttWounds += result.AttackerBreakdown.Wounds;
            sumAttRank += result.AttackerBreakdown.RankBonus;
            sumAttStd += result.AttackerBreakdown.StandardBearer;
            sumAttCharge += result.AttackerBreakdown.ChargeBonus;
            sumAttFear += result.AttackerBreakdown.FearBonus;
            sumAttOutnumber += result.AttackerBreakdown.OutnumberBonus;
            sumAttMusician += result.AttackerBreakdown.MusicianBonus;

            sumDefWounds += result.DefenderBreakdown.Wounds;
            sumDefRank += result.DefenderBreakdown.RankBonus;
            sumDefStd += result.DefenderBreakdown.StandardBearer;
            sumDefCharge += result.DefenderBreakdown.ChargeBonus;
            sumDefFear += result.DefenderBreakdown.FearBonus;
            sumDefOutnumber += result.DefenderBreakdown.OutnumberBonus;
            sumDefMusician += result.DefenderBreakdown.MusicianBonus;

            int diff = result.AttackerCombatRes - result.DefenderCombatRes;
            if (result.Winner == RoundWinner.Attacker) attackerWins++;
            else if (result.Winner == RoundWinner.Defender) defenderWins++;
            else draws++;

            distribution[diff] = distribution.GetValueOrDefault(diff) + 1;
            attackerWoundDist[result.AttackerWoundsDealt] = attackerWoundDist.GetValueOrDefault(result.AttackerWoundsDealt) + 1;
            defenderWoundDist[result.DefenderWoundsDealt] = defenderWoundDist.GetValueOrDefault(result.DefenderWoundsDealt) + 1;
        }

        sw.Stop();
        double n = iterations;

        return new CombatSimulationResult
        {
            Iterations = iterations,
            ElapsedMs = sw.ElapsedMilliseconds,
            AttackerWinPct = Math.Round(attackerWins / n * 100, 1),
            DefenderWinPct = Math.Round(defenderWins / n * 100, 1),
            DrawPct = Math.Round(draws / n * 100, 1),
            AvgAttackerWounds = Math.Round(totalAttackerWounds / n, 2),
            AvgDefenderWounds = Math.Round(totalDefenderWounds / n, 2),
            AvgAttackerCombatRes = Math.Round(totalAttackerCR / n, 2),
            AvgDefenderCombatRes = Math.Round(totalDefenderCR / n, 2),
            AvgAttackerBreakdown = new CombatResBreakdown
            {
                Wounds = Math.Round(sumAttWounds / n, 2),
                RankBonus = Math.Round(sumAttRank / n, 2),
                StandardBearer = Math.Round(sumAttStd / n, 2),
                ChargeBonus = Math.Round(sumAttCharge / n, 2),
                FearBonus = Math.Round(sumAttFear / n, 2),
                OutnumberBonus = Math.Round(sumAttOutnumber / n, 2),
                MusicianBonus = Math.Round(sumAttMusician / n, 2)
            },
            AvgDefenderBreakdown = new CombatResBreakdown
            {
                Wounds = Math.Round(sumDefWounds / n, 2),
                RankBonus = Math.Round(sumDefRank / n, 2),
                StandardBearer = Math.Round(sumDefStd / n, 2),
                ChargeBonus = Math.Round(sumDefCharge / n, 2),
                FearBonus = Math.Round(sumDefFear / n, 2),
                OutnumberBonus = Math.Round(sumDefOutnumber / n, 2),
                MusicianBonus = Math.Round(sumDefMusician / n, 2)
            },
            Distribution = distribution
                .OrderBy(kv => kv.Key)
                .Select(kv => new DistributionEntry
                {
                    CombatResDifference = kv.Key,
                    Count = kv.Value,
                    Percentage = Math.Round(kv.Value / n * 100, 1)
                })
                .ToList(),
            AttackerWoundDistribution = attackerWoundDist
                .OrderBy(kv => kv.Key)
                .Select(kv => new WoundDistributionEntry
                {
                    Wounds = kv.Key,
                    Count = kv.Value,
                    Percentage = Math.Round(kv.Value / n * 100, 1)
                })
                .ToList(),
            DefenderWoundDistribution = defenderWoundDist
                .OrderBy(kv => kv.Key)
                .Select(kv => new WoundDistributionEntry
                {
                    Wounds = kv.Key,
                    Count = kv.Value,
                    Percentage = Math.Round(kv.Value / n * 100, 1)
                })
                .ToList()
        };
    }

    /// <summary>
    /// Simulate multiple rounds of combat per iteration, carrying casualties forward. An iteration
    /// stops after the round that decides its outcome — a side wiped out, Unstable wounds included,
    /// or broken, then caught or escaping — or when the max round cap is reached.
    /// </summary>
    public MultiRoundSimulationResult SimulateMultiRound(
        UnitConfiguration attacker,
        UnitConfiguration defender,
        CombatContext context,
        int maxRounds = 6,
        int iterations = 10_000,
        int? seed = null)
    {
        var sw = Stopwatch.StartNew();
        var resolver = new CombatResolver(_repo);
        var rng = seed is int s ? new Random(s) : new Random();

        // Groups are pre-built rather than rebuilt per iteration — they reference the
        // attacker/defender objects, and computed properties (TotalAttacks, Ranks, etc.) read
        // ModelCount dynamically. They do cache round- and charge-dependent values, so there
        // is one set for the charge round and one for the rounds after it.
        var groupSets = resolver.PrepareRoundGroups(attacker, defender, context, maxRounds);

        int origAttModels = attacker.ModelCount;
        int origDefModels = defender.ModelCount;
        int attW = attacker.BestW;
        int defW = defender.BestW;
        bool attThirsts = attacker.SpecialRules.RedThirst && !defender.IsBloodless;
        bool defThirsts = defender.SpecialRules.RedThirst && !attacker.IsBloodless;
        int attRiderW = attacker.RiderWounds;
        int defRiderW = defender.RiderWounds;

        var outcomeCounts = new Dictionary<CombatOutcome, int>();
        long totalRoundsPlayed = 0;

        // Per-round accumulators (index 0 = round 1), summed over the iterations that fought the
        // round: an iteration stops after the round that decides its outcome.
        var roundOngoing = new int[maxRounds]; // iterations that fought this round
        var roundAttModelsStartSum = new long[maxRounds]; // models at START of round
        var roundAttModelsEndSum = new long[maxRounds];   // models at END of round
        var roundDefModelsStartSum = new long[maxRounds];
        var roundDefModelsEndSum = new long[maxRounds];
        var roundAttWins = new int[maxRounds];
        var roundDefWins = new int[maxRounds];
        var roundDraws = new int[maxRounds];
        var roundTotalAttWounds = new long[maxRounds];
        var roundTotalDefWounds = new long[maxRounds];
        var roundTotalAttCR = new long[maxRounds];
        var roundTotalDefCR = new long[maxRounds];
        var roundSumAttBreakdown = new double[maxRounds, 7]; // Wounds,Rank,Std,Charge,Fear,Musician,Outnumber
        var roundSumDefBreakdown = new double[maxRounds, 7];

        // Per-round break test accumulators
        var roundAttTested = new int[maxRounds];
        var roundAttFled = new int[maxRounds];
        var roundDefTested = new int[maxRounds];
        var roundDefFled = new int[maxRounds];

        // Per-round distribution accumulators
        var roundCRDist = new Dictionary<int, int>[maxRounds];
        var roundAttWoundDist = new Dictionary<int, int>[maxRounds];
        var roundDefWoundDist = new Dictionary<int, int>[maxRounds];
        for (int r = 0; r < maxRounds; r++)
        {
            roundCRDist[r] = new Dictionary<int, int>();
            roundAttWoundDist[r] = new Dictionary<int, int>();
            roundDefWoundDist[r] = new Dictionary<int, int>();
        }

        try
        {
            for (int i = 0; i < iterations; i++)
            {
                var attackerState = new CombatUnitState(origAttModels, attW);
                var defenderState = new CombatUnitState(origDefModels, defW);
                attacker.FrenzyLost = defender.FrenzyLost = false;

                CombatOutcome outcome = CombatOutcome.MaxRoundsReached;
                bool outcomeDecided = false;
                int roundOfOutcome = maxRounds;

                // The iteration fights on until the round that decides its outcome, whose stats and
                // break test still count, or the round cap.
                for (int round = 1; round <= maxRounds && !outcomeDecided; round++)
                {
                    int ri = round - 1;

                    roundAttModelsStartSum[ri] += attackerState.CurrentModelCount;
                    roundDefModelsStartSum[ri] += defenderState.CurrentModelCount;

                    attacker.ModelCount = attackerState.CurrentModelCount;
                    defender.ModelCount = defenderState.CurrentModelCount;

                    var roundContext = round == 1
                        ? context
                        : context with { CombatRound = round, Charge = ChargeState.Neither };
                    var result = resolver.ResolveRound(attacker, defender, roundContext,
                        groupSets.For(round), rng, ref attackerState, ref defenderState);

                    roundOngoing[ri]++;

                    // Accumulate per-round stats
                    roundTotalAttWounds[ri] += result.AttackerWoundsDealt;
                    roundTotalDefWounds[ri] += result.DefenderWoundsDealt;
                    roundTotalAttCR[ri] += result.AttackerCombatRes;
                    roundTotalDefCR[ri] += result.DefenderCombatRes;

                    int diff = result.AttackerCombatRes - result.DefenderCombatRes;
                    if (result.Winner == RoundWinner.Attacker) roundAttWins[ri]++;
                    else if (result.Winner == RoundWinner.Defender) roundDefWins[ri]++;
                    else roundDraws[ri]++;

                    roundSumAttBreakdown[ri, 0] += result.AttackerBreakdown.Wounds;
                    roundSumAttBreakdown[ri, 1] += result.AttackerBreakdown.RankBonus;
                    roundSumAttBreakdown[ri, 2] += result.AttackerBreakdown.StandardBearer;
                    roundSumAttBreakdown[ri, 3] += result.AttackerBreakdown.ChargeBonus;
                    roundSumAttBreakdown[ri, 4] += result.AttackerBreakdown.FearBonus;
                    roundSumAttBreakdown[ri, 5] += result.AttackerBreakdown.MusicianBonus;
                    roundSumAttBreakdown[ri, 6] += result.AttackerBreakdown.OutnumberBonus;

                    roundSumDefBreakdown[ri, 0] += result.DefenderBreakdown.Wounds;
                    roundSumDefBreakdown[ri, 1] += result.DefenderBreakdown.RankBonus;
                    roundSumDefBreakdown[ri, 2] += result.DefenderBreakdown.StandardBearer;
                    roundSumDefBreakdown[ri, 3] += result.DefenderBreakdown.ChargeBonus;
                    roundSumDefBreakdown[ri, 4] += result.DefenderBreakdown.FearBonus;
                    roundSumDefBreakdown[ri, 5] += result.DefenderBreakdown.MusicianBonus;
                    roundSumDefBreakdown[ri, 6] += result.DefenderBreakdown.OutnumberBonus;

                    roundCRDist[ri][diff] = roundCRDist[ri].GetValueOrDefault(diff) + 1;
                    roundAttWoundDist[ri][result.AttackerWoundsDealt] = roundAttWoundDist[ri].GetValueOrDefault(result.AttackerWoundsDealt) + 1;
                    roundDefWoundDist[ri][result.DefenderWoundsDealt] = roundDefWoundDist[ri].GetValueOrDefault(result.DefenderWoundsDealt) + 1;

                    // A wipeout decides the outcome
                    bool attDead = attackerState.CurrentModelCount <= 0;
                    bool defDead = defenderState.CurrentModelCount <= 0;

                    if (attDead && defDead) { outcome = CombatOutcome.BothWipedOut; outcomeDecided = true; roundOfOutcome = round; }
                    else if (attDead) { outcome = CombatOutcome.AttackerWipedOut; outcomeDecided = true; roundOfOutcome = round; }
                    else if (defDead) { outcome = CombatOutcome.DefenderWipedOut; outcomeDecided = true; roundOfOutcome = round; }

                    // Break test: only when both sides are still standing.
                    if (!attDead && !defDead)
                    {
                        int crDiff = result.AttackerCombatRes - result.DefenderCombatRes;
                        if (crDiff != 0)
                        {
                            bool attackerLost = crDiff < 0;
                            // A ref, so Unstable wounds reach the state the next round starts from.
                            ref var loserState = ref (attackerLost ? ref attackerState : ref defenderState);
                            var loserUnit = attackerLost ? attacker : defender;
                            var winnerUnit = attackerLost ? defender : attacker;
                            ref var winnerState = ref (attackerLost ? ref defenderState : ref attackerState);

                            // Steadfast compares complete ranks after the first, which a charge can add to.
                            int loserRanks = loserUnit.SteadfastRanks(loserState.CurrentModelCount,
                                roundContext.IsCharging(isAttackerSide: attackerLost), testing: true);
                            int winnerRanks = winnerUnit.SteadfastRanks(winnerState.CurrentModelCount,
                                roundContext.IsCharging(isAttackerSide: !attackerLost), testing: false);

                            // Track who was tested
                            if (attackerLost) roundAttTested[ri]++;
                            else roundDefTested[ri]++;

                            var breakResult = BreakTestResolver.Resolve(
                                Math.Abs(crDiff),
                                loserUnit.Leadership,
                                loserUnit.EffectiveSpecialRules,
                                loserRanks,
                                winnerRanks,
                                rng);

                            switch (breakResult.Outcome)
                            {
                                case BreakTestOutcome.Failed:
                                {
                                    // Track who fled
                                    if (attackerLost) roundAttFled[ri]++;
                                    else roundDefFled[ri]++;

                                    var loserRules = loserUnit.EffectiveSpecialRules;
                                    var winnerRules = (attackerLost ? defender : attacker).EffectiveSpecialRules;
                                    bool fleerSwift = loserRules.Swiftstride;
                                    bool pursuerSwift = winnerRules.Swiftstride;

                                    var fleeResult = FleeAndPursueResolver.Resolve(fleerSwift, pursuerSwift, rng, winnerRules.MarkOfSlaanesh);

                                    outcome = (attackerLost, fleeResult) switch
                                    {
                                        (true, FleeResult.Caught) => CombatOutcome.AttackerBrokeCaught,
                                        (true, _) => CombatOutcome.AttackerBrokeEscaped,
                                        (false, FleeResult.Caught) => CombatOutcome.DefenderBrokeCaught,
                                        _ => CombatOutcome.DefenderBrokeEscaped
                                    };
                                    outcomeDecided = true; roundOfOutcome = round;
                                    break;
                                }

                                case BreakTestOutcome.UnstableWounds:
                                    if (breakResult.UnstableWoundsDealt > 0)
                                    {
                                        int cappedUnstable = Math.Min(
                                            breakResult.UnstableWoundsDealt,
                                            loserState.TotalRemainingHP);
                                        int crumbled = loserState.ApplyCasualties(cappedUnstable);
                                        // CURSE OF THE NECROPOLIS on the winner, too late for the combat resolution.
                                        resolver.ResolveCurses(loserUnit, crumbled, ref loserState,
                                            winnerUnit, 0, ref winnerState, rng);

                                        bool loserGone = loserState.CurrentModelCount <= 0;
                                        bool winnerGone = winnerState.CurrentModelCount <= 0;
                                        if (loserGone || winnerGone)
                                        {
                                            outcome = loserGone && winnerGone ? CombatOutcome.BothWipedOut
                                                : loserGone == attackerLost ? CombatOutcome.AttackerWipedOut
                                                : CombatOutcome.DefenderWipedOut;
                                            outcomeDecided = true; roundOfOutcome = round;
                                        }
                                    }
                                    break;
                            }

                            // LOSING FRENZY: a unit beaten in combat has none in the rounds it fights on.
                            loserUnit.FrenzyLost = true;
                        }
                    }

                    // THE RED THIRST: "Roll a D6 at the end of each Close Combat phase" in which its Vampire slew a model.
                    if (!outcomeDecided)
                    {
                        if (attThirsts && result.AttackerSlewAModel && rng.Next(1, 7) >= 5) attackerState.RecoverWound(attRiderW);
                        if (defThirsts && result.DefenderSlewAModel && rng.Next(1, 7) >= 5) defenderState.RecoverWound(defRiderW);
                    }

                    // Models left after the break test, Unstable wounds included: the next round starts with these.
                    roundAttModelsEndSum[ri] += attackerState.CurrentModelCount;
                    roundDefModelsEndSum[ri] += defenderState.CurrentModelCount;
                }

                totalRoundsPlayed += roundOfOutcome;
                outcomeCounts[outcome] = outcomeCounts.GetValueOrDefault(outcome) + 1;
            }
        }
        finally
        {
            attacker.ModelCount = origAttModels;
            defender.ModelCount = origDefModels;
            attacker.FrenzyLost = defender.FrenzyLost = false;
        }

        sw.Stop();
        double n = iterations;

        // Build per-round summaries, averaged over the iterations that fought each round.
        var roundSummaries = new List<RoundSummary>(maxRounds);
        for (int r = 0; r < maxRounds; r++)
        {
            int reached = roundOngoing[r];
            roundSummaries.Add(new RoundSummary
            {
                Round = r + 1,
                IterationsReached = reached,
                PctStillFighting = Math.Round(reached / n * 100, 1),
                AvgAttackerModelsStart = Average(roundAttModelsStartSum[r], reached),
                AvgDefenderModelsStart = Average(roundDefModelsStartSum[r], reached),
                AvgAttackerModelsRemaining = Average(roundAttModelsEndSum[r], reached),
                AvgDefenderModelsRemaining = Average(roundDefModelsEndSum[r], reached),
                AttackerTestedPct = Percent(roundAttTested[r], reached),
                AttackerFledPct = Percent(roundAttFled[r], reached),
                DefenderTestedPct = Percent(roundDefTested[r], reached),
                DefenderFledPct = Percent(roundDefFled[r], reached),
                AttackerWinPct = Percent(roundAttWins[r], reached),
                DefenderWinPct = Percent(roundDefWins[r], reached),
                DrawPct = Percent(roundDraws[r], reached),
                AvgAttackerWounds = Average(roundTotalAttWounds[r], reached),
                AvgDefenderWounds = Average(roundTotalDefWounds[r], reached),
                AvgAttackerCombatRes = Average(roundTotalAttCR[r], reached),
                AvgDefenderCombatRes = Average(roundTotalDefCR[r], reached),
                AvgAttackerBreakdown = new CombatResBreakdown
                {
                    Wounds = Average(roundSumAttBreakdown[r, 0], reached),
                    RankBonus = Average(roundSumAttBreakdown[r, 1], reached),
                    StandardBearer = Average(roundSumAttBreakdown[r, 2], reached),
                    ChargeBonus = Average(roundSumAttBreakdown[r, 3], reached),
                    FearBonus = Average(roundSumAttBreakdown[r, 4], reached),
                    MusicianBonus = Average(roundSumAttBreakdown[r, 5], reached),
                    OutnumberBonus = Average(roundSumAttBreakdown[r, 6], reached)
                },
                AvgDefenderBreakdown = new CombatResBreakdown
                {
                    Wounds = Average(roundSumDefBreakdown[r, 0], reached),
                    RankBonus = Average(roundSumDefBreakdown[r, 1], reached),
                    StandardBearer = Average(roundSumDefBreakdown[r, 2], reached),
                    ChargeBonus = Average(roundSumDefBreakdown[r, 3], reached),
                    FearBonus = Average(roundSumDefBreakdown[r, 4], reached),
                    MusicianBonus = Average(roundSumDefBreakdown[r, 5], reached),
                    OutnumberBonus = Average(roundSumDefBreakdown[r, 6], reached)
                },
                Distribution = roundCRDist[r]
                    .OrderBy(kv => kv.Key)
                    .Select(kv => new DistributionEntry
                    {
                        CombatResDifference = kv.Key,
                        Count = kv.Value,
                        Percentage = Percent(kv.Value, reached)
                    })
                    .ToList(),
                AttackerWoundDistribution = roundAttWoundDist[r]
                    .OrderBy(kv => kv.Key)
                    .Select(kv => new WoundDistributionEntry
                    {
                        Wounds = kv.Key,
                        Count = kv.Value,
                        Percentage = Percent(kv.Value, reached)
                    })
                    .ToList(),
                DefenderWoundDistribution = roundDefWoundDist[r]
                    .OrderBy(kv => kv.Key)
                    .Select(kv => new WoundDistributionEntry
                    {
                        Wounds = kv.Key,
                        Count = kv.Value,
                        Percentage = Percent(kv.Value, reached)
                    })
                    .ToList()
            });
        }

        // Build outcome percentages
        var outcomePcts = new Dictionary<CombatOutcome, double>();
        foreach (var (outcome, count) in outcomeCounts)
            outcomePcts[outcome] = Math.Round(count / n * 100, 1);

        return new MultiRoundSimulationResult
        {
            Iterations = iterations,
            ElapsedMs = sw.ElapsedMilliseconds,
            MaxRounds = maxRounds,
            AvgRoundsPlayed = Math.Round(totalRoundsPlayed / n, 2),
            OutcomePcts = outcomePcts,
            RoundSummaries = roundSummaries
        };
    }

    // A per-round average over the iterations that fought the round; zero for a round none reached.
    private static double Average(double sum, int reached) =>
        reached > 0 ? Math.Round(sum / reached, 2) : 0;

    // A per-round percentage of the iterations that fought the round; zero for a round none reached.
    private static double Percent(double count, int reached) =>
        reached > 0 ? Math.Round(count / reached * 100, 1) : 0;
}
