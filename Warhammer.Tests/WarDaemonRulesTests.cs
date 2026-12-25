using Warhammer.Calculator;
using Warhammer.Calculator.Models;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;

namespace Warhammer.Tests;

/// <summary>DAEMONIC, its four alignments and Daemonic Instability, by the WAR rule each test names, on roster entries.</summary>
public class WarDaemonRulesTests : WarFightTestBase
{
    // ─── Daemonic, army by army ──────────────────────────────────

    // DAEMONIC: Magical Attacks and a Magical Ward (5+) everywhere; Fear for the Daemons and Warriors of Chaos; Unbreakable with the Instability test for all but the Warriors.
    [Theory]
    [InlineData(FactionKey.DaemonsOfChaos, "Bloodletters", true, true, 5)]
    [InlineData(FactionKey.DaemonsOfChaos, "Pink Horrors", true, true, 4)]     // 5+ and Tzeentch's 6+
    [InlineData(FactionKey.DaemonsOfChaos, "Soul Grinder", true, true, 5)]     // plain Daemonic
    [InlineData(FactionKey.ChaosDwarfs, "K'daai Fireborn", false, true, 5)]
    [InlineData(FactionKey.Skaven, "Verminlord", false, true, 5)]
    [InlineData(FactionKey.Skaven, "Skreech Verminking", false, true, 5)]      // "(see Verminlords)"
    [InlineData(FactionKey.WarriorsOfChaos, "Juggernaut of Khorne", true, false, 5)]
    [InlineData(FactionKey.WarriorsOfChaos, "Daemon Prince", true, true, 5)]   // Daemonic Instability by his own rule
    [InlineData(FactionKey.WarriorsOfChaos, "Gelgus Pust", true, true, 5)]     // "(see Daemon Prince)"
    public void Daemonic_DiffersByArmy(FactionKey army, string name, bool fear, bool instability, int ward)
    {
        var rules = Entry(army, name).SpecialRules;

        Assert.True(rules.HasMagicalAttacks);
        Assert.Equal(ward, rules.MagicalWard);
        Assert.Equal(fear, rules.Fear);
        // Lost by 1 at Ld 7 and a roll of 12: 6 points failed by.
        var test = BreakTestResolver.Resolve(1, leadership: 7, rules, 0, 0, new ScriptedDice(6));
        Assert.Equal(instability ? (BreakTestOutcome.UnstableWounds, 6) : (BreakTestOutcome.Failed, 0), (test.Outcome, test.UnstableWoundsDealt));
    }

    // DAEMONIC INSTABILITY: "works like a normal Break test, except that for every point they fail the test by, the unit suffers one additional Wound".
    [Theory]
    [InlineData("", 3, 0, 8, 6, 6)]                       // 12 against 7 - 3
    [InlineData("", 3, 0, 0, 2, 2)]                       // passed exactly
    [InlineData("", 3, 1, 5, 6, 6)]                       // Steadfast: "tested on unmodified Leadership"
    [InlineData("Stubborn", 3, 0, 5, 6, 6)]
    [InlineData("Unstable", 3, 0, 0, 2, 2)]               // "replaces Unstable where applicable"
    [InlineData("Cold-blooded", 3, 0, 3, 6, 6, 1)]        // three dice, the highest dropped: 7 against 4
    [InlineData("", 10, 0, 7, 3, 4)]                      // 7 against 0: characteristics "cannot go below 0"
    public void DaemonicInstability_CostsAWoundForEveryPointFailedBy(string also, int lostBy, int ranksAhead, int wounds, params int[] dice)
    {
        var rules = Entry(FactionKey.DaemonsOfChaos, "Bloodletters").SpecialRules.Merge(ParsedSpecialRules.Parse(also));

        var test = BreakTestResolver.Resolve(lostBy, leadership: 7, rules, ranksAhead, 0, new ScriptedDice(1, dice));

        Assert.Equal(wounds, test.UnstableWoundsDealt);
        Assert.Equal(wounds > 0 ? BreakTestOutcome.UnstableWounds : BreakTestOutcome.Passed, test.Outcome);
    }

