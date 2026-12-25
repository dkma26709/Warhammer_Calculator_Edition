using Warhammer.Calculator;
using Warhammer.Calculator.Models;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Services;

namespace Warhammer.Tests;

/// <summary>What the tests of WAR's faction rules share: roster entries, scripted dice, and what a roll needs.</summary>
public abstract class WarFightTestBase
{
    protected static readonly GameDataRepository Repo = TestHelpers.Repo;
    protected static readonly CombatResolver Resolver = new(Repo);
    protected static readonly CombatEngine Engine = new(Repo);
    protected static readonly EffectiveStatsCalculator Calculator = new(Repo);

    // Serves the scripted dice in order, then the fallback for every later roll.
    protected sealed class ScriptedDice(int fallback, params int[] rolls) : Random
    {
        private int _next;
        public override int Next(int minValue, int maxValue) => _next < rolls.Length ? rolls[_next++] : fallback;
    }

    protected static int[] Sixes(int count) => Enumerable.Repeat(6, count).ToArray();

    protected static UnitConfiguration Unit(string? rules = null, int ws = 4, int s = 3, int t = 3, int w = 1, int i = 3, int a = 1,
        int models = 1, string name = "Test Unit", string troopType = "Infantry", string? equipment = "Hand weapon", int ld = 7) =>
        new(TestHelpers.MakeUnit(name: name, troopType: troopType, ws: ws, s: s, t: t, w: w, i: i, a: a, ld: ld, equipment: equipment, specialRules: rules))
            { ModelCount = models, Frontage = Math.Min(models, 5) };

    /// <summary>A WAR roster entry, fielded in one rank.</summary>
    protected static UnitConfiguration Entry(FactionKey faction, string name, int models = 1) =>
        new(Repo.GetUnitsAsync(faction).GetAwaiter().GetResult().Single(u => u.Name == name)) { ModelCount = models, Frontage = models };

    protected static AttackResult Strike(UnitConfiguration attacker, UnitConfiguration defender, Random dice, int round = 1, bool mount = false)
    {
        var context = new CombatContext
        {
            CombatRound = round,
            AttackerFactionKey = attacker.ResolvedUnit.Faction.ToJsonKey(),
            DefenderFactionKey = defender.ResolvedUnit.Faction.ToJsonKey(),
        };
        var group = Resolver.PrepareAttackGroups(attacker, defender, context).Single(g => g.IsAttackerSide && g.IsMountAttack == mount);
        return new AttackResolver(Repo).ResolveAttacks(attacker, defender, group.Weapon ?? Repo.GetHandWeapon(), context, mount, isAttackerSide: true,
            group.CachedWeaponRules, group.CachedDefenderParry, dice, group.CachedDefenderBaseArmour, group.CachedEffectiveDefenderI, group.Initiative);
    }

    protected static RoundResult Round(UnitConfiguration attacker, UnitConfiguration defender, Random dice, int round = 1,
        ChargeState charge = ChargeState.Neither)
    {
        var context = new CombatContext
        {
            Charge = charge,
            CombatRound = round,
            AttackerFactionKey = attacker.ResolvedUnit.Faction.ToJsonKey(),
            DefenderFactionKey = defender.ResolvedUnit.Faction.ToJsonKey(),
        };
        return Resolver.ResolveRound(attacker, defender, context, Resolver.PrepareAttackGroups(attacker, defender, context), dice);
    }

    protected static EffectiveStats Band(UnitConfiguration unit, UnitConfiguration opponent) =>
        Calculator.Compute(unit, opponent, ChargeState.Neither, isAttackerSide: true, opponent.ResolvedUnit.Faction.ToJsonKey());

    protected static int Attacks(UnitConfiguration unit, bool mount = false, int round = 1) =>
        mount ? unit.MountAttacks() : unit.TotalAttacks(false, round, CombatResolver.ResolveWeapon(unit, Repo).Rules.ExtraAttacks);

    /// <summary>The lowest score that hits: every attack showing it does, re-rolls or not.</summary>
    protected static int ToHit(UnitConfiguration attacker, UnitConfiguration defender, bool mount = false) =>
        Enumerable.Range(2, 5).First(face => Strike(attacker, defender, new ScriptedDice(face), mount: mount).TotalHits > 0);

    /// <summary>The lowest score that wounds, after every attack hit; 7 for none.</summary>
    protected static int ToWound(UnitConfiguration attacker, UnitConfiguration defender, bool mount = false, int round = 1) =>
        Enumerable.Range(2, 5).Append(7).First(face => face == 7
            || Strike(attacker, defender, new ScriptedDice(face, Sixes(Attacks(attacker, mount, round))), round, mount).TotalWoundsInflicted > 0);

    /// <summary>The lowest score that saves <paramref name="target"/> from an attack that hit and wounded; 7 for none.</summary>
    protected static int SaveOf(UnitConfiguration target, UnitConfiguration attacker, bool mount = false) =>
        Enumerable.Range(2, 5).Append(7).First(face => face == 7
            || Strike(attacker, target, new ScriptedDice(face, Sixes(2 * Attacks(attacker, mount))), mount: mount).UnsavedWounds == 0);

    /// <summary>Whether a first miss is re-rolled: the lone 1 among sixes then hits too.</summary>
    protected static bool RerollsMisses(UnitConfiguration attacker, UnitConfiguration defender, int round = 1, bool mount = false)
    {
        // Past the sixes every die is a 1, so an additional Attack of a Daemon of Slaanesh adds no hit.
        int attacks = Attacks(attacker, mount, round);
        int hits = Strike(attacker, defender, new ScriptedDice(1, [1, .. Sixes(attacks)]), round, mount).TotalHits;
        Assert.InRange(hits, attacks - 1, attacks);
        return hits == attacks;
    }
}
