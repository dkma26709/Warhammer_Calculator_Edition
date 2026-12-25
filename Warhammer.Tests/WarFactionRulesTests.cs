using System.Text.Json;
using System.Text.Json.Serialization;
using Warhammer.Calculator;
using Warhammer.Calculator.Models;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;

namespace Warhammer.Tests;

/// <summary>
/// The Marks of Chaos and the other armies' faction rules, two sources in one unit's own rules, and whom a Hatred names,
/// by the WAR rule each test names. Daemons are in <see cref="WarDaemonRulesTests"/>.
/// </summary>
public class WarFactionRulesTests : WarFightTestBase
{
    private static UnitModifier Grants(ParsedSpecialRules rules) => new() { Label = "Custom", Source = "Manual", RuleOverrides = rules };

    // ─── Marks of Chaos ──────────────────────────────────────────

    // Mark of Nurgle: "add +1 to their Toughness", which every entry prints as "included in profile": nothing more.
    [Theory]
    [InlineData("Putrid Blightkings")]
    [InlineData("Rot Knights")]
    [InlineData("Festus the Leechlord")]
    public void TheMarkOfNurgle_IsInTheProfile(string name)
    {
        var marked = Entry(FactionKey.WarriorsOfChaos, name);

        Assert.Equal(marked.PrimaryProfile.T, marked.BestT);
        // One WS better hits on 3+, and is hit back on 4+: no Weapon Skill is lowered or raised.
        Assert.Equal(3, ToHit(Unit(ws: marked.BestWS + 1), marked));
        Assert.Equal(4, ToHit(marked, Unit(ws: marked.PrimaryProfile.WS!.Value)));
    }

    // Mark of Slaanesh: Immunity (Psychology), so a Fear-causing enemy has no bonus, and no re-roll of successful wounds.
    [Fact]
    public void TheMarkOfSlaanesh_GivesImmunityPsychology()
    {
        var marked = Unit("Mark of Slaanesh");

        Assert.Equal(0, Round(marked, Unit("Fear", a: 0), new ScriptedDice(1)).DefenderBreakdown.FearBonus);
        // A wound rolled as 4 and then 1 stands.
        Assert.Equal(1, Strike(Unit(), marked, new ScriptedDice(1, 6, 4)).TotalWoundsInflicted);
    }

    // Mark of Slaanesh: "may re-roll the lowest dice on their … pursuit distances"; RE-ROLL: never a die Swiftstride re-rolled.
    [Theory]
    [InlineData(false, true, 6, 1, 4, 2)]          // 5 falls short of 6; the 1 re-rolled to a 2 catches
    [InlineData(false, true, 7, 4, 3, 3)]          // the 3 is re-rolled, here for the same 3, and 7 catches 7
    [InlineData(false, false, 9, 4, 4, 6)]         // a lowest die of 4 stands
    [InlineData(true, false, 8, 1, 2, 5, 6)]       // Swiftstride's 1 became the 2, still the lowest: it stands
    [InlineData(true, true, 9, 1, 3, 3, 6)]        // two equal dice: the one not re-rolled
    public void TheMarkOfSlaanesh_ReRollsTheLowestPursuitDie(bool swiftstride, bool caught, int fled, params int[] pursuit)
    {
        // The fleer rolls first: two dice that add up to its distance.
        var dice = new ScriptedDice(1, [fled / 2, fled - fled / 2, .. pursuit]);

        Assert.Equal(caught ? FleeResult.Caught : FleeResult.Escaped,
            FleeAndPursueResolver.Resolve(fleerHasSwiftstride: false, swiftstride, dice, pursuerRerollsLowest: true));
    }

