using Warhammer.Calculator.Models;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;

namespace Warhammer.Tests;

/// <summary>DEATHBLOW, RANDOM ATTACKS and a mount's own FRENZY, by the WAR rule each test names.</summary>
public class WarDeathblowAndAttacksTests : WarFightTestBase
{
    // ─── Deathblow ───────────────────────────────────────────────

    // One model of I1 is slain by one of I9 and strikes back: the killer's hit and wound, then the blow's dice.
    private static RoundResult Deathblow(string rules, string equipment, UnitConfiguration target, int fallback, params int[] blow)
    {
        target.Modifiers.Add(new UnitModifier { Label = "Custom", Source = "Manual", FixedToHit = 2, FixedToWound = 2 });
        return Round(target, Unit($"Deathblow, {rules}", i: 1, equipment: equipment), new ScriptedDice(fallback, [6, 6, .. blow]));
    }

    private static UnitConfiguration Target(string? rules = null, int t = 3, int w = 3, string? equipment = null) =>
        Unit(rules, t: t, w: w, i: 9, equipment: equipment);

    // DEATHBLOW: "a single Attack back", an ordinary one with the model's weapon and everything it does.
    [Theory]
    [InlineData("", "Great weapon", 5, null, 1, 6, 4)]                         // S5 against T5 wounds on 4+, S3 on a 6
    [InlineData("Mighty Blow (2)", "Hand weapon", 5, null, 1, 6, 4)]
    [InlineData("Armour Piercing (1)", "Hand weapon", 3, "Light armour", 1, 6, 5, 6)]  // no 6+ save left
    [InlineData("Ensorcelled Weapons", "Hand weapon", 3, "Light armour", 1, 6, 5, 6)]  // Armour Piercing (1) too
    [InlineData("Killing Blow", "Hand weapon", 3, null, 3, 6, 6)]              // slain outright: its three Wounds
    [InlineData("Multiple Wounds (2)", "Hand weapon", 3, null, 2, 6, 5)]
    [InlineData("Poisoned Attacks", "Hand weapon", 3, null, 1, 6, 3)]
    public void ADeathblow_IsAnOrdinaryAttackWithTheModelsWeapon(string rules, string equipment, int t, string? armour, int wounds, params int[] blow) =>
        Assert.Equal(wounds, Deathblow(rules, equipment, Target(t: t, equipment: armour), 1, blow).DefenderWoundsDealt);

    // DEATHBLOW: "a single Attack", whatever adds to a model's Attacks, and none in answer to it.
    [Theory]
    [InlineData("Frenzy", "Hand weapon")]
    [InlineData("Random Attacks (D6)", "Two hand weapons", 1)]   // the 1 fails their Parry against the slaying blow
    [InlineData("Predatory Fighter", "Hand weapon")]
    [InlineData("Daemon of Slaanesh", "Hand weapon", 1)]         // and this one the Magical Ward
    public void ADeathblow_IsASingleAttack(string rules, string equipment, params int[] failedSave)
    {
        Assert.Equal(1, Deathblow(rules, equipment, Target(w: 9), 6, failedSave).DefenderWoundsDealt);
        // The blow slays a model that has Deathblow too, which was not slain by an ordinary attack.
        var round = Deathblow(rules, equipment, Target("Deathblow", w: 1), 6, failedSave);
        Assert.Equal((1, 1), (round.AttackerWoundsDealt, round.DefenderWoundsDealt));
    }

    // ELVEN GRACE: Dodge (6+), "not against enemies that attack before the model", which one struck down never does, whatever its Initiative.
    [Theory]
    [InlineData(6, 0)]
    [InlineData(5, 1)]
    public void ElvenGrace_DodgesADeathblow_FromAFasterModel(int dodge, int wounds)
    {
        var elf = Unit("Elven Grace", w: 3, i: 1, equipment: null);
        elf.Modifiers.Add(new UnitModifier { Label = "Custom", Source = "Manual", FixedToHit = 2, FixedToWound = 2 });
        // The faster model misses, is slain, and its Deathblow hits and wounds.
        Assert.Equal(wounds, Round(elf, Unit("Deathblow", i: 9, equipment: null), new ScriptedDice(1, 1, 6, 6, 6, 6, dodge)).DefenderWoundsDealt);
    }