    // DAEMONIC INSTABILITY: beaten Daemons crumble, they never flee.
    [Fact]
    public void BeatenDaemons_CrumbleAndNeverFlee()
    {
        var daemons = Entry(FactionKey.DaemonsOfChaos, "Bloodletters", 5);
        var result = Engine.SimulateMultiRound(daemons, Unit(ws: 6, s: 5, t: 5, a: 3, i: 8, models: 20), new CombatContext(), maxRounds: 6, iterations: 2000, seed: 1);

        Assert.True(result.OutcomePcts[CombatOutcome.AttackerWipedOut] > 90);
        Assert.False(result.OutcomePcts.ContainsKey(CombatOutcome.AttackerBrokeCaught) || result.OutcomePcts.ContainsKey(CombatOutcome.AttackerBrokeEscaped));
    }

    // ─── Alignments ──────────────────────────────────────────────

    // Daemonic Alignment: "In addition to the rules above", so an alignment is Daemonic, once when both are listed.
    [Theory]
    [InlineData("Daemon of Khorne", 5)]
    [InlineData("Daemonic, Daemon of Khorne", 5)]
    [InlineData("Daemon of Tzeentch", 4)]
    [InlineData("Daemonic, Daemon of Tzeentch", 4)]
    [InlineData("Daemon of Tzeentch, Daemonic", 4)]
    [InlineData("Magical Ward (6+), Daemon of Nurgle", 4)]
    [InlineData("Daemon of Nurgle, Magical Ward (6+)", 4)]
    public void AnAlignment_IsDaemonic_AndItsWardsCombine(string rules, int ward)
    {
        var parsed = ParsedSpecialRules.Parse(rules);

        Assert.Equal((ward, true), (parsed.MagicalWard, parsed.HasMagicalAttacks));
    }

    // MIGHTY BLOW and ARMOUR PIERCING: "cumulative with other sources", whatever the order of the list.
    [Theory]
    [InlineData("Mighty Blow (1), Daemon of Khorne", 2, null)]
    [InlineData("Daemon of Khorne, Mighty Blow (1)", 2, null)]
    [InlineData("Armour Piercing (1), Daemon of Slaanesh", null, 2)]
    [InlineData("Daemon of Slaanesh, Armour Piercing (1)", null, 2)]
    [InlineData("Daemon of Slaanesh, Daemon of Slaanesh", null, 1)]
    public void AnAlignmentsBonus_AddsToTheEntrysOwn(string rules, int? mightyBlow, int? armourPiercing)
    {
        var parsed = ParsedSpecialRules.Parse(rules);

        Assert.Equal((mightyBlow, armourPiercing), (parsed.MightyBlow, parsed.ArmourPiercing));
        Assert.False(parsed.AlwaysStrikesFirst);
    }

    // Daemonic Alignment: each hates the Daemons of its rival God, in either army, and nobody else.
    [Theory]
    [InlineData("Bloodletters", FactionKey.DaemonsOfChaos, "Daemonettes", true)]
    [InlineData("Bloodletters", FactionKey.WarriorsOfChaos, "Steed of Slaanesh", true)]
    [InlineData("Bloodletters", FactionKey.WarriorsOfChaos, "Hellstriders", false)]  // only their steeds are Daemons
    [InlineData("Bloodletters", FactionKey.DaemonsOfChaos, "Plaguebearers", false)]
    [InlineData("Bloodletters", FactionKey.TheEmpire, "Greatswords", false)]
    [InlineData("Plaguebearers", FactionKey.DaemonsOfChaos, "Pink Horrors", true)]
    [InlineData("Plaguebearers", FactionKey.DaemonsOfChaos, "Bloodletters", false)]
    [InlineData("Daemonettes", FactionKey.DaemonsOfChaos, "Bloodletters", true)]
    [InlineData("Daemonettes", FactionKey.DaemonsOfChaos, "Pink Horrors", false)]
    [InlineData("Pink Horrors", FactionKey.DaemonsOfChaos, "Plaguebearers", true)]
    [InlineData("Pink Horrors", FactionKey.DaemonsOfChaos, "Daemonettes", false)]
    public void AnAlignment_HatesItsRivalsDaemons(string name, FactionKey army, string foe, bool hated)
    {
        var daemons = Entry(FactionKey.DaemonsOfChaos, name, 5);
        var enemy = Entry(army, foe, 5);

        Assert.Equal(hated, RerollsMisses(daemons, enemy));
        Assert.False(RerollsMisses(daemons, enemy, round: 2));
        Assert.Equal(hated ? RerollKind.Failures : RerollKind.None, Band(daemons, enemy).ToHitReroll);
    }