    // Mark of Slaanesh: the winner's Mark counts, whichever side it is.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheMarkOfSlaanesh_IsThePursuers(bool pursuerIsAttacker)
    {
        var (pursuer, fleer) = (Unit("Mark of Slaanesh", s: 6, t: 6, i: 8, a: 5), Unit(t: 1, w: 3, ld: 2));
        var result = pursuerIsAttacker
            ? Engine.SimulateMultiRound(pursuer, fleer, new CombatContext(), 6, 40_000, seed: 3)
            : Engine.SimulateMultiRound(fleer, pursuer, new CombatContext(), 6, 40_000, seed: 3);
        double caught = result.OutcomePcts[pursuerIsAttacker ? CombatOutcome.DefenderBrokeCaught : CombatOutcome.AttackerBrokeCaught];
        double escaped = result.OutcomePcts[pursuerIsAttacker ? CombatOutcome.DefenderBrokeEscaped : CombatOutcome.AttackerBrokeEscaped];

        // Exactly: every pursuit of two dice, the lowest re-rolled at 3 or less, against every flight of two.
        int[] die = [1, 2, 3, 4, 5, 6];
        double expected = (from a in die from b in die from c in die from f in die from g in die
                           let low = Math.Min(a, b)
                           select (low <= 3 ? Math.Max(a, b) + c : a + b) >= f + g ? 1.0 : 0.0).Average();
        Assert.Equal(expected, caught / (caught + escaped), 0.015);
    }

    // ─── The Red Thirst ──────────────────────────────────────────

    // THE RED THIRST gives no Frenzy.
    [Theory]
    [InlineData("Count")]
    [InlineData("Varghulf")]
    [InlineData("Zacharias the Everliving")]
    public void TheRedThirst_IsNoFrenzy(string name)
    {
        var vampire = Entry(FactionKey.VampireCounts, name);

        Assert.Equal(vampire.PrimaryProfile.A, vampire.TotalAttacks(isCharging: false, combatRound: 1));
    }

    // THE RED THIRST: "On a 5+, the Vampire recovers a single Wound", in a round it slew a model, up to its starting value,
    // "excluding additional Wounds from mounts": a rider with one Wound on a mount with two has none of its own to recover.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheRedThirst_RecoversAWoundOnAFivePlus(bool mounted)
    {
        var vampire = !mounted ? Unit("The Red Thirst, Unbreakable", w: 2, i: 10)
            : new(TestHelpers.MakeUnit(name: "Lord", troopType: "Cavalry (Character)", w: 1, i: 10, unitSize: "1",
                specialRules: "The Red Thirst, Unbreakable", mount: "Steed",
                mountProfile: new ProfileEntry { Name = "Steed", M = 8, WS = 3, S = 3, T = 3, W = 2, I = 3 })) { ModelCount = 1, Frontage = 1 };
        vampire.Modifiers.Add(new UnitModifier { Label = "Custom", Source = "Manual", FixedToHit = 2, FixedToWound = 2 });
        var foes = Unit("Unbreakable, Ignores Armour Saves", models: 30);
        foes.Frontage = 1;

        // The vampire slays with 5/6 · 5/6, then one fighting and one supporting foe each wound with 1/2 · 1/2.
        double slays = 25 / 36.0;
        double fresh = 1, wounded = 0, dead = 0;
        for (int round = 0; round < 6; round++)
        {
            double none = 9 / 16.0, one = 6 / 16.0, two = 1 / 16.0, recovers = mounted ? 0 : slays / 3;
            double nowWounded = fresh * one + wounded * none;
            dead += fresh * two + wounded * (one + two);
            fresh = fresh * none + nowWounded * recovers;
            wounded = nowWounded * (1 - recovers);
        }

        var result = Engine.SimulateMultiRound(vampire, foes, new CombatContext(), 6, 60_000, seed: 5);
        Assert.Equal(dead * 100, result.OutcomePcts[CombatOutcome.AttackerWipedOut], 0.8);
    }

    // THE RED THIRST "does not work against Animated Constructs, Daemons, Forest Spirits or Vampires", by rule or troop type: nothing is rolled.
    [Theory]
    [InlineData("Undead", "Infantry")]
    [InlineData("Daemonic", "Infantry")]
    [InlineData("Forest Spirit", "Infantry")]
    [InlineData("Vampiric", "Infantry")]
    [InlineData(null, "Infantry (Vampire)")]
    [InlineData(null, "Infantry (Animated Construct)")]
    public void TheRedThirst_NeedsBlood(string? rules, string type) =>
        Assert.Equal(Fight(Unit("Unbreakable", w: 3, i: 10, a: 3), Unit(rules, models: 20, troopType: type)),
            Fight(Unit("The Red Thirst, Unbreakable", w: 3, i: 10, a: 3), Unit(rules, models: 20, troopType: type)));