    // DEATHBLOW: Primal Fury's Leadership test is the round's, not the blow's: its first die is the roll To Hit.
    [Fact]
    public void ADeathblow_TakesNoPrimalFuryTest() =>
        Assert.Equal((0, 1), (Deathblow("Primal Fury", "Hand weapon", Target(), 6, 1).DefenderWoundsDealt,
            Deathblow("Primal Fury", "Hand weapon", Target(), 1, 6, 6).DefenderWoundsDealt));

    // Daemon of Nurgle lowers a Deathblow's Weapon Skill as any other attack's, and HATRED re-rolls it by its own target.
    [Fact]
    public void ADeathblow_HitsAsTheModelsOtherAttacks()
    {
        int ws = Entry(FactionKey.DaemonsOfChaos, "Plaguebearers").BestWS;
        Assert.Equal((0, 1, 1), (Blow(ws + 1, face: 3), Blow(ws + 1, face: 4), Blow(ws, face: 4)));

        // Wounds on whatever hits; no save, as the target's Magical Ward rolls a 1.
        int Blow(int ws, int face)
        {
            var slain = Unit("Deathblow", ws: ws, i: 1);
            slain.Modifiers.Add(new UnitModifier { Label = "Custom", Source = "Manual", FixedToWound = 2 });
            var target = Entry(FactionKey.DaemonsOfChaos, "Plaguebearers");
            target.Modifiers.Add(new UnitModifier { Label = "Custom", Source = "Manual", FixedToHit = 2, FixedToWound = 2, InitiativeBonus = 5 });
            int attacks = Attacks(target);
            return Round(target, slain, new ScriptedDice(1, [.. Sixes(2 * attacks), face, 6])).DefenderWoundsDealt;
        }

        var slayer = Entry(FactionKey.Dwarfs, "Troll Slayers");   // Ancestral Grudge
        slayer.Modifiers.Add(new UnitModifier { Label = "Custom", Source = "Manual", FixedToWound = 2, InitiativeBonus = -5 });
        int Struck(UnitConfiguration killer) => Round(killer, slayer, new ScriptedDice(1, [6, 6, 1, 6, 6])).DefenderWoundsDealt;
        var goblin = new UnitConfiguration(TestHelpers.MakeUnit(s: 10, i: 9, equipment: null, faction: FactionKey.OrcsAndGoblins)) { ModelCount = 1, Frontage = 1 };
        var human = new UnitConfiguration(TestHelpers.MakeUnit(s: 10, i: 9, equipment: null)) { ModelCount = 1, Frontage = 1 };
        Assert.Equal((1, 0), (Struck(goblin), Struck(human)));
    }

    // ─── Random Attacks ──────────────────────────────────────────

    // RANDOM ATTACKS: "If a unit contains more than one model with this special rule, always roll separately for each model", each with its bonuses and caps.
    [Fact]
    public void RandomAttacks_AreRolledForEachModel()
    {
        var spawn = Unit("Random Attacks (D6+1)", models: 3);
        // Rolls of 1, 2 and 5, then every attack hits.
        Assert.Equal(2 + 3 + 6, Strike(spawn, Unit(models: 50), new ScriptedDice(6, 1, 2, 5)).TotalHits);

        // Two fighting and one supporting, at most its troop type's one attack; Frenzy adds to each roll.
        var forsaken = Entry(FactionKey.WarriorsOfChaos, "Forsaken", 3);
        forsaken.Frontage = 2;
        Assert.Equal((1 + 1) + (3 + 1) + 1, Strike(forsaken, Unit(models: 50), new ScriptedDice(6, 1, 3, 3)).TotalHits);

        // A single model rolls once, as before.
        Assert.Equal(5, Strike(Entry(FactionKey.WarriorsOfChaos, "Spawn"), Unit(models: 50), new ScriptedDice(6, 4)).TotalHits);
    }