    // Daemon of Khorne: Mighty Blow (1), "including any mount they have", and once where the crew fights in the chariot's place.
    [Theory]
    [InlineData("Bloodletters", false)]
    [InlineData("Bloodcrushers", false)]
    [InlineData("Bloodcrushers", true)]
    [InlineData("Skull Cannon", false)]
    [InlineData("Skull Cannon", true)]     // the crew beside the cannon's own attacks
    [InlineData("Blood Chariot", false)]   // the crew in the body's place
    public void DaemonOfKhorne_StrikesOneStrongerInTheFirstRound(string name, bool mount)
    {
        var daemons = Entry(FactionKey.DaemonsOfChaos, name);
        int printed = (mount ? daemons.MountProfile : daemons.FighterProfile)!.S!.Value;
        var enemy = Unit(t: printed);

        Assert.Equal((3, 4), (ToWound(daemons, enemy, mount), ToWound(daemons, enemy, mount, round: 2)));
        // Hatred is not from two sources either: the second round against its foe re-rolls nothing.
        var foe = Entry(FactionKey.DaemonsOfChaos, "Daemonettes", 5);
        Assert.True(RerollsMisses(daemons, foe, mount: mount));
        Assert.False(RerollsMisses(daemons, foe, round: 2, mount: mount));
    }

    // Daemon of Khorne: the body's impact hits have its Mighty Blow too, S6 for a Blood Chariot's S5 in the first round.
    [Fact]
    public void DaemonOfKhorne_ArmsTheChariotsImpactHits()
    {
        var chariot = Entry(FactionKey.DaemonsOfChaos, "Blood Chariot");
        var target = Unit(t: chariot.BodyStrength, models: 20);
        int Wounds(int round) => new AttackResolver(Repo).ResolveImpactHits(chariot, target,
            new CombatContext { Charge = ChargeState.AttackerCharged, CombatRound = round }, new ScriptedDice(3), targetBaseArmour: 0);

        Assert.Equal((3, 0), (Wounds(1), Wounds(2)));
    }

    // Daemon of Nurgle: Poisoned Attacks, rider and mount.
    [Theory]
    [InlineData("Plaguebearers", false)]
    [InlineData("Plague Drones", false)]
    [InlineData("Plague Drones", true)]
    [InlineData("Pox Riders", true)]
    public void DaemonOfNurgle_Poisons(string name, bool mount)
    {
        var daemons = Entry(FactionKey.DaemonsOfChaos, name);
        int printed = (mount ? daemons.MountProfile : daemons.FighterProfile)!.S!.Value;

        Assert.Equal(3, ToWound(daemons, Unit(t: printed), mount));
        Assert.Equal(4, ToWound(daemons, Unit("Immunity (Poisoned Attacks)", t: printed), mount));
    }