    // THE RED THIRST: models "slain by a Vampire", not by the dragon it rides.
    [Fact]
    public void TheRedThirst_IsNotFedByTheMount()
    {
        static UnitConfiguration Rider(string rules, int a) => new(TestHelpers.MakeUnit(name: "Lord", troopType: "Monster (Character)", w: 3, i: 10, a: a,
            unitSize: "1", specialRules: rules, mount: "Dragon",
            mountProfile: new ProfileEntry { Name = "Dragon", M = 6, WS = 5, S = 5, T = 4, W = 5, I = 4, A = 4 })) { ModelCount = 1, Frontage = 1 };

        Assert.Equal(Fight(Rider("Unbreakable", a: 0), Unit(models: 30)), Fight(Rider("The Red Thirst, Unbreakable", a: 0), Unit(models: 30)));
        Assert.NotEqual(Fight(Rider("Unbreakable", a: 3), Unit(models: 30)), Fight(Rider("The Red Thirst, Unbreakable", a: 3), Unit(models: 30)));
    }

    // How a fight of up to six rounds goes, on one seed: any die more or less, or any Wound recovered, changes it.
    private static List<(double, double, double)> Fight(UnitConfiguration attacker, UnitConfiguration defender) =>
        Engine.SimulateMultiRound(attacker, defender, new CombatContext(), 6, 2000, seed: 11).RoundSummaries
            .Select(r => (r.PctStillFighting, r.AvgAttackerWounds, r.AvgDefenderWounds)).ToList();

    // THE RED THIRST: "up to their starting value (excluding additional Wounds from mounts)", and it brings no model back.
    [Fact]
    public void RecoverWound_HealsTheFrontModel_UpToTheRidersOwnWounds()
    {
        var state = new CombatUnitState(modelCount: 3, woundsPerModel: 6);
        state.ApplyCasualties(6 + 4);
        Assert.Equal((2, 2), (state.CurrentModelCount, state.WoundsOnPartialModel));

        state.RecoverWound(most: 3);
        Assert.Equal((2, 3), (state.CurrentModelCount, state.WoundsOnPartialModel));
        state.RecoverWound(most: 3);
        Assert.Equal((2, 3), (state.CurrentModelCount, state.WoundsOnPartialModel));

        state.ApplyCasualties(9);
        state.RecoverWound(most: 3);
        Assert.Equal(0, state.CurrentModelCount);
        // Zacharias' own Wounds, not his Zombie Dragon's.
        var zacharias = Entry(FactionKey.VampireCounts, "Zacharias the Everliving");
        Assert.Equal(zacharias.PrimaryProfile.W, zacharias.RiderWounds);
        Assert.True(zacharias.BestW > zacharias.RiderWounds);
    }

    // ─── Curse of the Necropolis ─────────────────────────────────

    // CURSE OF THE NECROPOLIS: "D6 Strength 5 hits (if the model was a Tomb King), D6 Strength 4 hits (… a Tomb Prince) or D3 Strength 3 Hits (… a Mummy)".
    [Theory]
    [InlineData("Tomb King", 5)]
    [InlineData("High Queen Khalida Neferher", 5)]
    [InlineData("Arkhan the Black", 5)]
    [InlineData("Tomb Prince", 4)]
    [InlineData("Prince Tutankhanut", 4)]
    [InlineData("Mummies", 3)]
    public void TheCurseOfTheNecropolis_StrikesBackForTheModelLost(string name, int strength)
    {
        var cursed = Entry(FactionKey.TombKings, name);
        // Two attacks that hit, wound and slay outright before it strikes; then the curse's three hits, each needing a 4+ at S against T.
        UnitConfiguration Slayers(int t) => new(TestHelpers.MakeUnit(i: 10, t: t, equipment: "Hand weapon, Heavy armour", specialRules: "Always Strikes First, Heroic Killing Blow"))
            { ModelCount = 20, Frontage = 1 };
        RoundResult Fight(int t, int face) => Round(Slayers(t), cursed, new ScriptedDice(face, 6, 6, 6, 6, 3));

        // At S against T: 4 wounds and 3 does not; "Any Wounds caused have the Ignores Armour Saves special rule".
        Assert.Equal((3, 0), (Fight(strength, 4).DefenderWoundsDealt, Fight(strength, 3).DefenderWoundsDealt));
        // Those Wounds count for the combat resolution.
        Assert.Equal(3, Fight(strength, 4).DefenderBreakdown.Wounds);
        // A Tomb King's dice are D6, a Mummy's D3.
        var sizes = new DiceSizes(6);
        Round(Slayers(4), cursed, sizes);
        Assert.Equal(name == "Mummies", sizes.Rolled.Contains(3));
    }