    // RANDOM ATTACKS: ten models' D6 spread as ten dice, not as one die ten times over.
    [Fact]
    public void RandomAttacks_OfManyModels_SpreadAsManyDice()
    {
        var unit = Unit("Random Attacks (D6)", models: 5);
        var rolls = Enumerable.Range(0, 20_000).Select(seed => (double)unit.TotalAttacks(false, 1, rng: new Random(seed))).ToList();
        double mean = rolls.Average(), variance = rolls.Average(r => (r - mean) * (r - mean));

        Assert.Equal((17.5, 5 * 35 / 12.0), (mean, variance), new Within(0.3));
    }

    private sealed class Within(double tolerance) : IEqualityComparer<(double, double)>
    {
        public bool Equals((double, double) x, (double, double) y) => Math.Abs(x.Item1 - y.Item1) < tolerance && Math.Abs(x.Item2 - y.Item2) < 2 * tolerance;
        public int GetHashCode((double, double) pair) => 0;
    }

    // The Matchup band states each model's roll with its bonuses, not 1 attack.
    [Theory]
    [InlineData("Spawn", 1, "D6+1 attacks at S")]
    [InlineData("Spawn", 2, "D6+1 attacks per model at S")]
    [InlineData("Forsaken", 5, "D3+1 attacks per model at S")]           // Frenzy
    [InlineData("Scyla Anfingrimm", 1, "D6+3 attacks at S")]             // "*Random Attacks (D6+2)" and the Mark of Khorne
    [InlineData("Giant Spawn", 1, "2D6 attacks at S")]
    public void TheBand_StatesTheRoll(string name, int models, string attacks) =>
        Assert.Contains($" · {attacks}", Band(Entry(FactionKey.WarriorsOfChaos, name, models), Unit()).FightSummary(null));

    // The roll takes a weapon's extra attacks and a modifier's as the engine does; a fixed number is stated as one.
    [Fact]
    public void TheBandsRoll_CountsWeaponsAndModifiers()
    {
        var unit = Unit("Random Attacks (D6)", equipment: "Two hand weapons");
        unit.SelectedWeaponKey = "twoHandWeapons";
        unit.Modifiers.Add(new UnitModifier { Label = "Custom", Source = "Manual", AttacksBonus = -2 });
        Assert.Contains(" · D6-1 attacks at S3", Band(unit, Unit()).FightSummary(null));
        Assert.Equal(6 - 2 + 1, Strike(unit, Unit(models: 50), new ScriptedDice(6)).TotalHits);

        Assert.Contains(" · 1 attack at S3", Band(Unit(), Unit()).FightSummary(null));
    }

    // ─── A mount's own Frenzy ────────────────────────────────────

    // FRENZY "(Ripperdactyl only)": "+1 Attack" for the mount, and "beaten in combat … the Frenzy … is lost".
    [Theory]
    [InlineData(FactionKey.Lizardmen, "Ripperdactyl Riders")]
    [InlineData(FactionKey.OgreKingdoms, "Grimhorn Rhinox Riders")]
    [InlineData(FactionKey.OgreKingdoms, "Ghark Ironskin")]
    public void AMountsOwnFrenzy_AddsItsAttack_UntilBeaten(FactionKey army, string name)
    {
        var riders = Entry(army, name, 3);
        int printed = riders.MountProfile!.A!.Value, own = riders.PrimaryProfile.A!.Value;

        Assert.Equal((3 * (printed + 1), 3 * own), (riders.MountAttacks(), riders.TotalAttacks(false, 1)));
        riders.FrenzyLost = true;
        Assert.Equal(3 * printed, riders.MountAttacks());
    }
}