    // Daemon of Nurgle: "Enemy models in base contact suffer -1 to their Weapon Skill", striking and struck, mounts and a mount's own alignment included.
    [Theory]
    [InlineData(FactionKey.DaemonsOfChaos, "Plaguebearers")]
    [InlineData(FactionKey.DaemonsOfChaos, "Plague Drones")]
    [InlineData(FactionKey.WarriorsOfChaos, "Pusgoyle Blightlords")]   // "Daemon of Nurgle (Rot Fly only)"
    public void DaemonOfNurgle_LowersTheEnemysWeaponSkill(FactionKey army, string name)
    {
        var daemons = Entry(army, name);
        int ws = daemons.BestWS;

        // One better than theirs would hit on 3+; one lower, it is their equal, as an equal enemy is one below the striker.
        Assert.Equal(4, ToHit(Unit(ws: ws + 1), daemons));
        Assert.Equal(4, Band(Unit(ws: ws + 1), daemons).ToHitNeeded);
        int rider = daemons.FighterProfile.WS!.Value;
        Assert.Equal(3, ToHit(daemons, Unit(ws: rider)));
        Assert.Equal(3, Band(daemons, Unit(ws: rider)).ToHitNeeded);
        if (daemons.HasMount)
            Assert.Equal(3, ToHit(daemons, Unit(ws: daemons.MountProfile!.WS!.Value), mount: true));

        var cavalry = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Cavalry", mount: "Horse",
            mountProfile: new ProfileEntry { Name = "Horse", WS = ws + 1, S = 3, I = 3, A = 1 })) { ModelCount = 1, Frontage = 1 };
        Assert.Equal(4, ToHit(cavalry, daemons, mount: true));
    }

    // Daemon of Slaanesh: "For every close combat Attack that causes an unsaved Wound, the model may make an additional Attack", which "cannot generate further attacks".
    [Theory]
    [InlineData(FactionKey.DaemonsOfChaos, "Daemonettes", false, true)]
    [InlineData(FactionKey.DaemonsOfChaos, "Seekers", false, true)]
    [InlineData(FactionKey.DaemonsOfChaos, "Seekers", true, true)]
    [InlineData(FactionKey.DaemonsOfChaos, "Seeker Chariot", false, true)]
    [InlineData(FactionKey.WarriorsOfChaos, "Hellstriders", false, false)]  // "Daemon of Slaanesh (Steed of Slaanesh only)"
    [InlineData(FactionKey.WarriorsOfChaos, "Hellstriders", true, true)]
    public void DaemonOfSlaanesh_StrikesAgainForEveryUnsavedWound(FactionKey army, string name, bool mount, bool strikesAgain)
    {
        var daemons = Entry(army, name, 5);
        int attacks = Attacks(daemons, mount);
        var target = Unit(w: 3, models: 50, equipment: null);

        Assert.Equal(strikesAgain ? 2 * attacks : attacks, Strike(daemons, target, new ScriptedDice(6), mount: mount).TotalHits);
        // Saved wounds make none: every die a 6 also saves on a ward.
        Assert.Equal(attacks, Strike(daemons, Unit("Magical Ward (5+)", models: 50), new ScriptedDice(6), mount: mount).TotalHits);
    }

    // Daemon of Slaanesh: an Attack that caused several Wounds by MULTIPLE WOUNDS is still one Attack that did; and its additional Attacks hit, wound and are saved like it.
    [Fact]
    public void DaemonOfSlaanesh_CountsEachAttackOnce_AndRollsAlike()
    {
        var daemons = Entry(FactionKey.DaemonsOfChaos, "Daemonettes", 5);
        daemons.Modifiers.Add(new UnitModifier { Label = "Custom", Source = "Manual", RuleOverrides = new ParsedSpecialRules { MultipleWounds = 3 } });
        var target = Unit(ws: 4, w: 3, t: 3, models: 200, equipment: null);

        var struck = Strike(daemons, target, new ScriptedDice(6));
        Assert.Equal((2 * Attacks(daemons), 2 * Attacks(daemons) * 3), (struck.TotalHits, struck.UnsavedWounds));

        // WS5 on WS4 hits on 3+, S3 on T3 wounds on 4+: p unsaved each, so p + p² Wounds of 3 an attack.
        double p = 4 / 6.0 * (3 / 6.0);
        long wounds = 0;
        for (int seed = 0; seed < 20_000; seed++)
            wounds += Strike(daemons, target, new Random(seed)).UnsavedWounds;
        Assert.Equal(p + p * p, wounds / 3.0 / 20_000 / Attacks(daemons), 0.005);
    }

    // Daemon of Slaanesh: only "close combat" Attacks, so an Exalted Seeker Chariot's impact hits make no more.
    [Fact]
    public void DaemonOfSlaanesh_ImpactHitsMakeNoAdditionalAttacks()
    {
        var chariot = Entry(FactionKey.DaemonsOfChaos, "Exalted Seeker Chariot");

        Assert.Equal(18, new AttackResolver(Repo).ResolveImpactHits(chariot, Unit(models: 50),
            new CombatContext { Charge = ChargeState.AttackerCharged, CombatRound = 1 }, new ScriptedDice(6), targetBaseArmour: 0));
    }

    // ─── A mount's own Daemonic ──────────────────────────────────

    // CAVALRY: "If either the rider or the mount has one of the following special rules, then the whole model has it" lists Fear, not wards.
    [Theory]
    [InlineData("Varanguard")]              // "Daemonic (Daemonic Steed)", without "only"
    [InlineData("Hellstriders")]
    [InlineData("Skullcrushers")]
    [InlineData("Pusgoyle Blightlords")]
    [InlineData("Slickblade Seekers")]
    [InlineData("Fatemasters")]
    public void AMountsDaemonic_GivesTheModelFear_NotItsMagicalAttacks(string name)
    {
        var riders = Entry(FactionKey.WarriorsOfChaos, name);

        Assert.True(riders.SpecialRules.Fear);
        Assert.False(riders.SpecialRules.HasMagicalAttacks);
        Assert.True(riders.MountSpecialRules.HasMagicalAttacks);
        // WARRIORS OF CHAOS: neither Unbreakable nor the Instability test.
        Assert.Equal(BreakTestOutcome.Failed, BreakTestResolver.Resolve(1, 7, riders.SpecialRules, 0, 0, new ScriptedDice(6)).Outcome);
    }

    // CAVALRY: "If the rider and the mount both have armour saves or invulnerable saves these may be combined as normal": with a save
    // of the rider's own, from its rules, an item or a modifier, never better than 4+ by combining; a mount's alone saves nobody.
    [Theory]
    [InlineData("Fatemasters", null, 4)]                      // the Mark of Tzeentch's 6+, the Disc's 5+ and 6+
    [InlineData("Varanguard", null, 7)]
    [InlineData("Skullcrushers", null, 7)]
    [InlineData("Hellstriders", null, 7)]
    [InlineData("Pusgoyle Blightlords", null, 7)]
    [InlineData("Slickblade Seekers", null, 7)]
    [InlineData("Varanguard", "Magical Ward (6+)", 4)]
    [InlineData("Hellstriders", "Regeneration (6+)", 4)]
    [InlineData("Skullcrushers", "Magical Ward (3+)", 3)]     // a single better save stands
    public void AMountsWard_CombinesWithASaveOfTheRiders(string name, string? granted, int save)
    {
        var item = Entry(FactionKey.WarriorsOfChaos, name);
        var modifier = Entry(FactionKey.WarriorsOfChaos, name);
        if (granted is not null)
        {
            var grant = new UnitModifier { Label = "Custom", Source = "Manual", RuleOverrides = ParsedSpecialRules.Parse(granted) };
            item.SelectedMagicItems.Add(new SelectedMagicItem { Name = "Item", Category = MagicItemCategories.Talisman, PointsCost = 10, Modifier = grant });
            modifier.Modifiers.Add(grant);
        }

        // No armour save is left, and no attack is magical.
        var foe = Unit("Ignores Armour Saves");
        Assert.Equal((save, save), (SaveOf(item, foe), SaveOf(modifier, foe)));
        Assert.Equal((save, save), (Band(item, foe).WardSave, Band(modifier, foe).WardSave));
    }

    // DAEMONIC "(including mounts)": a ward that rider and mount share by one rule of the unit's counts once.
    [Theory]
    [InlineData("Bloodcrushers")]
    [InlineData("Seekers")]
    [InlineData("Blood Throne")]
    public void AWardSharedWithTheMount_CountsOnce(string name)
    {
        var daemons = Entry(FactionKey.DaemonsOfChaos, name);
        var foe = Unit("Ignores Armour Saves");

        Assert.True(daemons.MountSpecialRules.HasMagicalAttacks);
        Assert.Equal((5, 5), (SaveOf(daemons, foe), Band(daemons, foe).WardSave));
    }

    // ENSORCELLED WEAPONS: "gain the Armour Piercing (1) and Magical Attacks special rules when using hand weapons", the riders' alone.
    [Theory]
    [InlineData("handWeapon", true)]
    [InlineData("two_additionalHandWeapons", true)]
    [InlineData("lightLance", false)]
    public void EnsorcelledWeapons_AreHandWeapons(string weapon, bool armed)
    {
        var varanguard = Entry(FactionKey.WarriorsOfChaos, "Varanguard");
        varanguard.SelectedWeaponKey = weapon;
        var warded = Unit("Magical Ward (5+)", t: 1);
        var armoured = Unit("Natural Armour (2+)", t: 1);
        int throughArmour = 2 - Repo.GetArmourSaveModifier(varanguard.PrimaryProfile.S!.Value) + (armed ? 1 : 0);

        // Magical Attacks make the ward one worse; the steed's are magical as Daemonic, and pierce nothing.
        Assert.Equal((armed ? 6 : 5, throughArmour), (SaveOf(warded, varanguard), SaveOf(armoured, varanguard)));
        Assert.Equal((armed ? 6 : 5, throughArmour), (Band(warded, varanguard).WardSave, Band(armoured, varanguard).ArmourSave));
        Assert.Equal((6, 2 - Repo.GetArmourSaveModifier(varanguard.MountProfile!.S!.Value)),
            (SaveOf(warded, varanguard, mount: true), SaveOf(armoured, varanguard, mount: true)));
    }

    // "(Daemonic Steed)" names the mount by its profile: no other entry's bracket names one of its own without "only".
    [Fact]
    public async Task OnlyTheVaranguard_ScopeARuleWithoutOnly()
    {
        var found = new List<string>();
        foreach (var faction in Repo.AllFactions)
            foreach (var unit in await Repo.GetUnitsAsync(faction))
            {
                var names = unit.RawEntry.Profiles.Select(p => p.Name).ToList();
                int Scoped(IReadOnlyList<string>? profiles) => ParsedSpecialRules.ParseScoped(unit.RawEntry.SpecialRules, profiles).Scoped.Count;
                if (Scoped(names) != Scoped(null)) found.Add(unit.Name);
            }

        Assert.Equal(["Varanguard"], found);
    }

    // CAVALRY: an alignment scoped to the mount arms the mount alone.
    [Fact]
    public void AMountsAlignment_ArmsTheMountsAttacksAlone()
    {
        var crushers = Entry(FactionKey.WarriorsOfChaos, "Skullcrushers");
        int horse = crushers.MountProfile!.S!.Value, rider = crushers.PrimaryProfile.S!.Value;
        var foe = Entry(FactionKey.DaemonsOfChaos, "Daemonettes", 5);

        Assert.Equal((3, 4), (ToWound(crushers, Unit(t: horse), mount: true), ToWound(crushers, Unit(t: horse), mount: true, round: 2)));
        Assert.Equal(4, ToWound(crushers, Unit(t: rider)));
        Assert.Equal((true, false), (RerollsMisses(crushers, foe, mount: true), RerollsMisses(crushers, foe)));
    }

    // DAEMONIC in the Daemons of Chaos' army: "(including mounts)", which the other armies' does not say.
    [Theory]
    [InlineData(FactionKey.DaemonsOfChaos, true)]
    [InlineData(FactionKey.WarriorsOfChaos, false)]
    public void PlainDaemonic_ReachesTheMountOnlyInTheDaemonsArmy(FactionKey army, bool mountToo)
    {
        var unit = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Cavalry", specialRules: "Daemonic", mount: "Beast",
            mountProfile: new ProfileEntry { Name = "Beast", WS = 3, S = 3, I = 3, A = 1 }, faction: army));

        Assert.Equal(mountToo, unit.MountSpecialRules.HasMagicalAttacks);
    }
}