    // Every die shows one face; what die was asked for is kept.
    private sealed class DiceSizes(int face) : Random
    {
        public HashSet<int> Rolled { get; } = [];

        public override int Next(int minValue, int maxValue)
        {
            Rolled.Add(maxValue - 1);
            return Math.Min(face, maxValue - 1);
        }
    }

    // CURSE OF THE NECROPOLIS: attackers suffer no -1 To Hit.
    [Fact]
    public void TheCurseOfTheNecropolis_MakesNobodyHarderToHit()
    {
        var king = Entry(FactionKey.TombKings, "Tomb King");

        Assert.Equal(4, ToHit(Unit(ws: king.BestWS), king));
    }

    // CURSE OF THE NECROPOLIS: hits no one can parry or dodge; a Magical Ward, not lowered, and Regeneration save.
    [Theory]
    [InlineData("Magical Ward (5+)", 5, 0)]
    [InlineData("Magical Ward (5+)", 4, 3)]
    [InlineData("Magical Ward (5+), Regeneration (6+)", 4, 0)]
    [InlineData("Dodge (4+), Parry (4+)", 6, 3)]
    public void TheCurseOfTheNecropolis_IsSavedByWardAndRegenerationAlone(string rules, int saveRoll, int wounds)
    {
        var slayers = Unit($"Heroic Killing Blow, Immunity (Fear), {rules}", i: 10, models: 10);
        slayers.Frontage = 1;
        var cursed = Unit("Curse of the Necropolis");

        // Two attacks hit and wound, the curse rolls 3 hits, and each wound is followed by its save.
        Assert.Equal(wounds, Round(slayers, cursed, new ScriptedDice(1, 6, 6, 6, 6, 3, 6, saveRoll, 6, saveRoll, 6, saveRoll)).DefenderWoundsDealt);
    }

    // CURSE OF THE NECROPOLIS: for a model "removed from play", by Impact Hits too, whichever side charges. DEATHBLOW: only for one "killed by normal Close Combat Attacks".
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AModelLostToImpactHits_CursesTheCharger_ButMakesNoDeathblow(bool cursedIsAttacker)
    {
        var charger = Unit("Impact Hits (3)", a: 0, w: 20);
        var cursed = Unit("Curse of the Necropolis, Deathblow", a: 0, models: 5);

        // Every die its highest: three models lost, whose three D3 of hits all wound; a Deathblow each would make it 12.
        var round = cursedIsAttacker
            ? Round(cursed, charger, new DiceSizes(6), charge: ChargeState.DefenderCharged)
            : Round(charger, cursed, new DiceSizes(6), charge: ChargeState.AttackerCharged);
        Assert.Equal((3, 9), cursedIsAttacker
            ? (round.DefenderWoundsDealt, round.AttackerWoundsDealt)
            : (round.AttackerWoundsDealt, round.DefenderWoundsDealt));
    }

    // CURSE OF THE NECROPOLIS: a curse that slays a cursed enemy sets off that one's.
    [Fact]
    public void ACurseThatSlaysACursedEnemy_SetsOffTheirs()
    {
        var slayer = Unit("Curse of the Necropolis", i: 10, models: 2);
        slayer.Frontage = 1;
        var cursed = Unit("Curse of the Necropolis", a: 0, models: 5);

        // Two foes slain; their curses' 1 and 1 hits slay both slayers, whose 2 and 2 hits slay the last three.
        var round = Round(slayer, cursed, new ScriptedDice(6, 6, 6, 6, 6, 1, 1, 6, 6, 2, 2));
        Assert.Equal((5, 2, RoundWinner.Draw), (round.AttackerWoundsDealt, round.DefenderWoundsDealt, round.Winner));
    }

    // CURSE OF THE NECROPOLIS: also for a model "destroyed by the combat result … due to its Unstable rule", after the combat resolution is reckoned.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AModelCrumbledByUnstable_CursesTheWinner_OutsideTheCombatResolution(bool cursedIsAttacker)
    {
        var cursed = Unit("Curse of the Necropolis, Unstable", a: 0);
        var winner = Unit("Unbreakable", a: 0);
        winner.HasStandardBearer = true;

        var result = cursedIsAttacker
            ? Engine.SimulateMultiRound(cursed, winner, new CombatContext(), 6, 20_000, seed: 2)
            : Engine.SimulateMultiRound(winner, cursed, new CombatContext(), 6, 20_000, seed: 2);

        // Beaten by the standard's 1 it crumbles; of its D3 hits at S3 on T3 one wounds unless all fail: 1 - (1/2 + 1/4 + 1/8) / 3.
        Assert.Equal(100 * 17 / 24.0, result.OutcomePcts[CombatOutcome.BothWipedOut], 1.0);
        Assert.Equal(100 * 7 / 24.0, result.OutcomePcts[cursedIsAttacker ? CombatOutcome.AttackerWipedOut : CombatOutcome.DefenderWipedOut], 1.0);
        var first = result.RoundSummaries[0];
        Assert.Equal((0.0, 0.0, 1), (first.AvgAttackerWounds, first.AvgDefenderWounds, (int)(first.AvgAttackerCombatRes + first.AvgDefenderCombatRes)));
    }

    // ─── Hatreds, constructs and Alberic ─────────────────────────

    // ETERNAL HATRED: "the Hatred special rule in addition to Hatred (High Elves)": first round against anyone, every round against High Elves.
    [Theory]
    [InlineData("Black Guard of Naggarond")]
    [InlineData("Malekith")]
    [InlineData("Malus Darkblade")]
    [InlineData("Kouran Darkhand")]
    public void EternalHatred_IsHatredAndHatredOfHighElves(string name)
    {
        var elves = Entry(FactionKey.DarkElves, name);
        var (anyone, highElves) = (Entry(FactionKey.TheEmpire, "Greatswords", 5), Entry(FactionKey.HighElves, "Swordmasters of Hoeth", 5));

        Assert.Equal((true, false), (RerollsMisses(elves, anyone), RerollsMisses(elves, anyone, round: 2)));
        Assert.Equal((true, true), (RerollsMisses(elves, highElves), RerollsMisses(elves, highElves, round: 2)));
    }

    // MIXED UNIT: Leadership tests "are taken using the unit's highest Leadership value"; no other unit's second profile lends its own.
    [Theory]
    [InlineData(FactionKey.ChaosDwarfs, "Hellcannon", 9)]
    [InlineData(FactionKey.WarriorsOfChaos, "Hellcannon", 9)]
    [InlineData(FactionKey.DarkElves, "War Hydra", 8)]
    [InlineData(FactionKey.Skaven, "Skavenslaves", 4)]
    [InlineData(FactionKey.WoodElves, "Gruarth", 8)]             // his own, not his beasts' 5
    [InlineData(FactionKey.Beastmen, "Ramhorn", 6)]              // no Mixed Unit: not its crew's 7
    public void AMixedUnit_TestsOnItsHighestLeadership(FactionKey army, string name, int leadership) =>
        Assert.Equal(leadership, Entry(army, name).Leadership);

    // ANCESTRAL GRUDGE: "Hatred … against Orcs, Goblins and Skaven".
    [Fact]
    public void AncestralGrudge_NamesOrcsGoblinsAndSkaven()
    {
        Assert.Equal("Orcs, Goblins, Skaven", ParsedSpecialRules.Parse("Ancestral Grudge").HatredTarget);

        var dwarfs = Entry(FactionKey.Dwarfs, "Warriors");
        Assert.True(RerollsMisses(dwarfs, Entry(FactionKey.Skaven, "Clanrats", 5)));
        Assert.False(RerollsMisses(dwarfs, Entry(FactionKey.TheEmpire, "Greatswords", 5)));
    }

    // ANIMATED CONSTRUCT: Unbreakable, without Fear and not Unstable; UNDEAD is it with "Fear, and Unstable".
    [Theory]
    [InlineData("Animated Construct", BreakTestOutcome.Unbreakable, false)]
    [InlineData("Animated Construct, Unstable", BreakTestOutcome.UnstableWounds, false)]
    [InlineData("Undead", BreakTestOutcome.UnstableWounds, true)]
    public void AnAnimatedConstruct_IsUnbreakable(string rules, BreakTestOutcome outcome, bool fear)
    {
        var parsed = ParsedSpecialRules.Parse(rules);

        Assert.Equal((outcome, fear), (BreakTestResolver.Resolve(2, 7, parsed, 0, 0, new ScriptedDice(6)).Outcome, parsed.Fear));
        Assert.True(parsed.HasFearImmunity);
    }

    // VIRTUE OF DISCIPLINE: "Enemies can never claim the Outnumber bonus against the Knight", who still can against them.
    [Fact]
    public void Alberic_IsNeverOutnumbered()
    {
        var alberic = Entry(FactionKey.Bretonnia, "Alberic of Bordeleaux");
        int Bonus(UnitConfiguration unit) => Round(unit, Unit(a: 0, models: 20), new ScriptedDice(1)).DefenderBreakdown.OutnumberBonus;

        Assert.Equal((0, 1), (Bonus(alberic), Bonus(Unit())));

        alberic.ModelCount = alberic.Frontage = 10;
        Assert.Equal(1, Round(alberic, Unit(a: 0), new ScriptedDice(1)).AttackerBreakdown.OutnumberBonus);
    }

    // ─── Two sources in one unit's own rules ─────────────────────

    // "Two or more different sources (such as a combination of different special rules …)": the roster entries whose own rules make two of one.
    [Fact]
    public async Task TheEntriesWithTwoSources_AreThese()
    {
        var foes = new List<UnitConfiguration>();
        foreach (var faction in Repo.AllFactions)
            foreach (var unit in await Repo.GetUnitsAsync(faction))
                foes.Add(new UnitConfiguration(unit));

        IEnumerable<string> Doubled(ParsedSpecialRules rules)
        {
            if (rules.SecondFrenzy) yield return "Frenzy";
            if (rules.SecondPoisonedAttacks) yield return "Poisoned Attacks";
            if (rules.SecondKillingBlow || rules.SecondHeroicKillingBlow) yield return "Killing Blow";
            // Two Hatreds are two sources only against one foe, which both must name.
            if (rules.OtherHatredTargets.Count > 0
                && foes.Any(foe => FactionRaces.HatredSources(rules, foe.ResolvedUnit.Faction.ToJsonKey(), foe) > 1)) yield return "Hatred";
        }

        var found = foes.SelectMany(unit => Doubled(unit.FighterRules).Select(rule => $"{unit.ResolvedUnit.Name}: {rule}")
            .Concat(Doubled(unit.MountSpecialRules).Select(rule => $"{unit.ResolvedUnit.Name}'s {unit.MountProfile!.Name}: {rule}")));

        Assert.Equal(
        [
            "Black Guard of Naggarond: Hatred",
            "Karanak: Hatred",
            "Kouran Darkhand: Hatred",
            "Longbeards: Hatred",
            "Malekith: Hatred",
            "Malus Darkblade: Hatred",
            "Pusgoyle Blightlords's Rot Fly of Nurgle: Poisoned Attacks",
            "Rot Fly of Nurgle: Poisoned Attacks",
            "Skarbrand: Hatred",
        ], found.Order(StringComparer.Ordinal));
    }

    // "Two or more different sources": differently named rules, whatever their order; one rule written twice is one source.
    [Theory]
    [InlineData("Mark of Khorne, Frenzy", "Frenzy, Mark of Khorne", true, false, false)]
    [InlineData("Daemon of Nurgle, Poisoned Attacks", "Poisoned Attacks, Daemon of Nurgle", false, true, false)]
    [InlineData("Ancestral Grudge, Hatred", "Hatred, Ancestral Grudge", false, false, true)]
    [InlineData("Mark of Khorne, Mark of Khorne", "Frenzy, Frenzy", false, false, false)]
    [InlineData("Daemon of Nurgle, Daemon of Nurgle", "Poisoned Attacks, Poisoned Attacks", false, false, false)]
    [InlineData("Hatred, Hatred (Skaven)", "Hatred (Skaven), Hatred", false, false, false)]
    public void DifferentlyNamedRules_AreDifferentSources_InAnyOrder(string rules, string reversed, bool frenzy, bool poison, bool hatredOfSkaven)
    {
        foreach (var list in new[] { rules, reversed })
        {
            var parsed = ParsedSpecialRules.Parse(list);
            Assert.Equal((frenzy, poison), (parsed.SecondFrenzy, parsed.SecondPoisonedAttacks));
            Assert.Equal(hatredOfSkaven, FactionRaces.HatredSources(parsed, "skaven") > 1);
        }
    }

    // HATRED: "Daemon of Khorne, Hatred" is against everyone, and from two sources only against Daemons of Slaanesh.
    [Fact]
    public void SkarbrandsTwoHatreds_KeepTheirOwnTargets()
    {
        var skarbrand = Entry(FactionKey.DaemonsOfChaos, "Skarbrand");
        var (anyone, rival) = (Entry(FactionKey.TheEmpire, "Greatswords", 5), Entry(FactionKey.DaemonsOfChaos, "Daemonettes", 5));

        Assert.Equal((true, false), (RerollsMisses(skarbrand, anyone), RerollsMisses(skarbrand, anyone, round: 2)));
        Assert.Equal((true, true), (RerollsMisses(skarbrand, rival), RerollsMisses(skarbrand, rival, round: 2)));
    }

    // POISONED ATTACKS from two sources "may also re-roll failed To Wound rolls": the Pusgoyle Blightlords' Rot Fly, not its rider.
    [Fact]
    public void ThePusgoylesRotFly_PoisonsFromTwoSources()
    {
        var riders = Entry(FactionKey.WarriorsOfChaos, "Pusgoyle Blightlords");
        int WoundsAfterOneMiss(bool mount)
        {
            int attacks = Attacks(riders, mount);
            return Strike(riders, Unit(models: 20, equipment: null), new ScriptedDice(6, [.. Sixes(attacks), 1]), mount: mount).TotalWoundsInflicted;
        }

        Assert.Equal((riders.MountAttacks(), Attacks(riders) - 1), (WoundsAfterOneMiss(mount: true), WoundsAfterOneMiss(mount: false)));
    }

    // ─── Whom a Hatred names ─────────────────────────────────────

    // HATRED: "the type of foe will be expressed in the special rule": a troop type, Wizards or a God's Daemons as well as an army.
    [Theory]
    [InlineData("Markus Wulfhart", FactionKey.OrcsAndGoblins, "Giant", true)]                  // Hatred (Monstrous Creatures, Monsters)
    [InlineData("Markus Wulfhart", FactionKey.Beastmen, "Manticore", true)]
    [InlineData("Markus Wulfhart", FactionKey.OrcsAndGoblins, "Orc Boyz", false)]
    [InlineData("Witch Hunter General", FactionKey.TheEmpire, "Battle Wizard", true)]          // Hatred (Chaos, Undead, Wizards)
    [InlineData("Witch Hunter General", FactionKey.DaemonsOfChaos, "Pink Horrors", true)]
    [InlineData("Witch Hunter General", FactionKey.DaemonsOfChaos, "Bloodletters", true)]      // no Wizards: Chaos
    [InlineData("Witch Hunter General", FactionKey.TheEmpire, "Greatswords", false)]
    [InlineData("Witch Hunter General", FactionKey.Skaven, "Warlock Engineer", false)]
    [InlineData("Witch Hunter General", FactionKey.VampireCounts, "Zombies", true)]
    public void AHatred_NamesAKindOfUnit(string name, FactionKey army, string foe, bool hated)
    {
        var hunter = Entry(FactionKey.TheEmpire, name);
        var enemy = Entry(army, foe);

        Assert.Equal(hated, RerollsMisses(hunter, enemy));
        Assert.Equal(hated ? RerollKind.Failures : RerollKind.None, Band(hunter, enemy).ToHitReroll);
    }

    // HATRED (WIZARDS): the entries whose magic line leaves them no Wizard, until they buy a level or because it is another model's.
    [Fact]
    public async Task TheEntriesWithAMagicLineThatAreNoWizards_AreThese()
    {
        var found = new List<string>();
        foreach (var faction in Repo.AllFactions)
            foreach (var unit in await Repo.GetUnitsAsync(faction))
                if (unit.RawEntry.Magic != null && !new UnitConfiguration(unit).IsWizard)
                    found.Add(unit.Name);

        Assert.Equal(
        [
            "Branchwraith", "Count", "Courtesan", "Daemon Prince", "Daemon Prince", "Daemonsmith", "Exalted Daemon", "Ghoul King",
            "Ghoul Prince", "Kastellan", "Lady", "Lord", "Poxbringer", "Scion", "Shadowdancer", "The Maggoth Lords", "Viceleader", "Warlock Engineer",
        ], found.Order(StringComparer.Ordinal));
    }

    // ─── The whole roster, and saved lists ───────────────────────

    // Every WAR entry fights one round and several, and leaves nothing of the fight on either unit.
    [Fact]
    public async Task EveryEntry_Fights_AndLeavesNoStateBehind()
    {
        foreach (var faction in Repo.AllFactions)
            foreach (var unit in await Repo.GetUnitsAsync(faction))
            {
                var fighter = new UnitConfiguration(unit);
                if (!fighter.TroopType.IsCharacter) fighter.ModelCount = Math.Max(fighter.ModelCount, 6);
                var plain = Unit(models: 10);
                var (models, attacks, mounts) = (fighter.ModelCount, Attacks(fighter), fighter.MountAttacks());
                var context = new CombatContext { Charge = ChargeState.AttackerCharged, AttackerFactionKey = faction.ToJsonKey(), DefenderFactionKey = "the-empire" };

                Assert.Equal(30, Engine.Simulate(fighter, plain, context, 30, seed: 1).Iterations);
                Assert.Equal(100, Engine.SimulateMultiRound(fighter, plain, context, 4, 30, seed: 2).OutcomePcts.Values.Sum(), 0.5);
                Assert.Equal(100, Engine.SimulateMultiRound(plain, fighter, new CombatContext(), 4, 30, seed: 3).OutcomePcts.Values.Sum(), 0.5);
                Assert.NotEmpty(Band(fighter, plain).FightSummary(Band(plain, fighter)));

                Assert.False(fighter.FrenzyLost || plain.FrenzyLost, unit.Name);
                Assert.Equal((models, attacks, mounts, 10), (fighter.ModelCount, Attacks(fighter), fighter.MountAttacks(), plain.ModelCount));
            }
    }

    private static readonly JsonSerializerOptions Saved = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    // A saved modifier keeps its members: what the faction rules are read into is not among them, and one saved with the old Eternal Hatred still loads.
    [Fact]
    public void ASavedModifier_GainsNoMembers_AndAnOldOneLoads()
    {
        var everything = ParsedSpecialRules.Parse("Daemon of Slaanesh, Daemonic Instability, The Red Thirst, Curse of the Necropolis, "
            + "Mark of Slaanesh, Virtue of Discipline, Undead, Ensorcelled Weapons, Mixed Unit");
        using var saved = JsonDocument.Parse(JsonSerializer.Serialize(everything, Saved));
        using var plain = JsonDocument.Parse(JsonSerializer.Serialize(new ParsedSpecialRules(), Saved));
        var added = saved.RootElement.EnumerateObject().Select(p => p.Name).Except(plain.RootElement.EnumerateObject().Select(p => p.Name));

        // Only what a set value adds, as before: a null is not written.
        Assert.Equal(["armourPiercing", "hatredTarget", "wardSave"], added.Order());
        Assert.DoesNotContain(plain.RootElement.EnumerateObject(), p => p.Name is "daemonic" or "alignment" or "daemonicInstability"
            or "attackPerUnsavedWound" or "animatedConstruct" or "redThirst" or "curseOfTheNecropolis" or "markOfSlaanesh" or "virtueOfDiscipline"
            or "ensorcelledWeapons" or "mixedUnit");

        var old = JsonSerializer.Deserialize<UnitModifier>(
            """{"label":"Custom","source":"Manual","ruleOverrides":{"hatred":true,"eternalHatred":true,"minus1ToBeHit":true,"allRuleNames":[]}}""", Saved)!;
        Assert.True(old.RuleOverrides is { Hatred: true, HatredTarget: null, Minus1ToBeHit: true });
    }
}
